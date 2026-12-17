using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using ReN4.Core.Actions;

namespace ReN4.Interchange.StreamDock;

/// <summary>State shared by the conversion of one profile.</summary>
internal sealed class ConversionContext
{
    private readonly HashSet<string> _notes = [];

    /// <summary>Id of the profile being written, used in target locations.</summary>
    public required string ProfileId { get; init; }

    /// <summary>Source profile folder name (without ".sdProfile") to the id it was imported as.</summary>
    public required IReadOnlyDictionary<string, string> ImportedProfiles { get; init; }

    public List<ActionReportEntry> Entries { get; } = [];

    public List<ReportMessage> Messages { get; } = [];

    /// <summary>Whether a macOS app bundle exists (decides between Apps and Launchpad).</summary>
    public Func<string, bool> AppExists { get; init; } = static path => Directory.Exists(path);

    /// <summary>Adds an informational message once per code.</summary>
    public void NoteOnce(string code, string text)
    {
        if (_notes.Add(code)) Messages.Add(new(MessageSeverity.Info, code, text));
    }
}

internal sealed record Conversion(ProfileAction? Action, ActionStatus Status, string Message, string? Group = null);

/// <summary>Knob actions: rotation in both directions plus the press.</summary>
internal sealed record KnobConversion(ProfileAction? OnRotateLeft, ProfileAction? OnRotateRight, ProfileAction? OnPress);

/// <summary>Converts one StreamDock action (see docs/formato-streamdock.md) into reN4 actions.</summary>
internal sealed class StreamDockActionConverter(ConversionContext ctx)
{
    private const string HotspotPrefix = "com.hotspot.streamdock.";
    private const string PluginPrefix = "com.mirabox.streamdock.";
    private const int MaxDepth = 6;

    public static string TypeOf(JsonObject source) => J.Str(source["UUID"]) ?? "(sin tipo)";

    public ProfileAction? ConvertKey(JsonObject source, string sourcePath, string targetPath, int depth = 0)
    {
        var result = Core(source, sourcePath, targetPath, depth);
        Report(source, result, sourcePath, result.Action is null ? null : targetPath);
        return result.Action;
    }

    public KnobConversion ConvertKnob(JsonObject source, string sourcePath, string targetPath)
    {
        var kind = Normalize(KindOf(source));
        switch (kind)
        {
            case "page.change":
                return Turn(source, sourcePath, targetPath, new PagePreviousAction(), new PageNextAction(), null, "Convertida a giro de la perilla.");
            case "system.volume" or "touchbar.volume":
                return Turn(source, sourcePath, targetPath,
                    new AudioVolumeAction { Step = -StreamDockMapping.VolumeStep },
                    new AudioVolumeAction { Step = StreamDockMapping.VolumeStep },
                    new AudioMuteAction { Mode = "toggle" },
                    "Convertida: girar sube o baja el volumen y presionar alterna el silencio.");
            case "device.brightness":
                return Turn(source, sourcePath, targetPath,
                    new DeviceBrightnessAction { Step = -StreamDockMapping.BrightnessStep },
                    new DeviceBrightnessAction { Step = StreamDockMapping.BrightnessStep },
                    null,
                    "Convertida: girar sube o baja el brillo del N4E.");
            case "touchbar.screen.brightness":
                return Turn(source, sourcePath, targetPath,
                    new ScreenBrightnessAction { Step = -StreamDockMapping.ScreenBrightnessKnobStep },
                    new ScreenBrightnessAction { Step = StreamDockMapping.ScreenBrightnessKnobStep },
                    null,
                    "Convertida: girar sube o baja el brillo de la pantalla del Mac.");
            case "profile.rotate":
                return Turn(source, sourcePath, targetPath, new ProfilePreviousAction(), new ProfileNextAction(), null,
                    "Convertida: girar cambia al perfil anterior o siguiente.");
            case "system.hotkey":
                return HotkeyKnob(source, sourcePath, targetPath);
            default:
                return new KnobConversion(null, null, ConvertKey(source, sourcePath, targetPath + "/onPress"));
        }
    }

    private KnobConversion Turn(JsonObject source, string sourcePath, string targetPath,
        ProfileAction left, ProfileAction right, ProfileAction? press, string message)
    {
        Report(source, new Conversion(right, ActionStatus.Converted, message), sourcePath, targetPath);
        return new KnobConversion(left, right, press);
    }

    public void ReportIgnored(JsonObject source, string sourcePath, string message) =>
        Report(source, new Conversion(null, ActionStatus.Ignored, message), sourcePath, null);

    public void ReportUnmapped(JsonObject source, string sourcePath, string message) =>
        Report(source, new Conversion(null, ActionStatus.Unsupported, message), sourcePath, null);

    public static bool IsIndicator(JsonObject source) => Kind(source) == "page.indicator";

    /// <summary>The action type without the <c>com.hotspot.streamdock.</c> prefix, with the quick actions normalized.</summary>
    public static string Kind(JsonObject source) => Normalize(KindOf(source));

    private void Report(JsonObject source, Conversion result, string sourcePath, string? target) =>
        ctx.Entries.Add(new ActionReportEntry(
            result.Status,
            TypeOf(source),
            sourcePath,
            target is null ? null : $"{ctx.ProfileId}{target}",
            result.Message,
            result.Group));

    private static string KindOf(JsonObject source)
    {
        var uuid = J.Str(source["UUID"]) ?? "";
        return uuid.StartsWith(HotspotPrefix, StringComparison.Ordinal) ? uuid[HotspotPrefix.Length..] : uuid;
    }

    /// <summary>The quick actions also come as <c>hotkey.quicktool.*</c> and <c>hotkey.quickcontrol.*</c>.</summary>
    private static string Normalize(string kind) =>
        kind.StartsWith("hotkey.quicktool.", StringComparison.Ordinal) || kind.StartsWith("hotkey.quickcontrol.", StringComparison.Ordinal)
            ? kind["hotkey.".Length..]
            : kind;

    /// <summary>"OBS" for <c>obsstudio.*</c>; the plugin's first id segment (or its friendly name) for other plugins.</summary>
    private static string? IntegrationOf(string uuid, string kind)
    {
        string? rest = null;
        if (uuid.StartsWith(PluginPrefix, StringComparison.Ordinal)) rest = uuid[PluginPrefix.Length..];
        else if (kind.StartsWith("obsstudio.", StringComparison.Ordinal)) rest = kind;
        if (rest is null) return null;

        var segment = rest.Split('.')[0];
        return StreamDockMapping.IntegrationNames.GetValueOrDefault(segment, segment);
    }

    private Conversion Core(JsonObject source, string sourcePath, string targetPath, int depth)
    {
        var uuid = J.Str(source["UUID"]);
        if (uuid is null) return Unknown(source, "La acción no tiene tipo (UUID).");

        var kind = Normalize(KindOf(source));
        if (IntegrationOf(uuid, kind) is { } integration)
        {
            return Unknown(source, $"Integración no soportada: {integration}. Se conservan el icono y el título.", $"Integración no soportada: {integration}");
        }

        var settings = source["Settings"] as JsonObject ?? new JsonObject();
        switch (kind)
        {
            case "page.indicator":
                return new Conversion(null, ActionStatus.Ignored, "Indicador visual de página: no se importa.");
            case "touchbar":
                // The container itself does nothing; what it holds is converted as the zones of the strip.
                return new Conversion(null, ActionStatus.Ignored, "Contenedor de la franja sin acciones.");
            case "system.website":
                return Website(source, settings);
            case "system.hotkey":
                return Hotkey(source, settings);
            case "profile.rotate":
                return ProfileRotate(source, settings);
            case "page.change" or "page.next":
                return new Conversion(new PageNextAction(), ActionStatus.Converted, "Cambio de página.");
            case "page.previous":
                return new Conversion(new PagePreviousAction(), ActionStatus.Converted, "Página anterior.");
            case "multiactions.routine":
                return Routine(source, settings, sourcePath, targetPath, depth);
            case "system.open":
                return Open(source, settings);
            case "system.openApps":
                return OpenApps(source, settings);
            case "device.brightness":
                return Indexed(source, settings, "brillo", idx =>
                    StreamDockMapping.BrightnessIndexes.TryGetValue(idx, out var step)
                        ? new DeviceBrightnessAction { Step = step }
                        : null);
            case "system.volume":
                return Indexed(source, settings, "volumen", idx =>
                    StreamDockMapping.VolumeIndexes.TryGetValue(idx, out var v)
                        ? v.Type == "audio.mute" ? new AudioMuteAction { Mode = "toggle" } : new AudioVolumeAction { Step = v.Step }
                        : null);
            case "system.multimedia":
                return Indexed(source, settings, "multimedia", idx =>
                    StreamDockMapping.MultimediaIndexes.TryGetValue(idx, out var cmd) ? new MediaAction { Command = cmd } : null);
            case "touchbar.volumeup" or "quickcontrol.volumeup":
                return Simple(new AudioVolumeAction { Step = StreamDockMapping.VolumeStep });
            case "touchbar.volumedown" or "quickcontrol.volumedown":
                return Simple(new AudioVolumeAction { Step = -StreamDockMapping.VolumeStep });
            case "touchbar.mute" or "quickcontrol.mute":
                return Simple(new AudioMuteAction { Mode = "toggle" });
            case "touchbar.playpause":
                return Simple(new MediaAction { Command = "playpause" });
            case "touchbar.nexttrack":
                return Simple(new MediaAction { Command = "next" });
            case "touchbar.previoustrack":
                return Simple(new MediaAction { Command = "previous" });
            case "touchbar.dispatchcenter":
                return Simple(new AppOpenAction { Path = StreamDockMapping.MissionControlApp });
            case "touchbar.launchpad":
                return Simple(new AppOpenAction
                {
                    Path = ctx.AppExists(StreamDockMapping.AppsApp) ? StreamDockMapping.AppsApp : StreamDockMapping.LaunchpadApp,
                });
            case "touchbar.siri":
                return Simple(new AppOpenAction { Path = StreamDockMapping.SiriApp });
            case "touchbar.desktopsaver":
                return Simple(new AppOpenAction { Path = StreamDockMapping.ScreenSaverApp });
            case "touchbar.screenshot":
                return new Conversion(new HotkeyAction { Keys = StreamDockMapping.ScreenshotHotkey }, ActionStatus.ConvertedWithWarning,
                    $"Se envía {StreamDockMapping.ScreenshotHotkey} (captura de pantalla de macOS): confirma que ese atajo está activo (sensible).");
            case "touchbar.sleep" or "quickcontrol.sleep":
                return new Conversion(new AppleScriptAction { Script = StreamDockMapping.SleepScript }, ActionStatus.Converted,
                    "Convertida a un script que duerme el Mac (sensible).");
            case "touchbar.volume":
                return Unknown(source, "Es un control deslizante de perilla; en una tecla no tiene equivalente.");
            case "touchbar.screen.brightness":
                return Unknown(source, "Es un control deslizante de perilla; en una tecla no tiene equivalente.");
            case "touchbar.increasescreenbrightness":
                return Simple(new ScreenBrightnessAction { Step = StreamDockMapping.ScreenBrightnessKeyStep });
            case "touchbar.decreasescreenbrightness":
                return Simple(new ScreenBrightnessAction { Step = -StreamDockMapping.ScreenBrightnessKeyStep });
            default:
                if (StreamDockMapping.QuickToolApps.TryGetValue(kind, out var app))
                {
                    return Simple(new AppOpenAction { Path = app });
                }

                if (StreamDockMapping.BrowserHotkeys.TryGetValue(kind, out var keys))
                {
                    return Simple(new HotkeyAction { Keys = keys });
                }

                return Unknown(source, kind.StartsWith("touchbar.", StringComparison.Ordinal)
                    ? "Acción del sistema sin equivalente en reN4."
                    : "Tipo de acción desconocido.");
        }
    }

    private static Conversion Simple(ProfileAction action) => new(action, ActionStatus.Converted, "Convertida.");

    private static Conversion Website(JsonObject source, JsonObject settings)
    {
        var url = J.Str(settings["path"]);
        if (string.IsNullOrWhiteSpace(url)) return Unknown(source, "El sitio web no tiene dirección.");

        var http = url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || url.StartsWith("https://", StringComparison.OrdinalIgnoreCase);
        return http
            ? new Conversion(new UrlOpenAction { Url = url }, ActionStatus.Converted, "Convertida a url.open.")
            : new Conversion(new UrlOpenAction { Url = url }, ActionStatus.ConvertedWithWarning,
                "La dirección no empieza con http ni https: reN4 la trata como acción sensible y pide aprobación.");
    }

    /// <summary>One of the three shortcut slots. <see cref="Used"/> is false for an empty slot (every code is −1).</summary>
    private readonly record struct Slot(bool Used, HotkeyAction? Action, int BadCode);

    private static List<Slot> Slots(JsonObject settings)
    {
        var slots = new List<Slot>();
        foreach (var item in (settings["Hotkeys"] as JsonArray)?.OfType<JsonObject>() ?? [])
        {
            // VKeyCode is the macOS virtual key code; NativeCode is only a fallback. -1 (or missing) means "unused".
            var vk = J.Int(item["VKeyCode"]) ?? -1;
            var native = J.Int(item["NativeCode"]) ?? -1;
            var code = vk != -1 ? vk : native;
            if (code == -1)
            {
                slots.Add(new Slot(false, null, 0));
                continue;
            }

            if (!StreamDockMapping.VirtualKeys.TryGetValue(code, out var key))
            {
                slots.Add(new Slot(true, null, code));
                continue;
            }

            var parts = new List<string>();
            if (J.Bool(item["KeyCmd"])) parts.Add("cmd");
            if (J.Bool(item["KeyCtrl"])) parts.Add("ctrl");
            if (J.Bool(item["KeyOption"])) parts.Add("alt");
            if (J.Bool(item["KeyShift"])) parts.Add("shift");
            parts.Add(key);
            slots.Add(new Slot(true, new HotkeyAction { Keys = string.Join('+', parts) }, 0));
        }

        return slots;
    }

    private static Conversion BadCode(JsonObject source, int code) =>
        Unknown(source, $"El código de tecla {code.ToString(CultureInfo.InvariantCulture)} no tiene equivalente.");

    /// <summary>On a key only the first slot is used; the other two are the knob's turns and press.</summary>
    private static Conversion Hotkey(JsonObject source, JsonObject settings)
    {
        var slots = Slots(settings);
        var others = slots.Skip(1).Count(s => s.Used);
        if (slots.Count == 0 || !slots[0].Used)
        {
            return new Conversion(null, ActionStatus.Ignored,
                others > 0 ? "Atajo vacío: solo tiene datos en las casillas 2 y 3, que son de las perillas." : "Atajo vacío.");
        }

        if (slots[0].Action is not { } action) return BadCode(source, slots[0].BadCode);

        return others > 0
            ? new Conversion(action, ActionStatus.ConvertedWithWarning,
                $"Se usó solo la primera casilla del atajo; se ignoraron {others} más (las casillas 2 y 3 son para girar y presionar una perilla) (sensible).")
            : new Conversion(action, ActionStatus.Converted, "Convertida a hotkey (sensible).");
    }

    /// <summary>On a knob the slots are: 0 = turn left, 1 = turn right, 2 = press.</summary>
    private KnobConversion HotkeyKnob(JsonObject source, string sourcePath, string targetPath)
    {
        var slots = Slots(source["Settings"] as JsonObject ?? new JsonObject());
        var used = slots.Take(3).Where(s => s.Used).ToList();
        if (used.Count == 0)
        {
            Report(source, new Conversion(null, ActionStatus.Ignored, "Atajo vacío."), sourcePath, null);
            return new KnobConversion(null, null, null);
        }

        ProfileAction? At(int i) => i < slots.Count ? slots[i].Action : null;
        var lost = Enumerable.Range(0, Math.Min(3, slots.Count)).Where(i => slots[i].Used && slots[i].Action is null).ToList();
        if (lost.Count == used.Count)
        {
            var unknown = BadCode(source, slots[lost[0]].BadCode);
            Report(source, unknown, sourcePath, targetPath + "/onPress");
            return new KnobConversion(null, null, unknown.Action);
        }

        // A slot with a key code that has no equivalent is lost on its own, with a warning; the others are kept.
        string[] names = ["giro a la izquierda", "giro a la derecha", "presionar"];
        var status = lost.Count == 0 ? ActionStatus.Converted : ActionStatus.ConvertedWithWarning;
        var message = lost.Count == 0
            ? "Convertida a giro a la izquierda, giro a la derecha y presionar (sensible)."
            : "Convertida a giro a la izquierda, giro a la derecha y presionar (sensible). No se importó: "
              + string.Join("; ", lost.Select(i => $"el {names[i]} (código de tecla {slots[i].BadCode.ToString(CultureInfo.InvariantCulture)}, sin equivalente)")) + ".";
        Report(source, new Conversion(At(0) ?? At(1) ?? At(2), status, message), sourcePath, targetPath);
        return new KnobConversion(At(0), At(1), At(2));
    }

    private Conversion ProfileRotate(JsonObject source, JsonObject settings)
    {
        // An empty ProfileUUID is the same as none: StreamDock fills the field with "" when nothing is chosen.
        var target = J.Str(settings["ProfileUUID"])?.Trim();
        // Without a target, StreamDock's "rotate" steps through the profiles.
        if (string.IsNullOrEmpty(target)) return new Conversion(new ProfileNextAction(), ActionStatus.Converted, "Convertida a perfil siguiente.");

        var key = target.EndsWith(".sdProfile", StringComparison.OrdinalIgnoreCase) ? target[..^".sdProfile".Length] : target;
        return ctx.ImportedProfiles.TryGetValue(key, out var id)
            ? new Conversion(new ProfileSwitchAction { Profile = id }, ActionStatus.Converted, $"Cambio al perfil importado \"{id}\".")
            : Unknown(source, "El perfil de destino no se importó; importa también ese perfil para conservar el enlace.");
    }

    private Conversion Open(JsonObject source, JsonObject settings)
    {
        var path = J.Str(settings["path"]);
        if (string.IsNullOrWhiteSpace(path))
        {
            // StreamDock lets you drop the action on a key and configure it later: keep the key's icon and title.
            return new Conversion(null, ActionStatus.Ignored, "Sin configurar: no indica qué abrir.");
        }

        return path.TrimEnd('/').EndsWith(".app", StringComparison.OrdinalIgnoreCase)
            ? new Conversion(new AppOpenAction { Path = path }, ActionStatus.Converted, "Convertida a app.open.")
            : new Conversion(new FileOpenAction { Path = path }, ActionStatus.Converted, "Convertida a file.open.");
    }

    /// <summary>
    /// <c>applications</c> is the catalog of every installed app and <c>appId</c> is the index (from 0) of the chosen one:
    /// only that one is opened.
    /// </summary>
    private static Conversion OpenApps(JsonObject source, JsonObject settings)
    {
        var catalog = (settings["applications"] as JsonArray)?.ToList() ?? [];
        if (catalog.Count == 0) return Unknown(source, "No indica qué app abrir.");

        var index = J.Int(settings["appId"]);
        if (index is null) return Unknown(source, "No indica cuál app del catálogo abrir (appId).");
        if (index < 0 || index >= catalog.Count)
        {
            return Unknown(source, $"El índice {index} (appId) está fuera del catálogo de {catalog.Count} apps.");
        }

        var path = catalog[index.Value] is JsonObject app ? J.Str(app["path"]) : null;
        return string.IsNullOrWhiteSpace(path)
            ? Unknown(source, $"La app {index} del catálogo no tiene ruta.")
            : new Conversion(new AppOpenAction { Path = path }, ActionStatus.Converted, "Convertida a app.open con la app elegida del catálogo.");
    }

    private static Conversion Indexed(JsonObject source, JsonObject settings, string what, Func<int, ProfileAction?> build)
    {
        var idx = J.Int(settings["actionIdx"]);
        if (idx is null) return Unknown(source, $"La acción de {what} no indica su índice (actionIdx).");

        return build(idx.Value) is { } action
            ? new Conversion(action, ActionStatus.ConvertedWithWarning, $"El significado del índice {idx} (actionIdx) en {what} no está confirmado.")
            : Unknown(source, $"El índice {idx} (actionIdx) de {what} no tiene equivalente conocido.");
    }

    private Conversion Routine(JsonObject source, JsonObject settings, string sourcePath, string targetPath, int depth)
    {
        var list = (source["Actions"] ?? settings["Actions"]) as JsonArray;
        if (list is null || list.Count == 0) return Unknown(source, "La multiacción no tiene pasos.");
        if (depth >= MaxDepth) return Unknown(source, "La multiacción está anidada demasiado profundo.");

        var delays = ((source["MultiActionDelays"] ?? settings["MultiActionDelays"]) as JsonArray)?.Select(d => J.Int(d)).ToList() ?? [];
        if (delays.Count > 0) ctx.NoteOnce("streamdock.delays", "Las demoras de las multiacciones (MultiActionDelays) se interpretaron como milisegundos entre pasos; conviene verificarlo.");

        var steps = new List<ProfileAction>();
        var problems = 0;
        var items = list.OfType<JsonObject>().ToList();
        for (var i = 0; i < items.Count; i++)
        {
            var childSource = $"{sourcePath}/Actions[{i}]";
            var childTarget = $"{targetPath}/steps/{steps.Count}";
            var child = Core(items[i], childSource, childTarget, depth + 1);
            Report(items[i], child, childSource, child.Action is null ? null : childTarget);
            if (child.Action is null) continue;
            if (child.Status is ActionStatus.Unsupported or ActionStatus.ConvertedWithWarning) problems++;

            steps.Add(child.Action);
            if (i < items.Count - 1 && i < delays.Count && delays[i] is > 0 and var ms)
            {
                steps.Add(new DelayAction { Milliseconds = Math.Min(ms, 300_000) });
            }
        }

        if (steps.Count == 0) return Unknown(source, "Ningún paso de la multiacción se pudo convertir.");

        var cycle = J.Bool(settings["enablingCycle"]);
        var warn = problems > 0 || cycle;
        var message = "Convertida a sequence.";
        if (cycle) message += " Se conservó la secuencia sin repetirla. El ciclo de una rutina (enablingCycle) no equivale a alternar estados al tocar.";
        if (problems > 0) message += $" {problems} paso(s) con aviso o sin equivalente.";
        return new Conversion(new SequenceAction { Steps = steps, OnError = "continue" },
            warn ? ActionStatus.ConvertedWithWarning : ActionStatus.Converted, message);
    }

    /// <summary>Keeps the original JSON (without device identifiers) so no information is lost.</summary>
    private static Conversion Unknown(JsonObject source, string message, string? group = null)
    {
        var original = (JsonObject)source.DeepClone();
        Strip(original);
        var wrapper = new JsonObject
        {
            ["type"] = TypeOf(source),
            ["source"] = "streamdock",
            ["original"] = original,
        };
        using var doc = JsonDocument.Parse(wrapper.ToJsonString());
        return new Conversion(new UnknownAction(doc.RootElement.Clone()), ActionStatus.Unsupported, message, group);
    }

    private static void Strip(JsonNode? node)
    {
        switch (node)
        {
            case JsonObject o:
                o.Remove("DeviceUUID");
                o.Remove("DeviceSerialNumber");
                foreach (var child in o.Select(p => p.Value).ToList()) Strip(child);
                break;
            case JsonArray a:
                foreach (var child in a) Strip(child);
                break;
        }
    }
}

/// <summary>Lenient reading of JSON values: StreamDock stores numbers and flags as numbers, text or booleans.</summary>
internal static class J
{
    public static string? Str(JsonNode? node) =>
        node is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;

    public static int? Int(JsonNode? node)
    {
        if (node is not JsonValue v) return null;
        if (v.TryGetValue<int>(out var i)) return i;
        if (v.TryGetValue<double>(out var d) && d is >= int.MinValue and <= int.MaxValue) return (int)d;
        return v.TryGetValue<string>(out var s) && int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed)
            ? parsed
            : null;
    }

    public static bool Bool(JsonNode? node)
    {
        if (node is not JsonValue v) return false;
        if (v.TryGetValue<bool>(out var b)) return b;
        if (v.TryGetValue<double>(out var d)) return d != 0;
        return v.TryGetValue<string>(out var s) && (s.Equals("true", StringComparison.OrdinalIgnoreCase) || s == "1");
    }
}
