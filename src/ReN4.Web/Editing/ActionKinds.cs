using ReN4.Core.Assistant;
using ReN4.Core.Actions;

namespace ReN4.Web.Editing;

public sealed record ActionKind(string Type, string Label, string Group, string Help, Func<ProfileAction> Create);

/// <summary>The action types the editor can create, with Spanish names for the pickers.</summary>
public static class ActionKinds
{
    public static IReadOnlyList<ActionKind> All { get; } = ActionCatalog.All
        .Select(info => new ActionKind(info.Type, info.Label, info.Group, info.Help, () => DefaultAction(info.Type)))
        .ToArray();

    private static ProfileAction DefaultAction(string type) => type switch
    {
        ActionTypes.AppOpen => new AppOpenAction(),
        ActionTypes.UrlOpen => new UrlOpenAction { Url = "https://" },
        ActionTypes.FileOpen => new FileOpenAction(),
        ActionTypes.ProcessRun => new ProcessRunAction(),
        ActionTypes.TerminalRun => new TerminalRunAction(),
        ActionTypes.Hotkey => new HotkeyAction(),
        ActionTypes.TextType => new TextTypeAction(),
        ActionTypes.Media => new MediaAction { Command = "playpause" },
        ActionTypes.AudioVolume => new AudioVolumeAction { Step = 5 },
        ActionTypes.AudioMute => new AudioMuteAction { Mode = "toggle" },
        ActionTypes.DeviceBrightness => new DeviceBrightnessAction { Step = 10 },
        ActionTypes.ScreenBrightness => new ScreenBrightnessAction { Step = 10 },
        ActionTypes.PageGoto => new PageGotoAction(),
        ActionTypes.PageNext => new PageNextAction(),
        ActionTypes.PagePrevious => new PagePreviousAction(),
        ActionTypes.ProfileSwitch => new ProfileSwitchAction(),
        ActionTypes.ProfileNext => new ProfileNextAction(),
        ActionTypes.ProfilePrevious => new ProfilePreviousAction(),
        ActionTypes.Sequence => new SequenceAction { Steps = [] },
        ActionTypes.Delay => new DelayAction { Milliseconds = 500 },
        ActionTypes.ShortcutRun => new ShortcutRunAction(),
        ActionTypes.AppleScript => new AppleScriptAction(),
        _ => throw new ArgumentOutOfRangeException(nameof(type)),
    };

    public static IEnumerable<IGrouping<string, ActionKind>> Grouped => All.GroupBy(k => k.Group);

    /// <summary>Kinds that make sense as a step: a sequence can hold anything, including another sequence.</summary>
    public static IReadOnlyList<ActionKind> Steps => All;

    public static ActionKind? Find(string type) => All.FirstOrDefault(k => k.Type == type);

    public static string LabelOf(ProfileAction? action) => action switch
    {
        null => "Sin acción",
        AudioMuteAction { Microphone: true } => "Silencio del micrófono",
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
