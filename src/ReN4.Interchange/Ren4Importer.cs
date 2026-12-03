using System.IO.Compression;
using System.Text.Json.Nodes;
using ReN4.Core.Json;
using ReN4.Core.Model;
using ReN4.Core.Storage;
using ReN4.Core.Validation;

namespace ReN4.Interchange;

public sealed record Ren4ImportResult(
    bool Success,
    IReadOnlyList<ImportedProfile> Profiles,
    int SensitiveActionCount,
    IReadOnlyList<ReportMessage> Messages)
{
    public string ToText() => ReportText.Render(Messages);
}

/// <summary>Reads a <c>.ren4</c> package and stores its profiles. Hostile ZIPs are rejected before extraction.</summary>
public static class Ren4Importer
{
    private const string ProfilesPrefix = "profiles/";

    public static async Task<Ren4ImportResult> ImportAsync(
        Stream package,
        IProfileFileStore store,
        CancellationToken cancellationToken = default)
    {
        var messages = new List<ReportMessage>();
        Ren4ImportResult Fail(ReportMessage message)
        {
            messages.Add(message);
            return new Ren4ImportResult(false, [], 0, messages);
        }

        Ren4ImportResult FailAll(IEnumerable<ReportMessage> errors)
        {
            messages.AddRange(errors);
            return new Ren4ImportResult(false, [], 0, messages);
        }

        var seekable = await MakeSeekableAsync(package, cancellationToken).ConfigureAwait(false);
        if (seekable is null)
        {
            return Fail(new(MessageSeverity.Error, "zip.too-big", "El paquete es demasiado grande."));
        }

        using var owned = seekable.Value.Owned;
        ZipArchive archive;
        try
        {
            archive = new ZipArchive(seekable.Value.Stream, ZipArchiveMode.Read, leaveOpen: true);
        }
        catch (InvalidDataException)
        {
            return Fail(new(MessageSeverity.Error, "zip.invalid", "El archivo no es un paquete .ren4 válido (no es un ZIP legible)."));
        }

        using (archive)
        {
            var problems = ZipGuard.Check(archive);
            if (problems.Count > 0) return FailAll(problems);

            var files = new Dictionary<string, byte[]>(StringComparer.Ordinal);
            long total = 0;
            foreach (var entry in archive.Entries)
            {
                if (entry.FullName.EndsWith('/')) continue;
                if (entry.FullName != Ren4Exporter.ManifestName && !entry.FullName.StartsWith(ProfilesPrefix, StringComparison.Ordinal))
                {
                    return Fail(new(MessageSeverity.Error, "zip.unexpected", "El paquete contiene archivos fuera de manifest.json y profiles/.", entry.FullName));
                }

                var read = ReadBounded(entry, ref total);
                if (read is null)
                {
                    return Fail(new(MessageSeverity.Error, "zip.size-mismatch", "Un archivo del paquete es más grande de lo que declara.", entry.FullName));
                }

                files[entry.FullName] = read;
            }

            return await ProcessAsync(files, store, messages, cancellationToken).ConfigureAwait(false);
        }
    }

    private static async Task<Ren4ImportResult> ProcessAsync(
        Dictionary<string, byte[]> files,
        IProfileFileStore store,
        List<ReportMessage> messages,
        CancellationToken cancellationToken)
    {
        Ren4ImportResult Fail(string code, string text, string? where = null)
        {
            messages.Add(new(MessageSeverity.Error, code, text, where));
            return new Ren4ImportResult(false, [], 0, messages);
        }

        if (!files.TryGetValue(Ren4Exporter.ManifestName, out var manifestBytes))
        {
            return Fail("manifest.missing", "El paquete no tiene manifest.json.");
        }

        if (!ProfileJson.TryParseNode(manifestBytes, out var manifestNode, out var manifestIssue))
        {
            return Fail(manifestIssue!.Code, $"manifest.json no es válido: {manifestIssue.Message}");
        }

        var manifest = (JsonObject)manifestNode!;
        if (!(manifest["format"] is JsonValue fv && fv.TryGetValue<int>(out var format)))
        {
            return Fail("manifest.format", "manifest.json no indica un formato válido.");
        }

        if (format != Ren4Exporter.FormatVersion)
        {
            return Fail("manifest.format", $"El formato {format} del paquete no es compatible con esta versión de reN4 (soporta el {Ren4Exporter.FormatVersion}).");
        }

        var listedIds = new List<string>();
        if (manifest["profiles"] is JsonArray listed)
        {
            foreach (var item in listed)
            {
                if (item is JsonObject o && o["id"] is JsonValue idv && idv.TryGetValue<string>(out var id) && ProfileValidator.IsValidId(id))
                {
                    listedIds.Add(id);
                }
                else
                {
                    return Fail("manifest.profiles", "manifest.json lista un perfil con un id no válido.");
                }
            }
        }

        if (listedIds.Count == 0) return Fail("manifest.profiles", "El paquete no contiene perfiles.");
        if (listedIds.Distinct(StringComparer.Ordinal).Count() != listedIds.Count)
        {
            return Fail("manifest.profiles", "manifest.json lista el mismo perfil más de una vez.");
        }

        // Group files by profile folder.
        var byProfile = new Dictionary<string, Dictionary<string, byte[]>>(StringComparer.Ordinal);
        foreach (var (path, bytes) in files)
        {
            if (!path.StartsWith(ProfilesPrefix, StringComparison.Ordinal)) continue;
            var rest = path[ProfilesPrefix.Length..];
            var slash = rest.IndexOf('/');
            if (slash <= 0) return Fail("zip.unexpected", "Hay un archivo suelto dentro de profiles/.", path);
            var folder = rest[..slash];
            if (!listedIds.Contains(folder))
            {
                return Fail("manifest.profiles", $"La carpeta \"{folder}\" no figura en manifest.json.", path);
            }

            if (!byProfile.TryGetValue(folder, out var set)) byProfile[folder] = set = new(StringComparer.Ordinal);
            set[rest[(slash + 1)..]] = bytes;
        }

        var existing = await store.ListProfilesAsync(cancellationToken).ConfigureAwait(false);
        var allocator = new IdAllocator(existing);
        var renames = new Dictionary<string, string>(StringComparer.Ordinal);
        var parsed = new List<(string SourceId, Profile Profile, Dictionary<string, byte[]> Assets, byte[] Json)>();

        foreach (var id in listedIds)
        {
            if (!byProfile.TryGetValue(id, out var set) || !set.TryGetValue(ProfileSchema.FileName, out var json))
            {
                return Fail(IssueCodes.FileNotFound, $"Falta profile.json del perfil \"{id}\".", $"{ProfilesPrefix}{id}/");
            }

            if (!ProfileJson.TryParseNode(json, out var node, out var issue)
                || !ProfileJson.TryDeserialize(node!, out var profile, out issue))
            {
                return Fail(issue!.Code, $"El perfil \"{id}\" no se puede leer: {issue.Message}", $"{ProfilesPrefix}{id}/{ProfileSchema.FileName}");
            }

            if (profile!.Id != id)
            {
                return Fail(IssueCodes.IdMismatch, $"El id del perfil (\"{profile.Id}\") no coincide con su carpeta (\"{id}\").", $"{ProfilesPrefix}{id}/");
            }

            set.Remove(ProfileSchema.FileName);
            parsed.Add((id, profile, set, json));
        }

        foreach (var (sourceId, _, _, _) in parsed)
        {
            var finalId = allocator.Allocate(sourceId);
            if (finalId != sourceId) renames[sourceId] = finalId;
        }

        var known = new HashSet<string>(existing, StringComparer.Ordinal);
        foreach (var (sourceId, _, _, _) in parsed) known.Add(renames.GetValueOrDefault(sourceId, sourceId));

        var items = new List<(string Id, ProfileBundle Bundle, byte[] Json)>();
        var imported = new List<ImportedProfile>();
        var sensitive = 0;
        var failed = false;
        foreach (var (sourceId, profile, assets, original) in parsed)
        {
            var finalId = renames.GetValueOrDefault(sourceId, sourceId);
            var remapped = ProfileCommitter.RemapProfileReferences(profile, renames) with { Id = finalId };
            var changed = renames.Count > 0;
            var issues = ProfileValidator.Validate(remapped, ProfileCommitter.OptionsFor(assets, known));
            foreach (var i in issues)
            {
                // A reference to a profile the user does not have is normal when sharing one profile.
                var severity = i.Severity == IssueSeverity.Error && i.Code != IssueCodes.ProfileNotFound
                    ? MessageSeverity.Error
                    : MessageSeverity.Warning;
                if (severity == MessageSeverity.Error) failed = true;
                messages.Add(new(severity, i.Code, i.Message, $"{sourceId}{i.Path}"));
            }

            var count = ProfileActions.CountSensitive(remapped);
            sensitive += count;
            imported.Add(new ImportedProfile(sourceId, finalId, remapped.Name, finalId != sourceId));
            items.Add((finalId, new ProfileBundle { Profile = remapped, Assets = assets }, changed ? ProfileCommitter.Serialize(remapped) : original));
        }

        if (failed)
        {
            messages.Add(new(MessageSeverity.Error, "import.rejected", "No se importó ningún perfil porque el paquete tiene errores."));
            return new Ren4ImportResult(false, [], 0, messages);
        }

        var writeError = await ProfileCommitter.WriteAsync(store, items, cancellationToken).ConfigureAwait(false);
        if (writeError is not null) return Fail("import.write", writeError);

        foreach (var p in imported.Where(p => p.Renamed))
        {
            messages.Add(new(MessageSeverity.Warning, "import.renamed", $"Ya existía un perfil con el id \"{p.SourceId}\": se importó como \"{p.Id}\"."));
        }

        if (sensitive > 0)
        {
            messages.Add(new(MessageSeverity.Warning, "import.sensitive",
                $"Se importaron {sensitive} acción(es) sensible(s) sin aprobar: no se ejecutarán hasta que las apruebes."));
        }

        messages.Add(new(MessageSeverity.Info, "import.done", $"Se importaron {imported.Count} perfil(es)."));
        return new Ren4ImportResult(true, imported, sensitive, messages);
    }

    private static async Task<(Stream Stream, IDisposable Owned)?> MakeSeekableAsync(Stream source, CancellationToken cancellationToken)
    {
        if (source.CanSeek) return (source, EmptyDisposable.Instance);

        var copy = new MemoryStream();
        var buffer = new byte[81920];
        int read;
        while ((read = await source.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
        {
            if (copy.Length + read > ZipGuard.MaxTotalBytes)
            {
                await copy.DisposeAsync().ConfigureAwait(false);
                return null;
            }

            copy.Write(buffer, 0, read);
        }

        copy.Position = 0;
        return (copy, copy);
    }

    /// <summary>Reads an entry without trusting its declared size; null when it holds more than declared.</summary>
    private static byte[]? ReadBounded(ZipArchiveEntry entry, ref long total)
    {
        var declared = entry.Length;
        using var stream = entry.Open();
        using var memory = new MemoryStream((int)Math.Min(declared, int.MaxValue));
        var buffer = new byte[81920];
        long count = 0;
        int read;
        while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
        {
            count += read;
            if (count > declared || count > ZipGuard.MaxEntryBytes || total + count > ZipGuard.MaxTotalBytes) return null;
            memory.Write(buffer, 0, read);
        }

        total += count;
        return memory.ToArray();
    }

    private sealed class EmptyDisposable : IDisposable
    {
        public static readonly EmptyDisposable Instance = new();
        public void Dispose() { }
    }
}
