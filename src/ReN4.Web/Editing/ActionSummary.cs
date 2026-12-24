using ReN4.Core.Actions;

namespace ReN4.Web.Editing;

/// <summary>What the summary needs to call apps, pages and profiles by their name.</summary>
public sealed record ActionNames(Func<string, string> App, Func<string, string> Page, Func<string, string> Profile);

/// <summary>What an action does in a few words, the way a person would say it: "Abre Spotify", "Aprieta ⇧⌘M".</summary>
public static class ActionSummary
{
    public static string Describe(ProfileAction? action, ActionNames names) => action switch
    {
        null => "Nada todavía",
        AppOpenAction { CycleWindows: true } a => $"Recorre las ventanas de {AppName(a, names)}",
        AppOpenAction { Toggle: true } a => $"Muestra u oculta {AppName(a, names)}",
        AppOpenAction a => $"Abre {AppName(a, names)}",
        UrlOpenAction u => $"Abre {Site(u.Url)}",
        FileOpenAction f => $"Abre {ActionSearch.FolderName(f.Path) ?? Last(f.Path)}",
        ProcessRunAction p => $"Ejecuta {Last(p.Executable)}",
        TerminalRunAction t => $"Corre «{Short(t.Command)}» en Terminal",
        HotkeyAction { Keys: null or "" } => "Aprieta un atajo, falta elegir cuál",
        HotkeyAction h => "Aprieta " + string.Concat(HotkeyParts.Parse(h.Keys).Symbols()),
        TextTypeAction t => $"Escribe «{Short(t.Text)}»",
        MediaAction { Command: "next" } => "Pasa a lo siguiente",
        MediaAction { Command: "previous" } => "Vuelve a lo anterior",
        MediaAction => "Reproduce o pausa",
        AudioVolumeAction v => Level("el volumen", v.Step, null),
        AudioMuteAction { Mode: "on" } m => $"Silencia {Muted(m)}",
        AudioMuteAction { Mode: "off" } m => $"Activa {Muted(m)}",
        AudioMuteAction m => $"Silencia o activa {Muted(m)}",
        ScreenBrightnessAction b => Level("el brillo del Mac", b.Step, b.Value),
        DeviceBrightnessAction b => Level("el brillo del N4E", b.Step, b.Value),
        PageGotoAction g => g.Page is { Length: > 0 } page ? $"Va a la página {names.Page(page)}" : "Va a una página, falta elegir cuál",
        PageNextAction => "Pasa a la página siguiente",
        PagePreviousAction => "Vuelve a la página anterior",
        ProfileSwitchAction s => s.Profile is { Length: > 0 } profile ? $"Cambia al perfil {names.Profile(profile)}" : "Cambia de perfil, falta elegir cuál",
        ProfileNextAction => "Pasa al perfil siguiente",
        ProfilePreviousAction => "Vuelve al perfil anterior",
        SequenceAction { Steps: { Count: > 0 } steps } => steps.Count == 1
            ? Describe(steps[0], names)
            : $"Hace {steps.Count} cosas: {string.Join(", ", steps.Take(2).Select(step => LowerFirst(Describe(step, names))))}{(steps.Count > 2 ? "…" : "")}",
        SequenceAction => "Hace varias cosas, falta agregarlas",
        DelayAction d => $"Espera {(d.Milliseconds ?? 0) / 1000.0:0.##} s",
        ShortcutRunAction s => $"Ejecuta el atajo «{Short(s.Name)}»",
        AppleScriptAction => "Ejecuta un AppleScript",
        _ => ActionKinds.LabelOf(action),
    };

    private static string AppName(AppOpenAction action, ActionNames names) =>
        action.BundleId is { Length: > 0 } id ? names.App(id)
        : action.Path is { Length: > 0 } path ? Path.GetFileNameWithoutExtension(path.TrimEnd('/'))
        : "una app, falta elegir cuál";

    private static string Muted(AudioMuteAction action) => action.Microphone == true ? "el micrófono" : "el sonido";

    private static string Level(string what, int? step, int? value) => (step, value) switch
    {
        (_, { } exact) => $"Pone {what} en {exact} %",
        ( < 0, _) => $"Baja {what}",
        _ => $"Sube {what}",
    };

    private static string Site(string? url)
    {
        if (string.IsNullOrWhiteSpace(url) || url is "https://" or "http://") return "una dirección, falta escribirla";
        var text = url.Contains("://") ? url[(url.IndexOf("://", StringComparison.Ordinal) + 3)..] : url;
        return Short(text.StartsWith("www.", StringComparison.Ordinal) ? text[4..].TrimEnd('/') : text.TrimEnd('/'));
    }

    private static string Last(string? path) =>
        string.IsNullOrWhiteSpace(path) ? "algo, falta elegir qué" : Short(path.TrimEnd('/').Split('/')[^1]);

    private static string Short(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return "…";
        var line = text.ReplaceLineEndings(" ");
        return line.Length <= 32 ? line : line[..31] + "…";
    }

    private static string LowerFirst(string text) => char.ToLowerInvariant(text[0]) + text[1..];
}
