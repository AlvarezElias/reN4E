using ReN4.Core.Actions;

namespace ReN4.Web.Editing;

public sealed record ActionKind(string Type, string Label, string Group, string Help, Func<ProfileAction> Create);

/// <summary>The action types the editor can create, with Spanish names for the pickers.</summary>
public static class ActionKinds
{
    public const string AppsAndFiles = "Apps y archivos";
    public const string Commands = "Comandos";
    public const string Keyboard = "Teclado";
    public const string System = "Sistema";
    public const string Navigation = "Navegación";
    public const string Flows = "Flujos";
    public const string Automation = "Automatización";

    public static IReadOnlyList<ActionKind> All { get; } =
    [
        new(ActionTypes.AppOpen, "Abrir o enfocar una app", AppsAndFiles, "Abre la app o la trae al frente si ya está abierta.", () => new AppOpenAction()),
        new(ActionTypes.UrlOpen, "Abrir una dirección web", AppsAndFiles, "Abre la dirección en el navegador predeterminado.", () => new UrlOpenAction { Url = "https://" }),
        new(ActionTypes.FileOpen, "Abrir un archivo o carpeta", AppsAndFiles, "Lo abre con la app que macOS tenga asignada.", () => new FileOpenAction()),
        new(ActionTypes.ProcessRun, "Ejecutar un programa", Commands, "Recomendada para comandos: programa y argumentos van por separado, sin intérprete.", () => new ProcessRunAction()),
        new(ActionTypes.TerminalRun, "Comando en Terminal", Commands, "Abre una ventana de Terminal y escribe el comando. Admite |, && y redirecciones.", () => new TerminalRunAction()),
        new(ActionTypes.Hotkey, "Atajo de teclado", Keyboard, "Envía una combinación de teclas a la app que esté al frente.", () => new HotkeyAction()),
        new(ActionTypes.TextType, "Escribir texto", Keyboard, "Escribe el texto con el teclado, como si lo tecleara una persona.", () => new TextTypeAction()),
        new(ActionTypes.Media, "Multimedia", System, "Reproducir o pausar, siguiente y anterior.", () => new MediaAction { Command = "playpause" }),
        new(ActionTypes.AudioVolume, "Volumen", System, "Sube o baja el volumen del Mac.", () => new AudioVolumeAction { Step = 5 }),
        new(ActionTypes.AudioMute, "Silencio", System, "Activa, desactiva o alterna el silencio.", () => new AudioMuteAction { Mode = "toggle" }),
        new(ActionTypes.DeviceBrightness, "Brillo del equipo", System, "Cambia el brillo de las pantallas del N4E.", () => new DeviceBrightnessAction { Step = 10 }),
        new(ActionTypes.ScreenBrightness, "Brillo de la pantalla", System, "Sube o baja el brillo de la pantalla del Mac.", () => new ScreenBrightnessAction { Step = 10 }),
        new(ActionTypes.PageGoto, "Ir a una página", Navigation, "Salta a otra página del mismo perfil.", () => new PageGotoAction()),
        new(ActionTypes.PageNext, "Página siguiente", Navigation, "Avanza una página; después de la última vuelve a la primera, salvo que lo desactives.", () => new PageNextAction()),
        new(ActionTypes.PagePrevious, "Página anterior", Navigation, "Retrocede una página.", () => new PagePreviousAction()),
        new(ActionTypes.ProfileSwitch, "Cambiar de perfil", Navigation, "Activa otro perfil en el equipo.", () => new ProfileSwitchAction()),
        new(ActionTypes.ProfileNext, "Perfil siguiente", Navigation, "Activa el perfil siguiente y, después del último, vuelve al primero.", () => new ProfileNextAction()),
        new(ActionTypes.ProfilePrevious, "Perfil anterior", Navigation, "Activa el perfil anterior y, antes del primero, salta al último.", () => new ProfilePreviousAction()),
        new(ActionTypes.Sequence, "Secuencia (multiacción)", Flows, "Ejecuta varias acciones una detrás de otra.", () => new SequenceAction { Steps = [] }),
        new(ActionTypes.Delay, "Espera", Flows, "Pausa antes del siguiente paso de una secuencia.", () => new DelayAction { Milliseconds = 500 }),
        new(ActionTypes.ShortcutRun, "Atajo de Apple", Automation, "Ejecuta un atajo de la app Atajos de macOS.", () => new ShortcutRunAction()),
        new(ActionTypes.AppleScript, "AppleScript", Automation, "Ejecuta un script de AppleScript.", () => new AppleScriptAction()),
    ];

    public static IEnumerable<IGrouping<string, ActionKind>> Grouped => All.GroupBy(k => k.Group);

    /// <summary>Kinds that make sense as a step: a sequence can hold anything, including another sequence.</summary>
    public static IReadOnlyList<ActionKind> Steps => All;

    public static ActionKind? Find(string type) => All.FirstOrDefault(k => k.Type == type);

    public static string LabelOf(ProfileAction? action) => action switch
    {
        null => "Sin acción",
        UnknownAction u => $"Desconocida ({u.Type})",
        _ => Find(action.Type)?.Label ?? action.Type,
    };

    public static ProfileAction? Create(string type) => Find(type)?.Create();

    public static readonly string[] MediaCommands = ["playpause", "next", "previous"];
    public static readonly string[] MuteModes = ["toggle", "on", "off"];

    public static string MediaLabel(string command) => command switch
    {
        "playpause" => "Reproducir / pausar",
        "next" => "Siguiente",
        "previous" => "Anterior",
        _ => command,
    };

    public static string MuteLabel(string mode) => mode switch
    {
        "toggle" => "Alternar",
        "on" => "Silenciar",
        "off" => "Quitar el silencio",
        _ => mode,
    };
}
