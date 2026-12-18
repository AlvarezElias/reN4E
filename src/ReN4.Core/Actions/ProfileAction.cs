using System.Text.Json;
using System.Text.Json.Serialization;

namespace ReN4.Core.Actions;

/// <summary>Action type names (the JSON discriminator).</summary>
public static class ActionTypes
{
    public const string AppOpen = "app.open";
    public const string UrlOpen = "url.open";
    public const string FileOpen = "file.open";
    public const string ProcessRun = "process.run";
    public const string TerminalRun = "terminal.run";
    public const string Hotkey = "hotkey";
    public const string TextType = "text.type";
    public const string Media = "media";
    public const string AudioVolume = "audio.volume";
    public const string AudioMute = "audio.mute";
    public const string DeviceBrightness = "device.brightness";
    public const string ScreenBrightness = "screen.brightness";
    public const string PageGoto = "page.goto";
    public const string PageNext = "page.next";
    public const string PagePrevious = "page.previous";
    public const string ProfileSwitch = "profile.switch";
    public const string ProfileNext = "profile.next";
    public const string ProfilePrevious = "profile.previous";
    public const string Sequence = "sequence";
    public const string Delay = "delay";
    public const string ShortcutRun = "shortcut.run";
    public const string AppleScript = "applescript";

    /// <summary>Known type name to its CLR type. No reflection involved.</summary>
    public static IReadOnlyDictionary<string, Type> Known { get; } = new Dictionary<string, Type>
    {
        [AppOpen] = typeof(AppOpenAction),
        [UrlOpen] = typeof(UrlOpenAction),
        [FileOpen] = typeof(FileOpenAction),
        [ProcessRun] = typeof(ProcessRunAction),
        [TerminalRun] = typeof(TerminalRunAction),
        [Hotkey] = typeof(HotkeyAction),
        [TextType] = typeof(TextTypeAction),
        [Media] = typeof(MediaAction),
        [AudioVolume] = typeof(AudioVolumeAction),
        [AudioMute] = typeof(AudioMuteAction),
        [DeviceBrightness] = typeof(DeviceBrightnessAction),
        [ScreenBrightness] = typeof(ScreenBrightnessAction),
        [PageGoto] = typeof(PageGotoAction),
        [PageNext] = typeof(PageNextAction),
        [PagePrevious] = typeof(PagePreviousAction),
        [ProfileSwitch] = typeof(ProfileSwitchAction),
        [ProfileNext] = typeof(ProfileNextAction),
        [ProfilePrevious] = typeof(ProfilePreviousAction),
        [Sequence] = typeof(SequenceAction),
        [Delay] = typeof(DelayAction),
        [ShortcutRun] = typeof(ShortcutRunAction),
        [AppleScript] = typeof(AppleScriptAction),
    };
}

public abstract record ProfileAction
{
    [JsonPropertyOrder(-1)]
    public abstract string Type { get; }

    /// <summary>True when the action runs code, controls apps or sends keys; imported ones start disabled.</summary>
    [JsonIgnore]
    public bool IsSensitive => Sensitive;

    protected virtual bool Sensitive => false;
}

/// <summary>An action whose <c>type</c> this version does not know. The original JSON is kept untouched.</summary>
public sealed record UnknownAction : ProfileAction
{
    public UnknownAction(JsonElement raw) => Raw = raw;

    [JsonIgnore]
    public JsonElement Raw { get; }

    public override string Type =>
        Raw.ValueKind == JsonValueKind.Object
        && Raw.TryGetProperty("type", out var t)
        && t.ValueKind == JsonValueKind.String
            ? t.GetString() ?? ""
            : "";

    // Unknown means unreviewed: treat as sensitive so it never runs unnoticed.
    protected override bool Sensitive => true;
}

public sealed record AppOpenAction : ProfileAction
{
    public override string Type => ActionTypes.AppOpen;
    public string? BundleId { get; init; }
    public bool? Toggle { get; init; }
    public bool? CycleWindows { get; init; }
    public string? Path { get; init; }
}

public sealed record UrlOpenAction : ProfileAction
{
    public override string Type => ActionTypes.UrlOpen;
    public string? Url { get; init; }

    protected override bool Sensitive =>
        Url is not { } u
        || !(u.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
             || u.StartsWith("https://", StringComparison.OrdinalIgnoreCase));
}

public sealed record FileOpenAction : ProfileAction
{
    public override string Type => ActionTypes.FileOpen;
    public string? Path { get; init; }
}

public sealed record ProcessRunAction : ProfileAction
{
    public override string Type => ActionTypes.ProcessRun;
    public string? Executable { get; init; }
    public IReadOnlyList<string>? Args { get; init; }
    public string? WorkingDirectory { get; init; }
    public IReadOnlyDictionary<string, string>? Env { get; init; }
    public int? TimeoutSeconds { get; init; }
    public bool? ShowResult { get; init; }
    protected override bool Sensitive => true;
}

public sealed record TerminalRunAction : ProfileAction
{
    public override string Type => ActionTypes.TerminalRun;
    public string? Command { get; init; }
    public string? WorkingDirectory { get; init; }
    public bool? KeepOpen { get; init; }
    protected override bool Sensitive => true;
}

public sealed record HotkeyAction : ProfileAction
{
    public override string Type => ActionTypes.Hotkey;
    /// <summary>For example "cmd+shift+4".</summary>
    public string? Keys { get; init; }
    protected override bool Sensitive => true;
}

public sealed record TextTypeAction : ProfileAction
{
    public override string Type => ActionTypes.TextType;
    public string? Text { get; init; }
    protected override bool Sensitive => true;
}

public sealed record MediaAction : ProfileAction
{
    public override string Type => ActionTypes.Media;
    /// <summary>"playpause", "next" or "previous".</summary>
    public string? Command { get; init; }
}

public sealed record AudioVolumeAction : ProfileAction
{
    public override string Type => ActionTypes.AudioVolume;
    public int? Step { get; init; }
    /// <summary>"silent" (default) or "system": the system keys, so macOS shows its own indicator and sound.</summary>
    public string? Feedback { get; init; }
}

public sealed record AudioMuteAction : ProfileAction
{
    public override string Type => ActionTypes.AudioMute;
    public bool? Microphone { get; init; }
    protected override bool Sensitive => Microphone == true;
    /// <summary>"toggle", "on" or "off".</summary>
    public string? Mode { get; init; }
    /// <summary>"silent" (default) or "system".</summary>
    public string? Feedback { get; init; }
}

public sealed record DeviceBrightnessAction : ProfileAction
{
    public override string Type => ActionTypes.DeviceBrightness;
    public int? Step { get; init; }
    public int? Value { get; init; }
}

public sealed record ScreenBrightnessAction : ProfileAction
{
    public override string Type => ActionTypes.ScreenBrightness;
    public int? Step { get; init; }
    public int? Value { get; init; }
}

public sealed record PageGotoAction : ProfileAction
{
    public override string Type => ActionTypes.PageGoto;
    public string? Page { get; init; }
}

public sealed record PageNextAction : ProfileAction
{
    public override string Type => ActionTypes.PageNext;
    /// <summary>After the last page, go back to the first. Defaults to true; with false it stays on the last page.</summary>
    public bool? Wrap { get; init; }
}

public sealed record PagePreviousAction : ProfileAction
{
    public override string Type => ActionTypes.PagePrevious;
    /// <summary>Before the first page, go to the last. Defaults to true; with false it stays on the first page.</summary>
    public bool? Wrap { get; init; }
}

public sealed record ProfileSwitchAction : ProfileAction
{
    public override string Type => ActionTypes.ProfileSwitch;
    public string? Profile { get; init; }
}

/// <summary>Activates the next profile, in the order of their ids, wrapping around after the last.</summary>
public sealed record ProfileNextAction : ProfileAction
{
    public override string Type => ActionTypes.ProfileNext;
}

public sealed record ProfilePreviousAction : ProfileAction
{
    public override string Type => ActionTypes.ProfilePrevious;
}

public sealed record SequenceAction : ProfileAction
{
    public override string Type => ActionTypes.Sequence;
    public IReadOnlyList<ProfileAction>? Steps { get; init; }
    /// <summary>"stop" (default) or "continue".</summary>
    public string? OnError { get; init; }
    protected override bool Sensitive => Steps?.Any(s => s.IsSensitive) == true;
}

public sealed record DelayAction : ProfileAction
{
    public override string Type => ActionTypes.Delay;
    public int? Milliseconds { get; init; }
}

public sealed record ShortcutRunAction : ProfileAction
{
    public override string Type => ActionTypes.ShortcutRun;
    /// <summary>Name of the Apple Shortcut.</summary>
    public string? Name { get; init; }
    protected override bool Sensitive => true;
}

public sealed record AppleScriptAction : ProfileAction
{
    public override string Type => ActionTypes.AppleScript;
    public string? Script { get; init; }
    protected override bool Sensitive => true;
}
