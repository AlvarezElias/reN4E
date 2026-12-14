using System.Text;
using System.Text.Json.Nodes;
using ReN4.Core.Actions;
using ReN4.Core.Model;
using ReN4.Core.Storage;
using ReN4.Core.Validation;

namespace ReN4.Interchange.StreamDock;

/// <summary>
/// Imports StreamDock profiles (<c>.sdProfile</c> folders) following docs/formato-streamdock.md.
/// Only reads the source: it never modifies, moves or deletes anything in it.
/// </summary>
public static class StreamDockImporter
{
    private sealed record Source(string Dir, string SourceId, JsonObject Manifest, string DeviceType, bool IsN4Family, bool Connected);

    /// <summary>
    /// Lists the profiles in <paramref name="sourcePath"/> with their device type and what they hold, so the user can
    /// choose. It writes nothing anywhere.
    /// </summary>
    public static Task<StreamDockAnalysis> AnalyzeAsync(
        string sourcePath,
        StreamDockImportOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        options ??= new StreamDockImportOptions();
        var messages = new List<ReportMessage>();
        var sources = ReadSources(sourcePath, options, messages);
        if (sources.Count == 0 && !messages.Any(m => m.Severity == MessageSeverity.Error))
        {
            messages.Add(NotFound());
        }

        var config = StreamDockConfig.Read(StreamDockFiles.ResolveDataPath(sourcePath, options));
        var candidates = sources
            .Select(s => Describe(s, config.Assigned.Contains(s.SourceId)))
            .OrderByDescending(c => c.Connected)
            .ThenByDescending(c => c.IsN4Family)
            .ThenByDescending(c => c.AssignedToN4E)
            .ThenBy(c => c.Connected ? "" : c.DeviceName, StringComparer.Ordinal)
            .ThenBy(c => c.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(c => c.SourceId, StringComparer.Ordinal)
            .ToList();
        return Task.FromResult(new StreamDockAnalysis(candidates.Count > 0, candidates, messages));
    }

    public static async Task<StreamDockImportResult> ImportAsync(
        string sourcePath,
        IProfileFileStore store,
        StreamDockImportOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        options ??= new StreamDockImportOptions();
        var messages = new List<ReportMessage>();
        var entries = new List<ActionReportEntry>();
        StreamDockImportResult Fail(string code, string text)
        {
            messages.Add(new(MessageSeverity.Error, code, text));
            return new StreamDockImportResult(false, [], entries, messages, 0);
        }

        var sources = ReadSources(sourcePath, options, messages);
        if (sources.Count == 0 && !messages.Any(m => m.Severity == MessageSeverity.Error))
        {
            return Fail("streamdock.not-found", NotFound().Text);
        }

        var chosen = Choose(sources, options, messages);
        if (chosen.Count == 0)
        {
            if (sources.Count > 0)
            {
                messages.Add(new(MessageSeverity.Warning, "streamdock.nothing-selected",
                    options.SourceIds is not null
                        ? "No se eligió ningún perfil para importar."
                        : "No hay perfiles para importar: ningún perfil de la carpeta es de tu equipo. Elige perfiles de otros equipos en el editor o usa --all en la CLI."));
            }

            return new StreamDockImportResult(!messages.Any(m => m.Severity == MessageSeverity.Error), [], entries, messages, 0);
        }

        var existing = await store.ListProfilesAsync(cancellationToken).ConfigureAwait(false);
        var existingSet = new HashSet<string>(existing, StringComparer.Ordinal);
        var allocator = new IdAllocator(existing);
        var used = new HashSet<string>(StringComparer.Ordinal);
        var ids = new Dictionary<string, string>(StringComparer.Ordinal);
        var replacing = new HashSet<string>(StringComparer.Ordinal);
        foreach (var source in chosen)
        {
            var desired = Slug(J.Str(source.Manifest["Name"]) ?? "");
            string id;
            if (options.Replace && existingSet.Contains(desired) && !used.Contains(desired))
            {
                id = desired;
                replacing.Add(source.SourceId);
            }
            else
            {
                id = allocator.Allocate(desired);
                while (used.Contains(id)) id = allocator.Allocate(desired);
            }

            used.Add(id);
            ids[source.SourceId] = id;
        }

        var known = new HashSet<string>(existing.Concat(ids.Values), StringComparer.Ordinal);
        var dataPath = StreamDockFiles.ResolveDataPath(sourcePath, options);
        var images = new StreamDockImages(dataPath, new StreamDockPlugins(options.AppResourcesPath, dataPath));
        var items = new List<(string Id, ProfileBundle Bundle, byte[] Json)>();
        var imported = new List<ImportedProfile>();
        var sensitive = 0;
        foreach (var source in chosen)
        {
            var id = ids[source.SourceId];
            var ctx = new ConversionContext { ProfileId = id, ImportedProfiles = ids, AppExists = options.AppExists };
            var assets = new AssetRegistry();
            var profile = new StreamDockProfileBuilder(source.Dir, source.SourceId, id, source.IsN4Family, ctx, assets, images, options.Reflow)
                .Build(source.Manifest);
            entries.AddRange(ctx.Entries);
            messages.AddRange(ctx.Messages);

            var validation = ProfileCommitter.OptionsFor(assets.Files, known);
            var failed = false;
            foreach (var issue in ProfileValidator.Validate(profile, validation))
            {
                if (issue.Code == IssueCodes.ActionUnknown) continue;
                var isError = issue.Severity == IssueSeverity.Error && issue.Code != IssueCodes.ProfileNotFound;
                failed |= isError;
                messages.Add(new(isError ? MessageSeverity.Error : MessageSeverity.Warning, issue.Code, issue.Message, $"{id}{issue.Path}"));
            }

            if (failed)
            {
                // A failed conversion never reaches the store, so a profile it would have replaced is left as it was.
                messages.Add(new(MessageSeverity.Error, "streamdock.profile-skipped", $"El perfil \"{source.SourceId}\" no se importó porque la conversión produjo errores."));
                continue;
            }

            sensitive += ProfileActions.CountSensitive(profile);
            imported.Add(new ImportedProfile(source.SourceId, id, profile.Name, Renamed: false,
                Replaced: replacing.Contains(source.SourceId), Actions: Counts(ctx.Entries)));
            items.Add((id, new ProfileBundle { Profile = profile, Assets = assets.Files }, ProfileCommitter.Serialize(profile)));
        }

        if (images.PluginsMissing)
        {
            messages.Add(new(MessageSeverity.Info, "streamdock.no-plugins",
                "No se encontraron los complementos de StreamDock (StreamDock.app o la carpeta plugins): los iconos de fábrica de sus acciones no se importaron."));
        }

        var replaced = imported.Where(p => p.Replaced).Select(p => p.Id).ToList();
        if (items.Count > 0)
        {
            if (replaced.Count > 0 && options.BeforeReplace is { } backup)
            {
                var problem = await backup(replaced, cancellationToken).ConfigureAwait(false);
                if (problem is not null) return Fail("import.backup", problem);
            }

            var write = await ProfileCommitter.WriteEachAsync(store, items, cancellationToken).ConfigureAwait(false);
            if (write.Error is not null)
            {
                // Not transactional: the profiles written before the failure stay, and the report says which they are.
                var done = imported.Where(p => write.Written.Contains(p.Id)).ToList();
                var tail = done.Count == 0
                    ? " No se escribió ningún perfil."
                    : $" Antes se escribieron {done.Count} perfil(es): {string.Join(", ", done.Select(p => p.Id))}.";
                if (replaced.Count > 0) tail += " Los perfiles reemplazados tienen su respaldo: revisa la ruta que se indica.";
                messages.Add(new(MessageSeverity.Error, "import.write", write.Error + tail));
                var writtenSensitive = items.Where(i => write.Written.Contains(i.Id)).Sum(i => ProfileActions.CountSensitive(i.Bundle.Profile));
                return new StreamDockImportResult(false, done, entries, messages, writtenSensitive);
            }
        }

        if (replaced.Count > 0)
        {
            messages.Add(new(MessageSeverity.Info, "import.replaced",
                $"Se reemplazaron {replaced.Count} perfil(es) que ya existían: {string.Join(", ", replaced)}."));
        }

        if (sensitive > 0)
        {
            messages.Add(new(MessageSeverity.Warning, "import.sensitive",
                $"Se importaron {sensitive} acción(es) sensible(s) sin aprobar: no se ejecutarán hasta que las apruebes."));
        }

        messages.Add(new(MessageSeverity.Info, "import.done", $"Se importaron {imported.Count} perfil(es) de StreamDock."));
        return new StreamDockImportResult(!messages.Any(m => m.Severity == MessageSeverity.Error), imported, entries, messages, sensitive);
    }

    private static ReportMessage NotFound() =>
        new(MessageSeverity.Error, "streamdock.not-found", "No se encontraron perfiles de StreamDock (carpetas .sdProfile con manifest.json) en la ruta indicada.");

    private static ActionCounts Counts(IReadOnlyList<ActionReportEntry> entries) =>
        new(entries.Count(e => e.Status == ActionStatus.Converted),
            entries.Count(e => e.Status == ActionStatus.ConvertedWithWarning),
            entries.Count(e => e.Status == ActionStatus.Unsupported),
            entries.Count(e => e.Status == ActionStatus.Ignored));

    private static List<Source> ReadSources(string sourcePath, StreamDockImportOptions options, List<ReportMessage> messages)
    {
        var config = StreamDockConfig.Read(StreamDockFiles.ResolveDataPath(sourcePath, options));
        var sources = new List<Source>();
        foreach (var dir in StreamDockFiles.Discover(sourcePath, messages))
        {
            var sourceId = StreamDockFiles.SourceId(dir);
            if (StreamDockFiles.ReadManifest(dir, out var manifest) is { } problem)
            {
                messages.Add(new(MessageSeverity.Error, "streamdock.manifest", problem, sourceId));
                continue;
            }

            // The serial number (DeviceSerialNumber) is never read.
            var deviceType = J.Str(manifest!["DeviceUUID"])?.Trim() ?? "";
            sources.Add(new Source(dir, sourceId, manifest, deviceType, StreamDockMapping.IsN4Family(deviceType), config.IsConnected(deviceType)));
        }

        return sources;
    }

    /// <summary>The profiles to import, and one message for those left out, grouped by device.</summary>
    private static List<Source> Choose(List<Source> sources, StreamDockImportOptions options, List<ReportMessage> messages)
    {
        HashSet<string>? wanted = null;
        if (options.SourceIds is { } list)
        {
            wanted = new HashSet<string>(list.Select(StripExtension), StringComparer.Ordinal);
            foreach (var missing in wanted.Where(w => sources.All(s => s.SourceId != w)).Order(StringComparer.Ordinal))
            {
                messages.Add(new(MessageSeverity.Warning, "streamdock.unknown-source", $"El perfil \"{missing}\" no está en la carpeta indicada y se omitió."));
            }
        }

        var chosen = sources.Where(s => wanted is not null ? wanted.Contains(s.SourceId) : s.Connected || options.IncludeOtherDevices).ToList();
        var omitted = sources.Except(chosen).ToList();
        if (omitted.Count > 0)
        {
            var byDevice = omitted
                .GroupBy(s => StreamDockMapping.DeviceName(s.DeviceType))
                .OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal)
                .Select(g => $"{g.Key}: {g.Count()}");
            var what = wanted is not null
                ? (omitted.Count == 1 ? "Se omitió 1 perfil que no se eligió" : $"Se omitieron {omitted.Count} perfiles que no se eligieron")
                : (omitted.Count == 1 ? "Se omitió 1 perfil de otro equipo" : $"Se omitieron {omitted.Count} perfiles de otros equipos");
            var compatible = wanted is null && omitted.Any(s => s.IsN4Family)
                ? " Los de la familia N4 (N4 Pro) usan la misma rejilla y se pueden elegir."
                : "";
            messages.Add(new(MessageSeverity.Info, "streamdock.omitted", $"{what} ({string.Join(", ", byDevice)}).{compatible}"));
        }

        return chosen;
    }

    private static string StripExtension(string name)
    {
        name = name.Trim();
        return name.EndsWith(StreamDockFiles.ProfileExtension, StringComparison.OrdinalIgnoreCase) ? name[..^StreamDockFiles.ProfileExtension.Length] : name;
    }

    private static StreamDockCandidate Describe(Source source, bool assigned)
    {
        var pages = StreamDockPages.Collect(source.Dir, source.SourceId, source.Manifest, []);
        int keys = 0, knobs = 0;
        foreach (var page in pages)
        {
            foreach (var (coordinate, node) in page.Manifest["Actions"] as JsonObject ?? [])
            {
                if (node is not JsonObject action || J.Str(action["UUID"]) is null || StreamDockActionConverter.IsIndicator(action)) continue;
                if (coordinate == "touchbar" || !TryCoordinate(coordinate, out var x, out var y)) continue;

                if (source.IsN4Family)
                {
                    switch (StreamDockMapping.MapN4(x, y, false))
                    {
                        case { Kind: TargetKind.Key }: keys++; break;
                        case { Kind: TargetKind.Knob }: knobs++; break;
                    }
                }
                else if (string.Equals(J.Str(action["Controller"]), "Knob", StringComparison.OrdinalIgnoreCase)) knobs++;
                else if (x >= 0 && y >= 0) keys++;
            }
        }

        var name = J.Str(source.Manifest["Name"])?.Trim();
        return new StreamDockCandidate(
            source.SourceId,
            string.IsNullOrEmpty(name) ? source.SourceId : name,
            source.DeviceType,
            StreamDockMapping.DeviceName(source.DeviceType),
            source.IsN4Family,
            pages.Count,
            keys,
            knobs,
            StreamDockProfileBuilder.AppNames(source.Manifest, out _),
            assigned,
            source.Connected);
    }

    private static bool TryCoordinate(string text, out int x, out int y)
    {
        x = y = 0;
        var parts = text.Split(',');
        return parts.Length == 2 && int.TryParse(parts[0], out x) && int.TryParse(parts[1], out y);
    }

    private static readonly Dictionary<char, char> Accents = new()
    {
        ['á'] = 'a', ['à'] = 'a', ['ä'] = 'a', ['â'] = 'a', ['ã'] = 'a', ['é'] = 'e', ['è'] = 'e', ['ë'] = 'e', ['ê'] = 'e',
        ['í'] = 'i', ['ì'] = 'i', ['ï'] = 'i', ['î'] = 'i', ['ó'] = 'o', ['ò'] = 'o', ['ö'] = 'o', ['ô'] = 'o', ['õ'] = 'o',
        ['ú'] = 'u', ['ù'] = 'u', ['ü'] = 'u', ['û'] = 'u', ['ñ'] = 'n', ['ç'] = 'c',
    };

    internal static string Slug(string name)
    {
        var sb = new StringBuilder();
        foreach (var raw in name.Trim().ToLowerInvariant())
        {
            var c = Accents.GetValueOrDefault(raw, raw);
            if (char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c)) sb.Append(c);
            else if (sb.Length > 0 && sb[^1] != '-') sb.Append('-');
        }

        var slug = sb.ToString().Trim('-');
        if (slug.Length > 48) slug = slug[..48].TrimEnd('-');
        return slug.Length == 0 ? "perfil" : slug;
    }
}
