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

    /// <summary>Adds an informational message once per code.</summary>
    public void NoteOnce(string code, string text)
    {
        if (_notes.Add(code)) Messages.Add(new(MessageSeverity.Info, code, text));
    }
}

internal sealed record Conversion(ProfileAction? Action, ActionStatus Status, string Message);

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
        var kind = KindOf(source);
        (ProfileAction Left, ProfileAction Right)? turn = kind switch
        {
            "page.change" => (new PagePreviousAction(), new PageNextAction()),
            "system.volume" or "touchbar.volume" =>
                (new AudioVolumeAction { Step = -StreamDockMapping.VolumeStep }, new AudioVolumeAction { Step = StreamDockMapping.VolumeStep }),
            "device.brightness" or "touchbar.screen.brightness" =>
                (new DeviceBrightnessAction { Step = -StreamDockMapping.BrightnessStep }, new DeviceBrightnessAction { Step = StreamDockMapping.BrightnessStep }),
            _ => null,
        };

        if (turn is { } t)
        {
            var warn = kind is "device.brightness" or "touchbar.screen.brightness";
            Report(source,
                new Conversion(t.Right, warn ? ActionStatus.ConvertedWithWarning : ActionStatus.Converted,
                    warn ? $"Giro a la derecha sube el brillo {StreamDockMapping.BrightnessStep}; el valor del paso es una suposición." : "Convertida a giro de la perilla."),
                sourcePath, targetPath);
            return new KnobConversion(t.Left, t.Right, null);
        }

        return new KnobConversion(null, null, ConvertKey(source, sourcePath, targetPath + "/onPress"));
    }

    public void ReportIgnored(JsonObject source, string sourcePath, string message) =>
        Report(source, new Conversion(null, ActionStatus.Ignored, message), sourcePath, null);

    public void ReportUnmapped(JsonObject source, string sourcePath, string message) =>
        Report(source, new Conversion(null, ActionStatus.Unsupported, message), sourcePath, null);

    public static bool IsIndicator(JsonObject source) => KindOf(source) == "page.indicator";

    private void Report(JsonObject source, Conversion result, string sourcePath, string? target) =>
        ctx.Entries.Add(new ActionReportEntry(
            result.Status,
            TypeOf(source),
            sourcePath,
            target is null ? null : $"{ctx.ProfileId}{target}",
            result.Message));

    private static string KindOf(JsonObject source)
    {
        var uuid = J.Str(source["UUID"]) ?? "";
        return uuid.StartsWith(HotspotPrefix, StringComparison.Ordinal) ? uuid[HotspotPrefix.Length..] : uuid;
    }

    private Conversion Core(JsonObject source, string sourcePath, string targetPath, int depth)
    {
        var uuid = J.Str(source["UUID"]);
        if (uuid is null) return Unknown(source, "La acción no tiene tipo (UUID).");
        if (uuid.StartsWith(PluginPrefix, StringComparison.Ordinal))
        {
            return Unknown(source, "Complemento no soportado: se conservan el icono y el título.");
        }

        var settings = source["Settings"] as JsonObject ?? new JsonObject();
        var kind = KindOf(source);
        switch (kind)
        {
            case "page.indicator":
                return new Conversion(null, ActionStatus.Ignored, "Indicador visual de página: no se importa.");
            case "system.website":
                return Website(source, settings);
            case "system.hotkey":
                return Hotkeys(source, settings);
            case "profile.rotate":
                return ProfileRotate(source, settings);
            case "page.change":
                return new Conversion(new PageNextAction(), ActionStatus.Converted, "Cambio de página.");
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
            case "touchbar.volumeup":
                return Simple(new AudioVolumeAction { Step = StreamDockMapping.VolumeStep });
            case "touchbar.volumedown":
                return Simple(new AudioVolumeAction { Step = -StreamDockMapping.VolumeStep });
            case "touchbar.mute":
                return Simple(new AudioMuteAction { Mode = "toggle" });
            case "touchbar.playpause":
                return Simple(new MediaAction { Command = "playpause" });
            case "touchbar.nexttrack":
                return Simple(new MediaAction { Command = "next" });
            case "touchbar.previoustrack":
                return Simple(new MediaAction { Command = "previous" });
            case "touchbar.volume" or "touchbar.screen.brightness":
                return Unknown(source, "Es un control deslizante de perilla; en una tecla no tiene equivalente.");
            default:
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

    private static Conversion Hotkeys(JsonObject source, JsonObject settings)
    {
        var steps = new List<ProfileAction>();
        foreach (var item in (settings["Hotkeys"] as JsonArray)?.OfType<JsonObject>() ?? [])
        {
            // VKeyCode is the macOS virtual key code; NativeCode is only a fallback. -1 (or missing) means "unused".
            var vk = J.Int(item["VKeyCode"]) ?? -1;
            var native = J.Int(item["NativeCode"]) ?? -1;
            var code = vk != -1 ? vk : native;
            if (code == -1) continue;

            if (!StreamDockMapping.VirtualKeys.TryGetValue(code, out var key))
            {
                return Unknown(source, $"El código de tecla {code.ToString(CultureInfo.InvariantCulture)} no tiene equivalente.");
            }

            var parts = new List<string>();
            if (J.Bool(item["KeyCmd"])) parts.Add("cmd");
            if (J.Bool(item["KeyCtrl"])) parts.Add("ctrl");
            if (J.Bool(item["KeyOption"])) parts.Add("alt");
            if (J.Bool(item["KeyShift"])) parts.Add("shift");
            parts.Add(key);
            steps.Add(new HotkeyAction { Keys = string.Join('+', parts) });
        }

        if (steps.Count == 0) return new Conversion(null, ActionStatus.Ignored, "Atajo vacío.");
        return steps.Count == 1
            ? new Conversion(steps[0], ActionStatus.Converted, "Convertida a hotkey (sensible).")
            : new Conversion(new SequenceAction { Steps = steps, OnError = "stop" }, ActionStatus.Converted, "Varios atajos convertidos a una secuencia (sensible).");
    }

    private Conversion ProfileRotate(JsonObject source, JsonObject settings)
    {
        var target = J.Str(settings["ProfileUUID"]);
        // Without a target, StreamDock's "rotate" steps through the profiles.
        if (target is null) return new Conversion(new ProfileNextAction(), ActionStatus.Converted, "Convertida a perfil siguiente.");

        var key = target.EndsWith(".sdProfile", StringComparison.OrdinalIgnoreCase) ? target[..^".sdProfile".Length] : target;
        return ctx.ImportedProfiles.TryGetValue(key, out var id)
            ? new Conversion(new ProfileSwitchAction { Profile = id }, ActionStatus.Converted, $"Cambio al perfil importado \"{id}\".")
            : Unknown(source, "El perfil de destino no se importó; importa también ese perfil para conservar el enlace.");
    }

    private Conversion Open(JsonObject source, JsonObject settings)
    {
        var path = J.Str(settings["path"]);
        if (string.IsNullOrWhiteSpace(path)) return Unknown(source, "No indica qué abrir.");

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
        if (cycle) message += " El modo cíclico (enablingCycle) no existe en reN4 y se ignoró.";
        if (problems > 0) message += $" {problems} paso(s) con aviso o sin equivalente.";
        return new Conversion(new SequenceAction { Steps = steps, OnError = "continue" },
            warn ? ActionStatus.ConvertedWithWarning : ActionStatus.Converted, message);
    }

    /// <summary>Keeps the original JSON (without device identifiers) so no information is lost.</summary>
    private static Conversion Unknown(JsonObject source, string message)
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
        return new Conversion(new UnknownAction(doc.RootElement.Clone()), ActionStatus.Unsupported, message);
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
