using System.Text;
using System.Text.Json.Nodes;
using ReN4.Core.Actions;
using ReN4.Core.Json;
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
    private const string ProfileExtension = ".sdProfile";
    private const string ManifestFile = "manifest.json";
    private const long MaxImageBytes = 32L * 1024 * 1024;
    private static readonly string[] BackgroundPrefixes = ["TopPixMap_", "BottomPixMap_", "VEDIO_", "constructImageData_", "Full_"];
    private static readonly string[] ImageExtensions = [".png", ".jpg", ".jpeg", ".gif"];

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

        var dirs = Discover(sourcePath, messages);
        if (dirs.Count == 0)
        {
            return Fail("streamdock.not-found", "No se encontraron perfiles de StreamDock (carpetas .sdProfile con manifest.json) en la ruta indicada.");
        }

        var sources = new List<(string Dir, string SourceId, JsonObject Manifest)>();
        foreach (var dir in dirs)
        {
            var sourceId = SourceId(dir);
            if (ReadManifest(dir, out var manifest) is { } problem)
            {
                messages.Add(new(MessageSeverity.Error, "streamdock.manifest", problem, sourceId));
                continue;
            }

            sources.Add((dir, sourceId, manifest!));
        }

        var existing = await store.ListProfilesAsync(cancellationToken).ConfigureAwait(false);
        var allocator = new IdAllocator(existing);
        var ids = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (_, sourceId, manifest) in sources)
        {
            ids[sourceId] = allocator.Allocate(Slug(J.Str(manifest["Name"]) ?? ""));
        }

        var known = new HashSet<string>(existing.Concat(ids.Values), StringComparer.Ordinal);
        var items = new List<(string Id, ProfileBundle Bundle, byte[] Json)>();
        var imported = new List<ImportedProfile>();
        var sensitive = 0;
        foreach (var (dir, sourceId, manifest) in sources)
        {
            var id = ids[sourceId];
            var ctx = new ConversionContext { ProfileId = id, ImportedProfiles = ids };
            var assets = new AssetRegistry();
            var profile = new ProfileBuilder(dir, sourceId, id, ctx, assets, options.Reflow).Build(manifest);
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
                messages.Add(new(MessageSeverity.Error, "streamdock.profile-skipped", $"El perfil \"{sourceId}\" no se importó porque la conversión produjo errores."));
                continue;
            }

            sensitive += ProfileActions.CountSensitive(profile);
            imported.Add(new ImportedProfile(sourceId, id, profile.Name, Renamed: false));
            items.Add((id, new ProfileBundle { Profile = profile, Assets = assets.Files }, ProfileCommitter.Serialize(profile)));
        }

        if (items.Count > 0)
        {
            var writeError = await ProfileCommitter.WriteAsync(store, items, cancellationToken).ConfigureAwait(false);
            if (writeError is not null) return Fail("import.write", writeError);
        }

        if (sensitive > 0)
        {
            messages.Add(new(MessageSeverity.Warning, "import.sensitive",
                $"Se importaron {sensitive} acción(es) sensible(s) sin aprobar: no se ejecutarán hasta que las apruebes."));
        }

        messages.Add(new(MessageSeverity.Info, "import.done", $"Se importaron {imported.Count} perfil(es) de StreamDock."));
        return new StreamDockImportResult(!messages.Any(m => m.Severity == MessageSeverity.Error), imported, entries, messages, sensitive);
    }

    /// <summary>A single <c>.sdProfile</c>, or a folder holding several (possibly the <c>profiles</c> folder).</summary>
    private static List<string> Discover(string sourcePath, List<ReportMessage> messages)
    {
        var root = Path.GetFullPath(sourcePath);
        if (!Directory.Exists(root)) return [];
        if (File.Exists(Path.Combine(root, ManifestFile))) return [root];

        var found = Directory.EnumerateDirectories(root, "*" + ProfileExtension)
            .Where(d => File.Exists(Path.Combine(d, ManifestFile)) && !IsLink(d))
            .Order(StringComparer.Ordinal)
            .ToList();
        var skipped = Directory.EnumerateDirectories(root, "*" + ProfileExtension).Count() - found.Count;
        if (skipped > 0)
        {
            messages.Add(new(MessageSeverity.Warning, "streamdock.skipped-folder", $"{skipped} carpeta(s) .sdProfile sin manifest.json (o enlaces) se ignoraron."));
        }

        return found;
    }

    private static string? ReadManifest(string dir, out JsonObject? manifest)
    {
        manifest = null;
        var file = Path.Combine(dir, ManifestFile);
        try
        {
            if (!ProfileJson.TryParseNode(File.ReadAllBytes(file), out var node, out var issue))
            {
                return $"El manifest.json no se puede leer: {issue!.Message}";
            }

            manifest = (JsonObject)node!;
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return $"No se pudo leer el manifest.json: {ex.Message}";
        }
    }

    private static string SourceId(string dir)
    {
        var name = Path.GetFileName(dir.TrimEnd(Path.DirectorySeparatorChar));
        return name.EndsWith(ProfileExtension, StringComparison.OrdinalIgnoreCase) ? name[..^ProfileExtension.Length] : name;
    }

    private static bool IsLink(string path) => new FileInfo(path).LinkTarget is not null;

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

    private sealed class AssetRegistry
    {
        private readonly Dictionary<string, byte[]> _files = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> _bySource = new(StringComparer.Ordinal);

        public IReadOnlyDictionary<string, byte[]> Files => _files;

        public string Add(string sourceFile, string fileName, byte[] bytes)
        {
            if (_bySource.TryGetValue(sourceFile, out var existing)) return existing;

            var safe = new string(fileName.Select(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '_' ? c : '_').ToArray());
            var stem = Path.GetFileNameWithoutExtension(safe);
            var ext = Path.GetExtension(safe).ToLowerInvariant();
            var path = $"assets/{stem}{ext}";
            for (var n = 2; _files.TryGetValue(path, out var other) && !other.AsSpan().SequenceEqual(bytes); n++)
            {
                path = $"assets/{stem}-{n}{ext}";
            }

            _files[path] = bytes;
            _bySource[sourceFile] = path;
            return path;
        }
    }

    private sealed record PageSource(string Label, string Dir, JsonObject Manifest, string Id, string Name);

    private sealed class ProfileBuilder(string rootDir, string sourceId, string profileId, ConversionContext ctx, AssetRegistry assets, bool reflow)
    {
        private readonly StreamDockActionConverter _converter = new(ctx);

        public Profile Build(JsonObject manifest)
        {
            var model = J.Str(manifest["DeviceModel"]);
            DeviceGrid grid;
            if (model is not null && StreamDockMapping.Grids.TryGetValue(model, out var known))
            {
                grid = known;
            }
            else
            {
                grid = StreamDockMapping.Fallback;
                Warn("streamdock.model", $"El modelo de equipo \"{model ?? "(sin modelo)"}\" no está en la tabla de coordenadas: se usó columna/fila desde 0 como fila+1,columna+1.");
            }

            if (manifest.Any(p => BackgroundPrefixes.Any(b => p.Key.StartsWith(b, StringComparison.Ordinal))))
            {
                ctx.Messages.Add(new(MessageSeverity.Info, "streamdock.strip-background", "Los fondos de la franja (TopPixMap, VEDIO, etc.) no se importan.", sourceId));
            }

            var pages = new List<Page>();
            var sources = CollectPages(manifest);
            foreach (var source in sources)
            {
                pages.AddRange(BuildPages(source, pages.Count, grid));
            }

            if (_reflowedKeys > 0)
            {
                Warn("streamdock.reflow",
                    $"El perfil parece de un equipo de {_widestColumns}×{_widestRows} teclas: {_reflowedKeys} teclas se repartieron en {_reflowedPages} páginas de hasta {PageSize} teclas, en orden de lectura.");
            }

            return new Profile
            {
                Id = profileId,
                Name = J.Str(manifest["Name"]) is { Length: > 0 } n && !string.IsNullOrWhiteSpace(n) ? n.Trim() : "Perfil importado",
                ActivateWhen = ActivateWhen(manifest),
                Pages = pages,
            };
        }

        private void Warn(string code, string text) =>
            ctx.Messages.Add(new(MessageSeverity.Warning, code, text, sourceId));

        private ActivateWhen? ActivateWhen(JsonObject manifest)
        {
            var apps = new List<string>();
            foreach (var field in new[] { "AppIdentifier", "AppIdentifier0", "AppIdentifier1", "AppIdentifier2" })
            {
                if (J.Str(manifest[field])?.Trim() is not { Length: > 0 } value) continue;

                if (value.Contains('/'))
                {
                    var name = Path.GetFileName(value.TrimEnd('/'));
                    if (name.EndsWith(".app", StringComparison.OrdinalIgnoreCase)) name = name[..^4];
                    Warn("streamdock.app-identifier", $"El perfil se activa con una app indicada por ruta; se usó el nombre \"{name}\". Confirma el bundle id correcto en el editor.");
                    value = name;
                }

                if (value.Length > 0 && !apps.Contains(value)) apps.Add(value);
            }

            return apps.Count == 0 ? null : new ActivateWhen { Apps = apps };
        }

        private List<PageSource> CollectPages(JsonObject manifest)
        {
            var listed = new List<PageSource>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var profilesDir = Path.Combine(rootDir, "profiles");

            var names = (manifest["Pages"] as JsonObject)?["Pages"] as JsonArray;
            foreach (var name in names?.Select(J.Str).OfType<string>() ?? [])
            {
                var folder = name.EndsWith(ProfileExtension, StringComparison.OrdinalIgnoreCase) ? name : name + ProfileExtension;
                seen.Add(folder);
                var number = listed.Count + 1;
                if (!IsSafeName(folder) || !Directory.Exists(Path.Combine(profilesDir, folder)) || IsLink(Path.Combine(profilesDir, folder)))
                {
                    Warn("streamdock.page-missing", $"La página {number} de la lista no se encontró en la carpeta profiles y se omitió.");
                    continue;
                }

                var page = LoadPage(Path.Combine(profilesDir, folder), $"profiles/{folder}", $"pagina-{number}", $"Página {number}");
                if (page is not null) listed.Add(page);
            }

            var extras = new List<PageSource>();
            if (Directory.Exists(profilesDir))
            {
                foreach (var dir in Directory.EnumerateDirectories(profilesDir, "*" + ProfileExtension).Order(StringComparer.Ordinal))
                {
                    var folder = Path.GetFileName(dir);
                    if (seen.Contains(folder) || IsLink(dir)) continue;

                    var number = extras.Count + 1;
                    var page = LoadPage(dir, $"profiles/{folder}", $"carpeta-{number}", $"Carpeta {number}");
                    if (page is null) continue;

                    extras.Add(page);
                    ctx.Messages.Add(new(MessageSeverity.Info, "streamdock.folder-page",
                        $"La carpeta \"{folder}\" no figura en la lista de páginas: se importó como la página \"{page.Id}\" (no se enlazó desde ninguna tecla).", sourceId));
                }
            }

            var hasMainActions = (manifest["Actions"] as JsonObject)?.Count > 0;
            var result = new List<PageSource>();
            if (hasMainActions || (listed.Count == 0 && extras.Count == 0))
            {
                result.Add(new PageSource("principal", rootDir, manifest, "principal", "Principal"));
            }

            result.AddRange(listed);
            result.AddRange(extras);
            return result;
        }

        private PageSource? LoadPage(string dir, string label, string id, string name)
        {
            var problem = ReadManifest(dir, out var manifest);
            if (problem is null) return new PageSource(label, dir, manifest!, id, name);

            Warn("streamdock.page-unreadable", $"No se pudo importar \"{label}\": {problem}");
            return null;
        }

        private static bool IsSafeName(string name) =>
            name.Length > 0 && !name.Contains('/') && !name.Contains('\\') && name != ".." && name != ".";

        private const int PageSize = 10;

        private int _reflowedKeys;
        private int _reflowedPages;
        private int _widestColumns;
        private int _widestRows;

        /// <summary>
        /// Maps each key of the page, in reading order, to (page chunk, N4E key) when the page was made for a
        /// larger grid than the panel. Null when the page fits or reflow is disabled.
        /// </summary>
        private Dictionary<string, (int Chunk, string Key)>? PlanReflow(PageSource source, DeviceGrid grid)
        {
            if (!reflow) return null;

            var cells = new List<(string Coordinate, int X, int Y)>();
            foreach (var (coordinate, node) in source.Manifest["Actions"] as JsonObject ?? [])
            {
                if (node is not JsonObject action || coordinate == "touchbar" || !TryCoordinate(coordinate, out var x, out var y)) continue;
                if (x < 0 || y < 0 || string.Equals(J.Str(action["Controller"]), "Knob", StringComparison.OrdinalIgnoreCase)) continue;
                if (StreamDockActionConverter.TypeOf(action).EndsWith(".touchbar", StringComparison.Ordinal) || StreamDockActionConverter.IsIndicator(action)) continue;
                cells.Add((coordinate, x, y));
            }

            if (cells.Count == 0) return null;

            var columns = cells.Max(c => c.X) + 1;
            var rows = cells.Max(c => c.Y) + 1;
            if (columns <= grid.KeyColumns && rows <= grid.KeyRows) return null;

            var plan = new Dictionary<string, (int, string)>(StringComparer.Ordinal);
            var index = 0;
            foreach (var cell in cells.OrderBy(c => c.Y).ThenBy(c => c.X))
            {
                var slot = index % PageSize;
                plan[cell.Coordinate] = (index / PageSize, $"{slot / grid.KeyColumns + 1},{slot % grid.KeyColumns + 1}");
                index++;
            }

            _reflowedKeys += cells.Count;
            _reflowedPages += (cells.Count + PageSize - 1) / PageSize;
            if (columns * rows > _widestColumns * _widestRows)
            {
                _widestColumns = columns;
                _widestRows = rows;
            }

            return plan;
        }

        private IEnumerable<Page> BuildPages(PageSource source, int firstIndex, DeviceGrid grid)
        {
            var plan = PlanReflow(source, grid);
            var chunks = new List<(Dictionary<string, KeySpec> Keys, Dictionary<string, KnobSpec> Knobs, Dictionary<string, ZoneSpec> Zones)>();
            (Dictionary<string, KeySpec> Keys, Dictionary<string, KnobSpec> Knobs, Dictionary<string, ZoneSpec> Zones) Chunk(int n)
            {
                while (chunks.Count <= n) chunks.Add(([], [], []));
                return chunks[n];
            }

            Chunk(0);
            _nextZone = 0;

            foreach (var (coordinate, node) in source.Manifest["Actions"] as JsonObject ?? [])
            {
                var location = $"{sourceId}/{source.Label}/Actions[{coordinate}]";
                if (node is not JsonObject action) continue;

                var controller = J.Str(action["Controller"]) ?? "";
                var isTouchbar = coordinate == "touchbar" || StreamDockActionConverter.TypeOf(action).EndsWith(".touchbar", StringComparison.Ordinal);
                if (!TryCoordinate(coordinate, out var x, out var y) && !isTouchbar)
                {
                    _converter.ReportUnmapped(action, location, $"La coordenada \"{coordinate}\" no se entiende.");
                    continue;
                }

                var chunk = 0;
                MappedSlot? mapped;
                if (plan is not null && plan.TryGetValue(coordinate, out var moved))
                {
                    chunk = moved.Chunk;
                    mapped = new MappedSlot(TargetKind.Key, moved.Key);
                }
                else
                {
                    mapped = MapAction(grid, controller, x, y, isTouchbar);
                }

                if (mapped is not { } slot)
                {
                    _converter.ReportUnmapped(action, location, $"La coordenada \"{coordinate}\" ({(controller.Length == 0 ? "sin controlador" : controller)}) no existe en el panel del N4E y no se importó.");
                    continue;
                }

                if (StreamDockActionConverter.IsIndicator(action))
                {
                    _converter.ReportIgnored(action, location, "Indicador visual de página: no se importa.");
                    continue;
                }

                var (keys, knobs, zones) = Chunk(chunk);
                var pagePath = $"/pages/{firstIndex + chunk}";
                switch (slot.Kind)
                {
                    case TargetKind.Key:
                        AddKey(keys, slot.Key, action, location, source, pagePath);
                        break;
                    case TargetKind.Knob:
                        AddKnob(knobs, slot.Key, action, location, source, pagePath);
                        break;
                    default:
                        AddStrip(zones, action, location, pagePath);
                        break;
                }
            }

            for (var i = 0; i < chunks.Count; i++)
            {
                var (keys, knobs, zones) = chunks[i];
                yield return new Page
                {
                    Id = i == 0 ? source.Id : $"{source.Id}-{i + 1}",
                    Name = i == 0 ? source.Name : $"{source.Name} ({i + 1})",
                    Keys = keys.Count == 0 ? null : keys,
                    Knobs = knobs.Count == 0 ? null : knobs,
                    Strip = zones.Count == 0 ? null : new StripSpec { Zones = zones },
                };
            }
        }

        private static MappedSlot? MapAction(DeviceGrid grid, string controller, int x, int y, bool isTouchbar) =>
            StreamDockMapping.Map(grid, controller, x, y, isTouchbar);

        private static bool TryCoordinate(string text, out int x, out int y)
        {
            x = y = 0;
            var parts = text.Split(',');
            return parts.Length == 2 && int.TryParse(parts[0], out x) && int.TryParse(parts[1], out y);
        }

        private void AddKey(Dictionary<string, KeySpec> keys, string key, JsonObject action, string location, PageSource page, string pagePath)
        {
            if (keys.ContainsKey(key))
            {
                _converter.ReportUnmapped(action, location, $"La tecla {key} ya tiene una acción: esta se descartó.");
                return;
            }

            var onPress = _converter.ConvertKey(action, location, $"{pagePath}/keys/{key}/onPress");
            var look = Look(action, page, location);
            if (onPress is null && look.Title is null && look.Icon is null) return;
            keys[key] = new KeySpec { Title = look.Title, Icon = look.Icon, Style = look.Style, OnPress = onPress };
        }

        private void AddKnob(Dictionary<string, KnobSpec> knobs, string knob, JsonObject action, string location, PageSource page, string pagePath)
        {
            if (knobs.ContainsKey(knob))
            {
                _converter.ReportUnmapped(action, location, $"La perilla {knob} ya tiene una acción: esta se descartó.");
                return;
            }

            var converted = _converter.ConvertKnob(action, location, $"{pagePath}/knobs/{knob}");
            var look = Look(action, page, location);
            knobs[knob] = new KnobSpec
            {
                Title = look.Title,
                Icon = look.Icon,
                OnRotateLeft = converted.OnRotateLeft,
                OnRotateRight = converted.OnRotateRight,
                OnPress = converted.OnPress,
            };
        }

        private int _nextZone;

        private void AddStrip(Dictionary<string, ZoneSpec> zones, JsonObject action, string location, string pagePath)
        {
            IEnumerable<JsonObject> children = StreamDockActionConverter.TypeOf(action).EndsWith(".touchbar", StringComparison.Ordinal)
                ? ChildActions(action)
                : [action];

            var childIndex = 0;
            foreach (var child in children)
            {
                var childLocation = ReferenceEquals(child, action) ? location : $"{location}/Actions[{childIndex}]";
                childIndex++;
                if (StreamDockActionConverter.IsIndicator(child))
                {
                    _converter.ReportIgnored(child, childLocation, "Indicador visual: no se importa.");
                    continue;
                }

                if (_nextZone >= 4)
                {
                    _converter.ReportUnmapped(child, childLocation, "La franja del N4E tiene 4 zonas y ya están ocupadas.");
                    continue;
                }

                _nextZone++;
                var zone = _nextZone.ToString();
                ctx.NoteOnce("streamdock.strip", "Las acciones de la franja se asignaron a las zonas 1 a 4 en el orden en que aparecen; esa asignación no está confirmada.");
                var onTap = _converter.ConvertKey(child, childLocation, $"{pagePath}/strip/zones/{zone}/onTap");
                if (onTap is not null) zones[zone] = new ZoneSpec { OnTap = onTap };
            }
        }

        private static IEnumerable<JsonObject> ChildActions(JsonObject container) =>
            container["Actions"] switch
            {
                JsonArray array => array.OfType<JsonObject>(),
                JsonObject obj => obj.Select(p => p.Value).OfType<JsonObject>(),
                _ => [],
            };

        private (string? Title, IconSpec? Icon, KeyStyle? Style) Look(JsonObject action, PageSource page, string location)
        {
            var states = action["States"] as JsonArray;
            var stateIndex = Math.Max(0, J.Int(action["State"]) ?? 0);
            if (states is null || states.Count == 0) return (null, null, null);
            if (states[Math.Min(stateIndex, states.Count - 1)] is not JsonObject state) return (null, null, null);

            var title = J.Str(state["Title"]) is { Length: > 0 } t && !string.IsNullOrWhiteSpace(t) ? t : null;
            var icon = ResolveIcon(J.Str(state["Image"]), page, location);

            var color = NormalizeColor(J.Str(state["TitleColor"]));
            int? size = J.Int(state["FontSize"]) is { } fs ? Math.Clamp(fs, 6, 72) : null;
            var position = J.Str(state["TitleAlignment"])?.ToLowerInvariant() switch
            {
                "top" => "top",
                "middle" or "center" => "middle",
                "bottom" => "bottom",
                _ => null,
            };
            bool? show = state["ShowTitle"] is null ? null : J.Bool(state["ShowTitle"]);
            var style = color is null && size is null && position is null && show is null
                ? null
                : new KeyStyle { TitleColor = color, TitleSize = size, TitlePosition = position, ShowTitle = show };
            return (title, icon, style);
        }

        private static string? NormalizeColor(string? color)
        {
            if (color is null || color.Length is not (7 or 9) || color[0] != '#' || !color.Skip(1).All(char.IsAsciiHexDigit)) return null;
            return color[..7].ToLowerInvariant();
        }

        private IconSpec? ResolveIcon(string? image, PageSource page, string location)
        {
            if (string.IsNullOrWhiteSpace(image)) return null;

            var name = image.Replace('\\', '/');
            if (name.StartsWith("Images/", StringComparison.OrdinalIgnoreCase)) name = name["Images/".Length..];
            if (name.Contains('/') || !ProfileValidator.IsSafeRelativePath(name))
            {
                ctx.Messages.Add(new(MessageSeverity.Warning, "streamdock.image-path", $"La imagen \"{image}\" tiene una ruta no permitida y se omitió.", location));
                return null;
            }

            var ext = Path.GetExtension(name).ToLowerInvariant();
            if (ext == ".mbg")
            {
                ctx.Messages.Add(new(MessageSeverity.Info, "streamdock.mbg", $"La imagen \"{name}\" usa el formato propio .mbg de StreamDock y se ignoró.", location));
                return null;
            }

            if (!ImageExtensions.Contains(ext))
            {
                ctx.Messages.Add(new(MessageSeverity.Warning, "streamdock.image-format", $"La imagen \"{name}\" tiene un formato no soportado y se omitió.", location));
                return null;
            }

            var candidate = new[] { Path.Combine(page.Dir, "Images", name), Path.Combine(rootDir, "Images", name) }
                .FirstOrDefault(File.Exists);
            if (candidate is null)
            {
                ctx.Messages.Add(new(MessageSeverity.Warning, "streamdock.image-missing", $"No se encontró la imagen \"{name}\"; la tecla se importó sin icono.", location));
                return null;
            }

            var info = new FileInfo(candidate);
            if (info.LinkTarget is not null || info.Length > MaxImageBytes)
            {
                ctx.Messages.Add(new(MessageSeverity.Warning, "streamdock.image-rejected", $"La imagen \"{name}\" es un enlace o es demasiado grande y se omitió.", location));
                return null;
            }

            var path = assets.Add(candidate, name, File.ReadAllBytes(candidate));
            return new IconSpec { File = path, MaxFps = null };
        }
    }
}
