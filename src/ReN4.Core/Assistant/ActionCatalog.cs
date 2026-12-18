using ReN4.Core.Actions;
using ReN4.Core.Validation;

namespace ReN4.Core.Assistant;

/// <summary>The kind of value a parameter takes. <see cref="Choice"/> parameters list their allowed values.</summary>
public enum ParameterKind
{
    Text,
    Integer,
    Boolean,
    Choice,
    TextList,
    TextMap,
    ActionList,
}

/// <param name="Required">
/// Always needed. Parameters that are needed "one or the other" (for example <c>bundleId</c> or <c>path</c>)
/// are not marked here: their description says so.
/// </param>
public sealed record ActionParameter(
    string Name,
    ParameterKind Kind,
    bool Required,
    string Description,
    IReadOnlyList<string>? Values = null,
    int? Min = null,
    int? Max = null)
{
    /// <summary>How the guide and the CLI write the type: "texto", "entero de -100 a 100", "uno de: a, b"...</summary>
    public string KindText => Kind switch
    {
        ParameterKind.Text => "texto",
        ParameterKind.Integer => Min is { } lo && Max is { } hi ? $"entero de {lo} a {hi}" : "entero",
        ParameterKind.Boolean => "verdadero o falso",
        ParameterKind.Choice => "uno de: " + string.Join(", ", Values ?? []),
        ParameterKind.TextList => "lista de textos",
        ParameterKind.TextMap => "objeto de textos",
        ParameterKind.ActionList => "lista de acciones",
        _ => "",
    };
}

/// <summary>Whether running an action needs the user's approval (plan §8).</summary>
public enum Sensitivity
{
    No,
    Yes,
    /// <summary>Depends on the content: see <see cref="ActionInfo.SensitiveNote"/>.</summary>
    Depends,
}

/// <param name="Example">A complete, valid action as JSON. A test checks that it parses, validates and is of this type.</param>
public sealed record ActionInfo(
    string Type,
    string Label,
    string Group,
    string Help,
    IReadOnlyList<ActionParameter> Parameters,
    Sensitivity Sensitivity,
    string Example,
    string? SensitiveNote = null);

public static class ActionGroups
{
    public const string AppsAndFiles = "Apps y archivos";
    public const string Commands = "Comandos";
    public const string Keyboard = "Teclado";
    public const string System = "Sistema";
    public const string Navigation = "Navegación";
    public const string Flows = "Flujos";
    public const string Automation = "Automatización";
}

/// <summary>
/// Every action type with its Spanish name, help, parameters and an example. The editor, the assistant guide and
/// <c>ren4 actions</c> read it; a test compares it with <c>schemas/profile.v1.json</c> so none can drift.
/// </summary>
public static class ActionCatalog
{
    private static ActionParameter Text(string name, bool required, string description) =>
        new(name, ParameterKind.Text, required, description);

    private static ActionParameter Int(string name, bool required, string description, int? min = null, int? max = null) =>
        new(name, ParameterKind.Integer, required, description, Min: min, Max: max);

    private static ActionParameter Flag(string name, string description) =>
        new(name, ParameterKind.Boolean, false, description);

    private static ActionParameter Choice(string name, bool required, string description, params string[] values) =>
        new(name, ParameterKind.Choice, required, description, values);

    private static readonly ActionParameter Feedback = Choice("feedback", false,
        "silent por defecto. Con system, macOS muestra el indicador y decide el tamaño de cada paso.", "silent", "system");

    public static IReadOnlyList<ActionInfo> All { get; } =
    [
        new(ActionTypes.AppOpen, "Abrir o enfocar una app", ActionGroups.AppsAndFiles,
            "Abre la app o la trae al frente si ya está abierta.",
            [
                Text("bundleId", false, "Identificador de la app, por ejemplo com.apple.Safari. Indica este o path."),
                Text("path", false, "Ruta de la app (.app), por ejemplo /Applications/Safari.app. Indica este o bundleId."),
                Flag("cycleWindows", "Al frente recorre las ventanas visibles de la app. Incompatible con toggle."),
                Flag("toggle", "Si es true y la app ya está al frente, la oculta sin cerrarla. Por defecto es false."),
            ],
            Sensitivity.No,
            """{ "type": "app.open", "bundleId": "com.apple.Safari" }"""),
        new(ActionTypes.UrlOpen, "Abrir una dirección web", ActionGroups.AppsAndFiles,
            "Abre la dirección en el navegador predeterminado.",
            [Text("url", true, "Dirección a abrir, con http:// o https://.")],
            Sensitivity.Depends,
            """{ "type": "url.open", "url": "https://calendar.google.com" }""",
            "Solo las direcciones que no son http ni https lo son."),
        new(ActionTypes.FileOpen, "Abrir un archivo o carpeta", ActionGroups.AppsAndFiles,
            "Lo abre con la app que macOS tenga asignada.",
            [Text("path", true, "Ruta del archivo o carpeta. Acepta ~ y variables.")],
            Sensitivity.No,
            """{ "type": "file.open", "path": "~/Documents" }"""),
        new(ActionTypes.ProcessRun, "Ejecutar un programa", ActionGroups.Commands,
            "Recomendada para comandos: programa y argumentos van por separado, sin intérprete.",
            [
                Text("executable", true, "Ruta completa del programa, por ejemplo /usr/bin/open."),
                new("args", ParameterKind.TextList, false, "Argumentos, uno por elemento."),
                Text("workingDirectory", false, "Carpeta de trabajo. Acepta ~ y variables."),
                new("env", ParameterKind.TextMap, false, "Variables de entorno adicionales."),
                Int("timeoutSeconds", false, "Tiempo límite en segundos.", 1, ProfileValidator.MaxTimeoutSeconds),
                Flag("showResult", "Muestra el resultado (éxito o error) en la tecla."),
            ],
            Sensitivity.Yes,
            """{ "type": "process.run", "executable": "/usr/bin/open", "args": ["-a", "Calculator"] }"""),
        new(ActionTypes.TerminalRun, "Comando en Terminal", ActionGroups.Commands,
            "Abre una ventana de Terminal y escribe el comando. Admite |, && y redirecciones.",
            [
                Text("command", true, "Comando completo."),
                Text("workingDirectory", false, "Carpeta de trabajo. Acepta ~ y variables."),
                Flag("keepOpen", "Deja la consola abierta al terminar."),
            ],
            Sensitivity.Yes,
            """{ "type": "terminal.run", "command": "git pull && git status", "workingDirectory": "~/proyectos/api", "keepOpen": true }"""),
        new(ActionTypes.Hotkey, "Atajo de teclado", ActionGroups.Keyboard,
            "Envía una combinación de teclas a la app que esté al frente.",
            [Text("keys", true, "Modificadores y una tecla, separados por +. Modificadores: cmd, shift, alt, ctrl. Ejemplo: cmd+shift+4.")],
            Sensitivity.Yes,
            """{ "type": "hotkey", "keys": "cmd+shift+4" }"""),
        new(ActionTypes.TextType, "Escribir texto", ActionGroups.Keyboard,
            "Escribe el texto con el teclado, como si lo tecleara una persona.",
            [Text("text", true, "Texto a escribir.")],
            Sensitivity.Yes,
            """{ "type": "text.type", "text": "Gracias por tu mensaje." }"""),
        new(ActionTypes.Media, "Multimedia", ActionGroups.System,
            "Reproducir o pausar, siguiente y anterior.",
            [Choice("command", true, "Qué hacer con la reproducción.", "playpause", "next", "previous")],
            Sensitivity.No,
            """{ "type": "media", "command": "playpause" }"""),
        new(ActionTypes.AudioVolume, "Volumen", ActionGroups.System,
            "Sube o baja el volumen del Mac.",
            [Int("step", true, "Cambio en puntos porcentuales; negativo baja el volumen. No puede ser 0.", -100, 100), Feedback],
            Sensitivity.No,
            """{ "type": "audio.volume", "step": 5, "feedback": "system" }"""),
        new(ActionTypes.AudioMute, "Silencio", ActionGroups.System,
            "Activa, desactiva o alterna el silencio.",
            [Choice("mode", true, "Alternar, silenciar o quitar el silencio.", "toggle", "on", "off"), Feedback,
                Flag("microphone", "Controla el micrófono predeterminado. Omite feedback en ese caso.")],
            Sensitivity.Depends,
            """{ "type": "audio.mute", "mode": "toggle" }""",
            "Requiere aprobación si microphone es true."),
        new(ActionTypes.DeviceBrightness, "Brillo del equipo", ActionGroups.System,
            "Cambia el brillo de las pantallas del N4E (no del Mac).",
            [
                Int("step", false, "Cambio relativo en puntos porcentuales. Indica este o value, no ambos.", -100, 100),
                Int("value", false, "Brillo absoluto. Indica este o step, no ambos.", 0, 100),
            ],
            Sensitivity.No,
            """{ "type": "device.brightness", "step": 10 }"""),
        new(ActionTypes.ScreenBrightness, "Brillo de la pantalla", ActionGroups.System,
            "Cambia el brillo de la pantalla del Mac. Usa pasos si el Mac no admite el valor exacto.",
            [
                Int("step", false, "Cambio relativo en puntos porcentuales. No puede ser 0. Indica este o value, no ambos.", -100, 100),
                Int("value", false, "Brillo absoluto. Indica este o step, no ambos.", 0, 100),
            ],
            Sensitivity.No,
            """{ "type": "screen.brightness", "step": 10 }"""),
        new(ActionTypes.PageGoto, "Ir a una página", ActionGroups.Navigation,
            "Salta a otra página del mismo perfil.",
            [Text("page", true, "Id de una página que exista en este perfil.")],
            Sensitivity.No,
            """{ "type": "page.goto", "page": "principal" }"""),
        new(ActionTypes.PageNext, "Página siguiente", ActionGroups.Navigation,
            "Avanza una página; después de la última vuelve a la primera, salvo que lo desactives.",
            [Flag("wrap", "Por defecto true. Con false se queda en la última página.")],
            Sensitivity.No,
            """{ "type": "page.next" }"""),
        new(ActionTypes.PagePrevious, "Página anterior", ActionGroups.Navigation,
            "Retrocede una página.",
            [Flag("wrap", "Por defecto true. Con false se queda en la primera página.")],
            Sensitivity.No,
            """{ "type": "page.previous" }"""),
        new(ActionTypes.ProfileSwitch, "Cambiar de perfil", ActionGroups.Navigation,
            "Activa otro perfil en el equipo.",
            [Text("profile", true, "Id de un perfil que exista (o que importes a la vez).")],
            Sensitivity.No,
            """{ "type": "profile.switch", "profile": "general" }"""),
        new(ActionTypes.ProfileNext, "Perfil siguiente", ActionGroups.Navigation,
            "Activa el perfil siguiente y, después del último, vuelve al primero.",
            [],
            Sensitivity.No,
            """{ "type": "profile.next" }"""),
        new(ActionTypes.ProfilePrevious, "Perfil anterior", ActionGroups.Navigation,
            "Activa el perfil anterior y, antes del primero, salta al último.",
            [],
            Sensitivity.No,
            """{ "type": "profile.previous" }"""),
        new(ActionTypes.Sequence, "Secuencia (multiacción)", ActionGroups.Flows,
            "Ejecuta varias acciones una detrás de otra.",
            [
                new("steps", ParameterKind.ActionList, true, "Acciones, en orden. Al menos una; pueden ser otra secuencia."),
                Choice("onError", false, "Qué hacer si un paso falla. Por defecto stop.", "stop", "continue"),
            ],
            Sensitivity.Depends,
            """{ "type": "sequence", "steps": [ { "type": "app.open", "bundleId": "com.apple.Notes" }, { "type": "delay", "milliseconds": 500 }, { "type": "hotkey", "keys": "cmd+n" } ] }""",
            "Es sensible si algún paso lo es."),
        new(ActionTypes.Delay, "Espera", ActionGroups.Flows,
            "Pausa antes del siguiente paso de una secuencia.",
            [Int("milliseconds", true, "Tiempo de espera en milisegundos.", 0, ProfileValidator.MaxDelayMilliseconds)],
            Sensitivity.No,
            """{ "type": "delay", "milliseconds": 500 }"""),
        new(ActionTypes.ShortcutRun, "Atajo de Apple", ActionGroups.Automation,
            "Ejecuta un atajo de la app Atajos de macOS.",
            [Text("name", true, "Nombre exacto del atajo.")],
            Sensitivity.Yes,
            """{ "type": "shortcut.run", "name": "Modo concentración" }"""),
        new(ActionTypes.AppleScript, "AppleScript", ActionGroups.Automation,
            "Ejecuta un script de AppleScript.",
            [Text("script", true, "Código AppleScript.")],
            Sensitivity.Yes,
            """{ "type": "applescript", "script": "display notification \"Listo\"" }"""),
    ];

    public static IEnumerable<IGrouping<string, ActionInfo>> Grouped => All.GroupBy(a => a.Group);

    public static ActionInfo? Find(string type) => All.FirstOrDefault(a => a.Type == type);
}
