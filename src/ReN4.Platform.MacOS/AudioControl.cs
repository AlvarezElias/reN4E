using System.Globalization;

namespace ReN4.Platform.MacOS;

/// <summary>Output volume 0-100 (null when the device has no software volume, as some HDMI outputs) and mute state.</summary>
public sealed record VolumeState(int? Percent, bool? Muted);

public sealed record AudioResult(bool Success, string Message, VolumeState? State)
{
    internal static AudioResult Failure(string message) => new(false, message, null);
}

public interface IAudioControl
{
    bool? MicrophoneMuted();
    PlatformResult SetMicrophoneMuted(bool? muted);

    Task<AudioResult> GetAsync(CancellationToken cancellationToken = default);

    /// <summary>Sets the volume to <paramref name="percent"/> (0-100).</summary>
    Task<AudioResult> SetVolumeAsync(int percent, CancellationToken cancellationToken = default);

    /// <summary>Raises or lowers the volume by <paramref name="delta"/> points, clamped to 0-100. Raising unmutes, like the keyboard.</summary>
    Task<AudioResult> ChangeVolumeAsync(int delta, CancellationToken cancellationToken = default);

    Task<AudioResult> SetMutedAsync(bool muted, CancellationToken cancellationToken = default);

    Task<AudioResult> ToggleMuteAsync(CancellationToken cancellationToken = default);
}

/// <summary>
/// Volume through <c>osascript</c> and the Standard Additions (<c>get/set volume</c>). They need no permission and
/// answer for the default output device. Values reach the script as <c>argv</c>, never inside its text.
/// A device without software volume (some HDMI and USB outputs) answers <c>missing value</c>; that is reported, not
/// worked around.
/// </summary>
public sealed class AudioControl : IAudioControl
{
    internal static readonly IReadOnlyList<string> ScriptLines =
    [
        "on run argv",
        "set op to item 1 of argv",
        "if op is \"set\" then",
        "set volume output volume ((item 2 of argv) as integer)",
        "else if op is \"change\" then",
        "set s to get volume settings",
        "if (output volume of s) is missing value then error \"El dispositivo de salida no tiene volumen ajustable.\"",
        "set delta to ((item 2 of argv) as integer)",
        "set target to (output volume of s) + delta",
        "if target < 0 then set target to 0",
        "if target > 100 then set target to 100",
        "if delta > 0 then set volume output muted false",
        "set volume output volume target",
        "else if op is \"mute\" then",
        "set volume output muted true",
        "else if op is \"unmute\" then",
        "set volume output muted false",
        "else if op is \"toggle\" then",
        "set volume output muted (not (output muted of (get volume settings)))",
        "end if",
        "set s to get volume settings",
        "return ((output volume of s) as text) & \" \" & ((output muted of s) as text)",
        "end run",
    ];

    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    private readonly Microphone _microphone = new();
    public bool? MicrophoneMuted() => _microphone.Muted();
    public PlatformResult SetMicrophoneMuted(bool? muted) => _microphone.Set(muted);

    private readonly IProcessRunner _runner;

    public AudioControl(IProcessRunner? runner = null) => _runner = runner ?? new ProcessRunner();

    public Task<AudioResult> GetAsync(CancellationToken cancellationToken = default) =>
        RunAsync(BuildArguments("get"), cancellationToken);

    public Task<AudioResult> SetVolumeAsync(int percent, CancellationToken cancellationToken = default) =>
        RunAsync(BuildArguments("set", Math.Clamp(percent, 0, 100)), cancellationToken);

    public Task<AudioResult> ChangeVolumeAsync(int delta, CancellationToken cancellationToken = default) =>
        RunAsync(BuildArguments("change", Math.Clamp(delta, -100, 100)), cancellationToken);

    public Task<AudioResult> SetMutedAsync(bool muted, CancellationToken cancellationToken = default) =>
        RunAsync(BuildArguments(muted ? "mute" : "unmute"), cancellationToken);

    public Task<AudioResult> ToggleMuteAsync(CancellationToken cancellationToken = default) =>
        RunAsync(BuildArguments("toggle"), cancellationToken);

    /// <summary>The <c>osascript</c> arguments: the fixed script, <c>--</c>, then the operation and its number as <c>argv</c>.</summary>
    internal static IReadOnlyList<string> BuildArguments(string operation, int? value = null)
    {
        var arguments = new List<string>(ScriptLines.Count * 2 + 3);
        foreach (var line in ScriptLines)
        {
            arguments.Add("-e");
            arguments.Add(line);
        }

        arguments.Add("--");
        arguments.Add(operation);
        if (value is { } number)
            arguments.Add(number.ToString(CultureInfo.InvariantCulture));
        return arguments;
    }

    /// <summary>Reads the script's answer, such as <c>"35 false"</c> or <c>"missing value missing value"</c>.</summary>
    internal static VolumeState? ParseState(string output)
    {
        var parts = output.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        // "missing value" is two words, so the answer has 2 to 4 words.
        var volumeWords = parts.Length > 0 && parts[0] == "missing" ? 2 : 1;
        if (parts.Length <= volumeWords)
            return null;

        int? percent = null;
        if (volumeWords == 1)
        {
            if (!int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var value))
                return null;
            percent = Math.Clamp(value, 0, 100);
        }

        bool? muted = parts[volumeWords] switch
        {
            "true" => true,
            "false" => false,
            _ => null,
        };
        return new VolumeState(percent, muted);
    }

    private async Task<AudioResult> RunAsync(IReadOnlyList<string> arguments, CancellationToken cancellationToken)
    {
        var result = await _runner.RunAsync(new ProcessSpec
        {
            FileName = TerminalLauncher.OsascriptPath,
            Arguments = arguments,
            Timeout = Timeout,
            MaxOutputChars = 1024,
        }, cancellationToken).ConfigureAwait(false);

        if (!result.Success)
        {
            var detail = result.StandardError.Contains("ajustable", StringComparison.Ordinal)
                ? "El dispositivo de salida no tiene volumen ajustable."
                : result.Describe();
            return AudioResult.Failure($"No se pudo leer o cambiar el volumen. {detail}");
        }

        var state = ParseState(result.StandardOutput);
        return state is null
            ? AudioResult.Failure("macOS devolvió una respuesta de volumen que no se entiende.")
            : new AudioResult(true, "", state);
    }
}
