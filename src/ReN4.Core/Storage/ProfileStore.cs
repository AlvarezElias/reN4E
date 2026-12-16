using System.Security.Cryptography;
using System.Text.Json.Nodes;
using ReN4.Core.Json;
using ReN4.Core.Migration;
using ReN4.Core.Model;
using ReN4.Core.Validation;

namespace ReN4.Core.Storage;

public enum LoadStatus
{
    /// <summary>The file on disk is valid and was loaded.</summary>
    Loaded,
    /// <summary>The file on disk has errors; <see cref="ProfileLoadResult.Profile"/> is the last valid version.</summary>
    UsingLastValid,
    /// <summary>The file on disk has errors and there is no earlier valid version.</summary>
    Failed,
    NotFound,
}

/// <param name="Revision">SHA-256 of the file on disk (also when falling back to the last valid version).</param>
/// <param name="WasMigrated">The in-memory profile was migrated from an older format; the file was not touched.</param>
public sealed record ProfileLoadResult(
    LoadStatus Status,
    Profile? Profile,
    string? Revision,
    IReadOnlyList<ValidationIssue> Issues,
    bool WasMigrated = false)
{
    public bool IsUsable => Profile is not null;
}

public enum SaveStatus
{
    Saved,
    Conflict,
    Invalid,
}

/// <param name="Previous">
/// The file as it was on disk when the save was accepted (null for a new profile). It is read under the same lock as the
/// write, so callers that need to compare against the version being replaced do not race with other saves.
/// </param>
public sealed record ProfileSaveResult(
    SaveStatus Status, string? Revision, IReadOnlyList<ValidationIssue> Issues, byte[]? Previous = null);

/// <summary>Loads and saves profiles through an <see cref="IProfileFileStore"/>.</summary>
public sealed class ProfileStore(IProfileFileStore files, ProfileMigrator? migrator = null, PanelLayout? layout = null)
{
    private readonly ProfileMigrator _migrator = migrator ?? new ProfileMigrator();
    private readonly PanelLayout _layout = layout ?? PanelLayout.N4;
    private readonly Dictionary<string, Profile> _lastValid = [];
    private readonly SemaphoreSlim _gate = new(1, 1);

    public static string ComputeRevision(ReadOnlySpan<byte> content) =>
        Convert.ToHexStringLower(SHA256.HashData(content));

    public async Task<ProfileLoadResult> LoadAsync(string profileId, CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return await LoadCoreAsync(profileId, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// Saves a valid profile. <paramref name="expectedRevision"/> is the revision the editor loaded
    /// (null for a new profile); if the file on disk changed since, nothing is written.
    /// </summary>
    public async Task<ProfileSaveResult> SaveAsync(Profile profile, string? expectedRevision, CancellationToken cancellationToken = default)
    {
        if (!ProfileValidator.IsValidId(profile.Id))
        {
            return new(SaveStatus.Invalid, null,
                [new(IssueSeverity.Error, "/id", IssueCodes.IdInvalid, "El id del perfil no es válido, no se puede guardar.")]);
        }

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var issues = await ValidateAsync(profile, cancellationToken).ConfigureAwait(false);
            if (issues.HasErrors())
            {
                return new(SaveStatus.Invalid, null, issues);
            }

            var current = await files.ReadAsync(profile.Id, ProfileSchema.FileName, cancellationToken).ConfigureAwait(false);
            var currentRevision = current is null ? null : ComputeRevision(current);
            if (currentRevision != expectedRevision)
            {
                return new(SaveStatus.Conflict, currentRevision,
                [
                    new(IssueSeverity.Error, "", IssueCodes.SaveConflict,
                        "El archivo cambió en disco después de abrirlo. No se guardó para no perder esos cambios: recarga el perfil y vuelve a intentarlo."),
                ]);
            }

            var bytes = ProfileJson.ToFileBytes(profile);
            await files.WriteAtomicAsync(profile.Id, ProfileSchema.FileName, bytes, cancellationToken).ConfigureAwait(false);
            _lastValid[profile.Id] = profile;
            return new(SaveStatus.Saved, ComputeRevision(bytes), issues, current);
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<ProfileLoadResult> LoadCoreAsync(string profileId, CancellationToken ct)
    {
        var bytes = await files.ReadAsync(profileId, ProfileSchema.FileName, ct).ConfigureAwait(false);
        if (bytes is null)
        {
            return new(LoadStatus.NotFound, null, null,
                [new(IssueSeverity.Error, "", IssueCodes.FileNotFound, $"No se encontró el perfil \"{profileId}\".")]);
        }

        var revision = ComputeRevision(bytes);
        var (profile, issues, migrated) = await ParseAsync(profileId, bytes, ct).ConfigureAwait(false);

        if (profile is not null && !issues.HasErrors())
        {
            _lastValid[profileId] = profile;
            return new(LoadStatus.Loaded, profile, revision, issues, migrated);
        }

        return _lastValid.TryGetValue(profileId, out var previous)
            ? new(LoadStatus.UsingLastValid, previous, revision, issues)
            : new(LoadStatus.Failed, null, revision, issues);
    }

    private async Task<(Profile?, IReadOnlyList<ValidationIssue>, bool)> ParseAsync(string profileId, byte[] bytes, CancellationToken ct)
    {
        if (!ProfileJson.TryParseNode(bytes, out var node, out var parseIssue))
        {
            return (null, [parseIssue!], false);
        }

        var migration = _migrator.Migrate((JsonObject)node!);
        if (!migration.IsSuccess)
        {
            var code = migration.Status switch
            {
                MigrationStatus.TooNew => IssueCodes.SchemaTooNew,
                MigrationStatus.MissingStep => IssueCodes.MigrationMissing,
                _ => IssueCodes.SchemaUnsupported,
            };
            return (null, [new(IssueSeverity.Error, "/schemaVersion", code, migration.Message!)], false);
        }

        if (!ProfileJson.TryDeserialize(node!, out var profile, out var jsonIssue))
        {
            return (null, [jsonIssue!], false);
        }

        var issues = new List<ValidationIssue>(await ValidateAsync(profile!, ct).ConfigureAwait(false));
        if (profile!.Id != profileId)
        {
            issues.Add(new(IssueSeverity.Error, "/id", IssueCodes.IdMismatch,
                $"El id \"{profile.Id}\" no coincide con el nombre de la carpeta \"{profileId}\"."));
        }

        return (profile, issues, migration.Status == MigrationStatus.Migrated);
    }

    private async Task<IReadOnlyList<ValidationIssue>> ValidateAsync(Profile profile, CancellationToken ct)
    {
        var existing = new HashSet<string>(StringComparer.Ordinal);
        if (ProfileValidator.IsValidId(profile.Id))
        {
            foreach (var asset in CollectAssets(profile).Where(ProfileValidator.IsSafeRelativePath).Distinct())
            {
                if (await files.ExistsAsync(profile.Id, asset, ct).ConfigureAwait(false)) existing.Add(asset);
            }
        }

        var known = new HashSet<string>(await files.ListProfilesAsync(ct).ConfigureAwait(false)) { profile.Id };
        return ProfileValidator.Validate(profile, new ValidationOptions
        {
            Layout = _layout,
            AssetExists = existing.Contains,
            KnownProfileIds = known,
        });
    }

    private static IEnumerable<string> CollectAssets(Profile profile)
    {
        foreach (var knob in profile.Knobs.OrEmpty().Select(kv => kv.Value))
        {
            if (knob.Icon?.File is { } f) yield return f;
        }

        foreach (var page in profile.Pages)
        {
            foreach (var key in page.Keys.OrEmpty().Select(kv => kv.Value))
            {
                if (key.Icon?.File is { } f) yield return f;
            }

            foreach (var knob in page.Knobs.OrEmpty().Select(kv => kv.Value))
            {
                if (knob.Icon?.File is { } f) yield return f;
            }
        }
    }
}
