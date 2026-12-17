using System.Text.Json.Nodes;
using ReN4.Core.Actions;
using ReN4.Core.Json;
using ReN4.Core.Model;

namespace ReN4.Interchange.StreamDock;

/// <summary>The files an imported profile will hold in its <c>assets</c> folder, without repeats.</summary>
internal sealed class AssetRegistry
{
    private readonly Dictionary<string, byte[]> _files = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _bySource = new(StringComparer.Ordinal);

    public IReadOnlyDictionary<string, byte[]> Files => _files;

    public bool TryGet(string sourceFile, out string path) => _bySource.TryGetValue(sourceFile, out path!);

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

/// <summary>Turns one StreamDock profile (its root manifest and pages) into a reN4 <see cref="Profile"/>.</summary>
internal sealed class StreamDockProfileBuilder(
    string rootDir, string sourceId, string profileId, bool isN4Family,
    ConversionContext ctx, AssetRegistry assets, StreamDockImages images, bool reflow)
{
    private static readonly string[] BackgroundPrefixes = ["TopPixMap_", "BottomPixMap_", "VEDIO_", "constructImageData_", "Full_"];
    private const int PageSize = 10;

    private readonly StreamDockActionConverter _converter = new(ctx);
    private int _reflowedKeys;
    private int _reflowedPages;
    private int _widestColumns;
    private int _widestRows;
    private int _nextZone;

    public Profile Build(JsonObject manifest)
    {
        if (manifest.Any(p => BackgroundPrefixes.Any(b => p.Key.StartsWith(b, StringComparison.Ordinal))))
        {
            ctx.Messages.Add(new(MessageSeverity.Info, "streamdock.strip-background", "Los fondos de la franja (TopPixMap, VEDIO, etc.) no se importan.", sourceId));
        }

        var pages = new List<Page>();
        foreach (var source in StreamDockPages.Collect(rootDir, sourceId, manifest, ctx.Messages))
        {
            pages.AddRange(BuildPages(source, pages.Count));
        }

        if (_reflowedKeys > 0)
        {
            Warn("streamdock.reflow",
                $"El perfil parece de un equipo de {_widestColumns}×{_widestRows} teclas: {_reflowedKeys} teclas se repartieron en {_reflowedPages} páginas de hasta {PageSize} teclas, en orden de lectura.");
        }

        var common = LiftCommonControls(pages);

        return new Profile
        {
            Id = profileId,
            Name = J.Str(manifest["Name"]) is { Length: > 0 } n && !string.IsNullOrWhiteSpace(n) ? n.Trim() : "Perfil importado",
            ActivateWhen = ActivateWhen(manifest),
            Knobs = common.Knobs,
            Strip = common.Strip,
            Pages = common.Pages,
        };
    }

    /// <summary>
    /// Knobs, zones and swipes that every page defines identically move to the profile, so the pages inherit them.
    /// Needs two pages or more: with one there is nothing to share. The report locations follow the moved actions.
    /// </summary>
    private (IReadOnlyDictionary<string, KnobSpec>? Knobs, StripSpec? Strip, List<Page> Pages) LiftCommonControls(List<Page> pages)
    {
        if (pages.Count < 2) return (null, null, pages);

        static string Same<T>(T spec) => spec switch
        {
            KnobSpec k => ProfileJson.Serialize(new Profile { Knobs = new Dictionary<string, KnobSpec> { ["0"] = k } }),
            ZoneSpec z => ProfileJson.Serialize(new Profile { Strip = new StripSpec { Zones = new Dictionary<string, ZoneSpec> { ["0"] = z } } }),
            ProfileAction a => ProfileJson.Serialize(new Profile { Strip = new StripSpec { OnSwipeLeft = a } }),
            _ => "",
        };

        bool AllEqual<T>(Func<Page, T?> get, out T? first) where T : class
        {
            first = get(pages[0]);
            if (first is null) return false;
            var key = Same(first);
            return pages.All(p => get(p) is { } other && Same(other) == key);
        }

        var knobs = new Dictionary<string, KnobSpec>();
        var zones = new Dictionary<string, ZoneSpec>();
        StripSpec strip = new();
        var movedKnobs = new HashSet<string>();
        var movedZones = new HashSet<string>();
        var movedSlots = new HashSet<string>();

        foreach (var id in pages.SelectMany(p => p.Knobs?.Keys ?? []).Distinct())
        {
            if (AllEqual(p => p.Knobs?.GetValueOrDefault(id), out var knob)) { knobs[id] = knob!; movedKnobs.Add(id); }
        }

        foreach (var id in pages.SelectMany(p => p.Strip?.Zones?.Keys ?? []).Distinct())
        {
            if (AllEqual(p => p.Strip?.Zones?.GetValueOrDefault(id), out var zone)) { zones[id] = zone!; movedZones.Add(id); }
        }

        if (AllEqual(p => p.Strip?.OnSwipeLeft, out var left)) { strip = strip with { OnSwipeLeft = left }; movedSlots.Add("onSwipeLeft"); }
        if (AllEqual(p => p.Strip?.OnSwipeRight, out var right)) { strip = strip with { OnSwipeRight = right }; movedSlots.Add("onSwipeRight"); }

        if (movedKnobs.Count == 0 && movedZones.Count == 0 && movedSlots.Count == 0) return (null, null, pages);

        var rewritten = pages.Select(page =>
        {
            var remainingKnobs = page.Knobs?.Where(k => !movedKnobs.Contains(k.Key)).ToDictionary();
            var remainingZones = page.Strip?.Zones?.Where(z => !movedZones.Contains(z.Key)).ToDictionary();
            var pageStrip = page.Strip is null
                ? null
                : page.Strip with
                {
                    Zones = remainingZones is { Count: > 0 } ? remainingZones : null,
                    OnSwipeLeft = movedSlots.Contains("onSwipeLeft") ? null : page.Strip.OnSwipeLeft,
                    OnSwipeRight = movedSlots.Contains("onSwipeRight") ? null : page.Strip.OnSwipeRight,
                };
            return page with
            {
                Knobs = remainingKnobs is { Count: > 0 } ? remainingKnobs : null,
                Strip = pageStrip is { Zones: null, OnSwipeLeft: null, OnSwipeRight: null } ? null : pageStrip,
            };
        }).ToList();

        RelocateReport(movedKnobs, movedZones, movedSlots);

        strip = strip with { Zones = zones.Count > 0 ? zones : null };
        return (
            knobs.Count > 0 ? knobs : null,
            strip is { Zones: null, OnSwipeLeft: null, OnSwipeRight: null } ? null : strip,
            rewritten);
    }

    private void RelocateReport(HashSet<string> knobs, HashSet<string> zones, HashSet<string> slots)
    {
        var prefix = $"{profileId}/pages/";
        for (var i = 0; i < ctx.Entries.Count; i++)
        {
            var entry = ctx.Entries[i];
            if (entry.TargetLocation is not { } target || !target.StartsWith(prefix, StringComparison.Ordinal)) continue;

            var rest = target[prefix.Length..];
            var slash = rest.IndexOf('/');
            if (slash < 0 || !int.TryParse(rest[..slash], out _)) continue;

            var inner = rest[slash..];
            var parts = inner.Split('/', StringSplitOptions.RemoveEmptyEntries);
            var moved = parts switch
            {
                ["knobs", var k, ..] => knobs.Contains(k),
                ["strip", "zones", var z, ..] => zones.Contains(z),
                ["strip", var slot, ..] => slots.Contains(slot),
                _ => false,
            };
            if (moved) ctx.Entries[i] = entry with { TargetLocation = profileId + inner };
        }
    }

    private void Warn(string code, string text) =>
        ctx.Messages.Add(new(MessageSeverity.Warning, code, text, sourceId));

    /// <summary>The apps that activate the profile, as the names the editor shows.</summary>
    public static IReadOnlyList<string> AppNames(JsonObject manifest, out bool fromPath)
    {
        fromPath = false;
        var apps = new List<string>();
        foreach (var field in new[] { "AppIdentifier", "AppIdentifier0", "AppIdentifier1", "AppIdentifier2" })
        {
            if (J.Str(manifest[field])?.Trim() is not { Length: > 0 } value) continue;

            if (value.Contains('/'))
            {
                var name = Path.GetFileName(value.TrimEnd('/'));
                if (name.EndsWith(".app", StringComparison.OrdinalIgnoreCase)) name = name[..^4];
                fromPath = true;
                value = name;
            }

            if (value.Length > 0 && !apps.Contains(value)) apps.Add(value);
        }

        return apps;
    }

    private ActivateWhen? ActivateWhen(JsonObject manifest)
    {
        var apps = AppNames(manifest, out var fromPath);
        if (fromPath)
        {
            Warn("streamdock.app-identifier", "El perfil se activa con una app indicada por ruta; se usó su nombre. Confirma el bundle id correcto en el editor.");
        }

        return apps.Count == 0 ? null : new ActivateWhen { Apps = [.. apps] };
    }

    private static bool TryCoordinate(string text, out int x, out int y)
    {
        x = y = 0;
        var parts = text.Split(',');
        return parts.Length == 2 && int.TryParse(parts[0], out x) && int.TryParse(parts[1], out y);
    }

    private static bool IsTouchbar(string coordinate, JsonObject action) =>
        coordinate == "touchbar" || StreamDockActionConverter.TypeOf(action).EndsWith(".touchbar", StringComparison.Ordinal);

    /// <summary>
    /// Maps each key of a page made for a larger device, in reading order, to (page chunk, N4E key).
    /// Null when the page fits, reflow is disabled or the profile is of the N4 family (its grid is exact).
    /// </summary>
    private Dictionary<string, (int Chunk, string Key)>? PlanReflow(PageSource source)
    {
        if (!reflow || isN4Family) return null;

        var grid = StreamDockMapping.Fallback;
        var cells = new List<(string Coordinate, int X, int Y)>();
        foreach (var (coordinate, node) in source.Manifest["Actions"] as JsonObject ?? [])
        {
            if (node is not JsonObject action || IsTouchbar(coordinate, action) || !TryCoordinate(coordinate, out var x, out var y)) continue;
            if (x < 0 || y < 0 || string.Equals(J.Str(action["Controller"]), "Knob", StringComparison.OrdinalIgnoreCase)) continue;
            if (StreamDockActionConverter.IsIndicator(action)) continue;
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

    private MappedSlot? MapAction(string controller, int x, int y, bool isTouchbar) =>
        isN4Family
            ? StreamDockMapping.MapN4(x, y, isTouchbar)
            : StreamDockMapping.Map(StreamDockMapping.Fallback, controller, x, y, isTouchbar);

    private IEnumerable<Page> BuildPages(PageSource source, int firstIndex)
    {
        var plan = PlanReflow(source);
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
            var isTouchbar = IsTouchbar(coordinate, action);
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
                mapped = MapAction(controller, x, y, isTouchbar);
            }

            if (mapped is not { } slot)
            {
                _converter.ReportUnmapped(action, location,
                    $"La coordenada \"{coordinate}\" no existe en el panel del N4E y no se importó.");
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

    private void AddKey(Dictionary<string, KeySpec> keys, string key, JsonObject action, string location, PageSource page, string pagePath)
    {
        if (keys.ContainsKey(key))
        {
            _converter.ReportUnmapped(action, location, $"La tecla {key} ya tiene una acción: esta se descartó.");
            return;
        }

        var target = $"{pagePath}/keys/{key}";
        if (SwitchStates(action, page, location, target) is { } cycle)
        {
            keys[key] = new KeySpec { States = cycle };
            return;
        }

        var onPress = _converter.ConvertKey(action, location, target + "/onPress");
        var (look, states, source) = Appearance(action, page, location, onPress);
        if (onPress is null && states is null && look.Title is null && look.Icon is null) return;
        keys[key] = new KeySpec
        {
            Title = look.Title, Icon = look.Icon, Style = look.Style, OnPress = onPress,
            States = states, StateSource = source,
        };
    }

    private void AddKnob(Dictionary<string, KnobSpec> knobs, string knob, JsonObject action, string location, PageSource page, string pagePath)
    {
        if (knobs.ContainsKey(knob))
        {
            _converter.ReportUnmapped(action, location, $"La perilla {knob} ya tiene una acción: esta se descartó.");
            return;
        }

        var target = $"{pagePath}/knobs/{knob}";
        if (SwitchStates(action, page, location, target) is { } cycle)
        {
            knobs[knob] = new KnobSpec { States = cycle };
            return;
        }

        var converted = _converter.ConvertKnob(action, location, target);
        var (look, states, source) = Appearance(action, page, location, converted.OnPress);
        knobs[knob] = new KnobSpec
        {
            States = states,
            StateSource = source,
            Title = look.Title,
            Icon = look.Icon,
            OnRotateLeft = converted.OnRotateLeft,
            OnRotateRight = converted.OnRotateRight,
            OnPress = converted.OnPress,
        };
    }

    private void AddStrip(Dictionary<string, ZoneSpec> zones, JsonObject action, string location, string pagePath)
    {
        List<JsonObject> children = StreamDockActionConverter.TypeOf(action).EndsWith(".touchbar", StringComparison.Ordinal)
            ? [.. ChildActions(action)]
            : [action];

        var childIndex = 0;
        if (children.Count == 0)
        {
            _converter.ReportIgnored(action, location, "Contenedor de la franja sin acciones.");
            return;
        }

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
            if (child["States"] is JsonArray { Count: > 1 })
                ctx.Messages.Add(new(MessageSeverity.Warning, "streamdock.state-zone",
                    "La zona usa los estados de la perilla de abajo. No se copiaron los aspectos propios de la zona.", childLocation));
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

    // ---- look and images -----------------------------------------------------------------------

    private int VisibleIndex(JsonObject action, string location)
    {
        var index = J.Int(action["State"]) ?? 0;
        if (action["States"] is not JsonArray { Count: > 0 } states) return Math.Max(0, index);
        var visible = Math.Clamp(index, 0, states.Count - 1);
        if (index != visible)
            ctx.Messages.Add(new(MessageSeverity.Warning, "streamdock.state-index",
                $"El estado {index} está fuera de rango. Se usó el índice {visible}.", location));
        return visible;
    }

    // An explicit plugin veto wins. Missing metadata does not establish how a control advances.
    private bool? AutomaticStates(JsonObject action)
    {
        var flags = images.PluginActions(StreamDockActionConverter.TypeOf(action))
            .Select(plugin => plugin.Action["DisableAutomaticStates"]).Prepend(action["DisableAutomaticStates"]);
        bool? automatic = null;
        foreach (var flag in flags)
        {
            if (J.Bool(flag)) return false;
            if (flag is JsonValue value && value.TryGetValue<bool>(out var disabled) && !disabled) automatic = true;
        }
        return automatic;
    }

    // A switch is safe to split only when every appearance has an unambiguous matching action.
    private ControlState[]? SwitchStates(JsonObject action, PageSource page, string location, string target)
    {
        var kind = StreamDockActionConverter.Kind(action);
        if (kind is not ("system.hotkeySwitch" or "multiactions.toggle" or "multiactions.LunBo")
            || action["States"] is not JsonArray { Count: >= 2 } states || states.Any(s => s is not JsonObject)
            || AutomaticStates(action) == false) return null;

        var settings = action["Settings"] as JsonObject;
        var branches = new List<JsonObject>();
        if (kind == "system.hotkeySwitch")
        {
            if (states.Count != 2 || settings?["Hotkeys"] is not JsonArray { Count: 2 } slots
                || slots.Any(slot => slot is not JsonObject key
                    || (J.Int(key["VKeyCode"]) is null && J.Int(key["NativeCode"]) is null))) return null;
            foreach (var slot in slots)
            {
                branches.Add(new JsonObject
                {
                    ["UUID"] = "com.hotspot.streamdock.system.hotkey",
                    ["Settings"] = new JsonObject { ["Hotkeys"] = new JsonArray(slot!.DeepClone()) },
                });
            }
        }
        else
        {
            if ((action["Actions"] ?? settings?["Actions"]) is not JsonArray actions || actions.Count != states.Count
                || action["MultiActionDelays"] is not null || settings?["MultiActionDelays"] is not null) return null;
            foreach (var branch in actions)
            {
                if (branch is JsonObject child && J.Str(child["UUID"]) is { Length: > 0 })
                    branches.Add(child);
                else if (branch is JsonArray { Count: > 0 } steps && steps.All(s => s is JsonObject))
                    branches.Add(new JsonObject { ["UUID"] = "com.hotspot.streamdock.multiactions.routine", ["Actions"] = steps.DeepClone() });
                else return null;
            }
        }

        var start = VisibleIndex(action, location);
        var result = new ControlState[states.Count];
        for (var i = 0; i < result.Length; i++)
        {
            var original = (start + i) % result.Length;
            var path = $"{location}/States[{original}]";
            var press = _converter.ConvertKey(branches[original], path, $"{target}/states/{i}/onPress");
            result[i] = Look(action, page, path, original) with { OnPress = press };
        }
        ctx.Entries.Add(new ActionReportEntry(ActionStatus.ConvertedWithWarning, StreamDockActionConverter.TypeOf(action),
            location, $"{profileId}{target}/states",
            $"Se importaron {result.Length} estados al tocar. Revisa el orden y las acciones antes de aprobarlas."));
        return result;
    }

    private (ControlState Base, ControlState[]? States, StateSource? Source) Appearance(
        JsonObject action, PageSource page, string location, ProfileAction? press)
    {
        var start = VisibleIndex(action, location);
        if (action["States"] is not JsonArray { Count: >= 2 } states)
            return (Look(action, page, location, start), null, null);

        var mute = press is AudioMuteAction { Mode: "toggle" } && states.Count == 2;
        var playPause = press is MediaAction { Command: "playpause" } && states.Count == 2;
        var automatic = AutomaticStates(action);
        if (press is UnknownAction || states.Any(s => s is not JsonObject) || automatic == false
            || (!mute && !playPause && automatic != true))
        {
            ctx.Messages.Add(new(MessageSeverity.Warning, "streamdock.state-static",
                "No se pudo determinar cómo cambian los estados. Se conservó solo el aspecto visible.", location));
            return (Look(action, page, location, start), null, null);
        }

        var looks = new ControlState[states.Count];
        for (var i = 0; i < states.Count; i++)
        {
            // System states have fixed semantics. Local cycles start at the saved position.
            var original = mute ? i : (start + i) % states.Count;
            looks[i] = Look(action, page, $"{location}/States[{original}]", original);
        }

        if (mute)
        {
            ctx.Messages.Add(new(MessageSeverity.Warning, "streamdock.state-mute",
                "Los dos aspectos siguen el silencio del Mac. Comprueba que el primero sea con sonido y el segundo en silencio.", location));
            // Never let a missing field inherit the other state's image or label.
            var initial = looks[start] with
            {
                Title = looks.All(s => s.Title is not null) ? looks[start].Title : null,
                Icon = looks.All(s => s.Icon is not null) ? looks[start].Icon : null,
                Style = looks.All(s => s.Style is not null) ? looks[start].Style : null,
            };
            return (initial, looks, new StateSource { Type = "audio.muted" });
        }
        if (playPause)
            ctx.Messages.Add(new(MessageSeverity.Warning, "streamdock.state-playback",
                "Los aspectos alternan al tocar. Elige Música o Spotify en el editor para seguir la reproducción real.", location));
        return (default, looks, null);
    }

    private ControlState Look(JsonObject action, PageSource page, string location, int stateIndex)
    {
        var uuid = J.Str(action["UUID"]);
        var state = action["States"] is JsonArray states && stateIndex < states.Count ? states[stateIndex] as JsonObject : null;

        var title = state is not null && J.Str(state["Title"]) is { Length: > 0 } t && !string.IsNullOrWhiteSpace(t) ? t : null;

        IconSpec? icon;
        if (state is not null && J.Str(state["Image"]) is { } reference && !string.IsNullOrWhiteSpace(reference))
        {
            icon = ResolveIcon(reference, uuid, page, location, warnWhenMissing: true);
        }
        else
        {
            icon = DefaultIcon(action, uuid, stateIndex, page, location);
        }

        if (icon is null && title is null) title = FallbackTitle(action, uuid);

        if (state is null) return new ControlState { Title = title, Icon = icon };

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
        return new ControlState { Title = title, Icon = icon, Style = style };
    }

    /// <summary>
    /// What a key or knob with neither image nor title is called: the chosen app's name for <c>system.openApps</c>, else the
    /// Spanish name from the plugin's <c>es.json</c>, else the name its manifest gives the action, else the action's own.
    /// </summary>
    private string? FallbackTitle(JsonObject action, string? uuid)
    {
        if (StreamDockActionConverter.Kind(action) == "system.openApps" && ChosenApp(action) is { } app && J.Str(app["name"])?.Trim() is { Length: > 0 } appName)
        {
            return appName;
        }

        if (uuid is not null && images.PluginActions(uuid).Select(p => p.DisplayName).FirstOrDefault(n => n is not null) is { } shown) return shown;
        return J.Str(action["Name"])?.Trim() is { Length: > 0 } name ? name : null;
    }

    /// <summary>
    /// No image in the state: the chosen app's own image for <c>system.openApps</c>, else the default image the
    /// plugin that implements the action declares in its manifest.
    /// </summary>
    private IconSpec? DefaultIcon(JsonObject action, string? uuid, int stateIndex, PageSource page, string location)
    {
        if (StreamDockActionConverter.Kind(action) == "system.openApps"
            && AppImage(action) is { } appImage
            && ResolveIcon(appImage, null, page, location, warnWhenMissing: true) is { } fromApp)
        {
            return fromApp;
        }

        if (uuid is null) return null;
        foreach (var plugin in images.PluginActions(uuid))
        {
            if (plugin.DefaultImage(stateIndex) is not { } reference) continue;

            var result = images.LocateInPlugin(plugin, reference);
            if (result.Problem is { } problem)
            {
                ctx.Messages.Add(new(MessageSeverity.Warning, problem.Code, problem.Text, location));
                continue;
            }

            if (result.Image is { } located && Store(located, location) is { } icon) return icon;
        }

        return null;
    }

    private static string? AppImage(JsonObject action) =>
        ChosenApp(action) is { } app && J.Str(app["image"]) is { Length: > 0 } image ? image : null;

    /// <summary>The entry of <c>applications</c> that <c>appId</c> points at.</summary>
    private static JsonObject? ChosenApp(JsonObject action)
    {
        var settings = action["Settings"] as JsonObject;
        var catalog = (settings?["applications"] as JsonArray)?.ToList();
        var index = J.Int(settings?["appId"]);
        if (catalog is null || index is null || index < 0 || index >= catalog.Count) return null;
        return catalog[index.Value] as JsonObject;
    }

    private IconSpec? ResolveIcon(string reference, string? uuid, PageSource page, string location, bool warnWhenMissing)
    {
        var dirs = new[] { Path.Combine(page.Dir, "Images"), Path.Combine(rootDir, "Images") }.Distinct().ToList();
        var result = images.Locate(reference, dirs, uuid);
        if (result.Problem is { } problem)
        {
            ctx.Messages.Add(new(MessageSeverity.Warning, problem.Code, problem.Text, location));
            return null;
        }

        if (result.Image is null)
        {
            if (warnWhenMissing)
            {
                ctx.Messages.Add(new(MessageSeverity.Warning, "streamdock.image-missing",
                    $"No se encontró la imagen \"{reference.Trim()}\"; se importó sin icono.", location));
            }

            return null;
        }

        return Store(result.Image, location);
    }

    private IconSpec? Store(LocatedImage located, string location)
    {
        if (assets.TryGet(located.File, out var existing)) return new IconSpec { File = existing, MaxFps = null };

        var (loaded, problem) = images.Load(located);
        if (problem is not null)
        {
            ctx.Messages.Add(new(MessageSeverity.Warning, problem.Code, problem.Text, location));
            return null;
        }

        return new IconSpec { File = assets.Add(located.File, loaded!.FileName, loaded.Bytes), MaxFps = null };
    }

    private static string? NormalizeColor(string? color)
    {
        if (color is null || color.Length is not (7 or 9) || color[0] != '#' || !color.Skip(1).All(char.IsAsciiHexDigit)) return null;
        return color[..7].ToLowerInvariant();
    }
}
