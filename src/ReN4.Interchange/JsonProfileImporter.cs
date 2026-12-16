using System.Text.Json.Nodes;
using ReN4.Core.Assistant;
using ReN4.Core.Json;
using ReN4.Core.Migration;
using ReN4.Core.Model;
using ReN4.Core.Storage;
using ReN4.Core.Validation;

namespace ReN4.Interchange;

/// <summary>One profile of a pasted answer, checked and ready to write (or with the problems that stop it).</summary>
/// <param name="Exists">A profile with this id is already stored.</param>
/// <param name="Previous">That profile's <c>profile.json</c>, read when the plan was made.</param>
public sealed record JsonImportItem(
    string Id,
    string Name,
    Profile? Profile,
    bool Exists,
    byte[]? Previous,
    IReadOnlyList<ValidationIssue> Issues,
    int Keys,
    int Knobs,
    int Zones)
{
    public bool HasErrors => Issues.HasErrors();
}

/// <param name="ExtractError">Nothing usable was found in the text (Spanish message); <see cref="Items"/> is then empty.</param>
public sealed record JsonImportPlan(IReadOnlyList<JsonImportItem> Items, string? ExtractError)
{
    /// <summary>Every profile is fine: only then is anything written.</summary>
    public bool CanWrite => ExtractError is null && Items.Count > 0 && Items.All(i => !i.HasErrors);

    public IReadOnlyList<string> ReplacedIds => [.. Items.Where(i => i.Exists).Select(i => i.Id)];
}

/// <summary>
/// Builds a read-only import plan for all profiles in a chat response.
/// </summary>
public static class JsonProfileImporter
{
    /// <param name="checkReferences">Check <c>profile.switch</c> targets against the stored profiles and the batch.</param>
    public static async Task<JsonImportPlan> PlanAsync(
        string? text, IProfileFileStore store, bool replace, bool checkReferences, CancellationToken cancellationToken)
    {
        var extraction = AssistantResponse.Extract(text);
        if (!extraction.Success)
        {
            return new([], extraction.Error);
        }

        var stored = new HashSet<string>(await store.ListProfilesAsync(cancellationToken).ConfigureAwait(false), StringComparer.Ordinal);
        var parsed = extraction.Profiles.Select(Parse).ToList();
        var batchIds = parsed.Where(p => p.Profile is not null).Select(p => p.Profile!.Id).ToList();
        var known = new HashSet<string>(stored.Concat(batchIds), StringComparer.Ordinal);
        var seen = new HashSet<string>(StringComparer.Ordinal);

        var items = new List<JsonImportItem>(parsed.Count);
        foreach (var (profile, issues, raw) in parsed)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (profile is null)
            {
                items.Add(new(RawText(raw, "id") ?? "", RawText(raw, "name") ?? "", null, false, null, issues, 0, 0, 0));
                continue;
            }

            var all = new List<ValidationIssue>(issues);
            var exists = ProfileValidator.IsValidId(profile.Id) && stored.Contains(profile.Id);
            byte[]? previous = null;
            if (!seen.Add(profile.Id))
            {
                all.Add(new(IssueSeverity.Error, "/id", IssueCodes.IdDuplicate,
                    $"El id \"{profile.Id}\" aparece en más de un perfil de la respuesta: cada perfil necesita el suyo."));
            }
            else if (exists && !replace)
            {
                all.Add(new(IssueSeverity.Error, "/id", IssueCodes.IdExists,
                    $"Ya existe un perfil con el id \"{profile.Id}\". Cambia el id, o elige reemplazar (se guarda un respaldo)."));
            }

            if (exists)
            {
                previous = await store.ReadAsync(profile.Id, ProfileSchema.FileName, cancellationToken).ConfigureAwait(false);
            }

            // A replaced profile keeps its folder, so its images are still there to point at.
            var assets = new HashSet<string>(StringComparer.Ordinal);
            if (exists && replace)
            {
                foreach (var path in IconFiles(profile).Where(ProfileValidator.IsSafeRelativePath).Distinct())
                {
                    if (await store.ExistsAsync(profile.Id, path, cancellationToken).ConfigureAwait(false))
                    {
                        assets.Add(path);
                    }
                }
            }

            all.AddRange(ProfileValidator.Validate(profile, new ValidationOptions
            {
                AssetExists = assets.Contains,
                KnownProfileIds = checkReferences ? known : null,
            }));
            all.AddRange(UnknownFields.Find(raw, profile));
            items.Add(new(profile.Id, profile.Name, profile, exists, previous, Reclassify(all),
                profile.Pages.Sum(p => p.Keys?.Count ?? 0),
                (profile.Knobs?.Count ?? 0) + profile.Pages.Sum(p => p.Knobs?.Count ?? 0),
                (profile.Strip?.Zones?.Count ?? 0) + profile.Pages.Sum(p => p.Strip?.Zones?.Count ?? 0)));
        }

        return new(items, null);
    }

    // An invented action type is a mistake in an answer written by hand or by a model: stop it here, where the
    // person can still ask for a fix. (Loading a stored file only warns, so a newer format never breaks it.)
    private static List<ValidationIssue> Reclassify(List<ValidationIssue> issues) =>
        [.. issues.Select(i => i.Code == IssueCodes.ActionUnknown
            ? i with
            {
                Severity = IssueSeverity.Error,
                Message = i.Message.Replace("no se reconoce en esta versión; se conserva en el archivo pero no se ejecutará.", "no existe. Usa solo los tipos del catálogo de acciones.", StringComparison.Ordinal),
            }
            : i)];

    private static (Profile? Profile, IReadOnlyList<ValidationIssue> Issues, JsonObject Raw) Parse(JsonObject raw)
    {
        if (FindNull(raw, "") is { } path)
        {
            return (null, [new(IssueSeverity.Error, path, IssueCodes.JsonInvalid,
                "El valor no puede ser null. Omite el campo si es opcional.")], raw);
        }

        // Models often forget the version; the format only has one.
        if (!raw.ContainsKey("schemaVersion"))
        {
            raw["schemaVersion"] = ProfileSchema.CurrentVersion;
        }

        var migration = new ProfileMigrator().Migrate(raw);
        if (!migration.IsSuccess)
        {
            var code = migration.Status == MigrationStatus.TooNew ? IssueCodes.SchemaTooNew : IssueCodes.SchemaUnsupported;
            return (null, [new(IssueSeverity.Error, "/schemaVersion", code, migration.Message!)], raw);
        }

        return ProfileJson.TryDeserialize(raw, out var profile, out var issue)
            ? (profile, [], raw)
            : (null, [issue!], raw);
    }

    private static string? RawText(JsonObject raw, string name) =>
        raw[name] is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;

    // Reject null collection entries before traversing the model (including steps inside sequences).
    private static string? FindNull(JsonNode? node, string path)
    {
        switch (node)
        {
            case null:
                return path;
            case JsonObject obj:
                foreach (var (key, value) in obj)
                {
                    if (FindNull(value, JsonPointer.Append(path, key)) is { } found) return found;
                }
                break;
            case JsonArray array:
                for (var i = 0; i < array.Count; i++)
                {
                    if (FindNull(array[i], JsonPointer.Append(path, i)) is { } found) return found;
                }
                break;
        }

        return null;
    }

    private static IEnumerable<string> IconFiles(Profile profile)
    {
        foreach (var knob in (profile.Knobs ?? new Dictionary<string, KnobSpec>()).Values)
        {
            if (knob.Icon?.File is { } f) yield return f;
        }

        foreach (var page in profile.Pages)
        {
            foreach (var key in (page.Keys ?? new Dictionary<string, KeySpec>()).Values)
            {
                if (key.Icon?.File is { } f) yield return f;
            }

            foreach (var knob in (page.Knobs ?? new Dictionary<string, KnobSpec>()).Values)
            {
                if (knob.Icon?.File is { } f) yield return f;
            }
        }
    }
}
