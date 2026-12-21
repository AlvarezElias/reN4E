using System.Collections.Concurrent;
using ReN4.Engine.Watching;
using ReN4.Platform.MacOS;

namespace ReN4.Engine.Tests;

/// <summary>Everything the engine asks the system to do ends up here as a line of text. Nothing is ever started.</summary>
internal sealed class CallLog
{
    private readonly ConcurrentQueue<string> _lines = new();

    public IReadOnlyList<string> Lines => [.. _lines];

    public void Add(string line) => _lines.Enqueue(line);

    public int Count => _lines.Count;
}

internal sealed class FakeAppLauncher(CallLog log) : IAppLauncher
{
    public PlatformResult Result { get; set; } = PlatformResult.Ok();

    public Task<PlatformResult> OpenAppAsync(string bundleIdOrPath, CancellationToken cancellationToken = default, bool toggle = false, bool cycleWindows = false)
    {
        log.Add(cycleWindows ? $"cycle:{bundleIdOrPath}" : toggle ? $"toggle:{bundleIdOrPath}" : $"app:{bundleIdOrPath}");
        return Task.FromResult(Result);
    }

    public Task<PlatformResult> OpenUrlAsync(string url, IReadOnlyCollection<string> allowedSchemes, CancellationToken cancellationToken = default)
    {
        log.Add($"url:{url} [{string.Join(",", allowedSchemes.Order())}]");
        return Task.FromResult(Result);
    }

    public Task<PlatformResult> OpenFileAsync(string path, CancellationToken cancellationToken = default)
    {
        log.Add($"file:{path}");
        return Task.FromResult(Result);
    }
}

internal sealed class FakeProcessRunner(CallLog log) : IProcessRunner
{
    public ConcurrentQueue<ProcessSpec> Specs { get; } = new();

    /// <summary>Decides what a process does. The default exits at once with code 0.</summary>
    public Func<ProcessSpec, CancellationToken, Task<ProcessResult>> Handler { get; set; } =
        (_, _) => Task.FromResult(Exit(0));

    public async Task<ProcessResult> RunAsync(ProcessSpec spec, CancellationToken cancellationToken = default)
    {
        Specs.Enqueue(spec);
        log.Add($"process:{spec.FileName} {string.Join(" ", spec.Arguments)}".TrimEnd());
        return await Handler(spec, cancellationToken).ConfigureAwait(false);
    }

    public static ProcessResult Exit(int code) => new(code, false, false, "", "", false, null, TimeSpan.Zero);

    /// <summary>A process that never ends on its own, like a hung command: it stops when cancelled.</summary>
    public static async Task<ProcessResult> Hang(CancellationToken cancellationToken)
    {
        try
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return new ProcessResult(null, false, true, "", "", false, null, TimeSpan.Zero);
        }

        return Exit(0);
    }
}

internal sealed class FakeTerminal(CallLog log) : ITerminalLauncher
{
    public ConcurrentQueue<TerminalCommand> Commands { get; } = new();

    public Task<PlatformResult> RunAsync(TerminalCommand command, CancellationToken cancellationToken = default)
    {
        Commands.Enqueue(command);
        log.Add($"terminal:{command.Command}");
        return Task.FromResult(PlatformResult.Ok());
    }
}

internal sealed class FakeKeyboard(CallLog log) : IKeyboard
{
    public PlatformResult Result { get; set; } = PlatformResult.Ok();

    public PlatformResult SendShortcut(string shortcut)
    {
        log.Add($"hotkey:{shortcut}");
        return Result;
    }

    public PlatformResult SendShortcut(KeyShortcut shortcut)
    {
        log.Add($"hotkey-parsed:{shortcut.KeyCode}");
        return Result;
    }

    public PlatformResult TypeText(string text)
    {
        log.Add($"type:{text}");
        return Result;
    }
}

internal sealed class FakeMediaKeys(CallLog log) : IMediaKeys
{
    public PlatformResult Send(MediaKey key)
    {
        log.Add($"media:{key}");
        return PlatformResult.Ok();
    }
}

internal sealed class FakeScreenBrightness(CallLog log) : IScreenBrightness
{
    /// <summary>What the "screen" reports; null means this Mac does not answer.</summary>
    public int? Level { get; set; } = 40;

    public int? Get() => Level;

    public PlatformResult Set(int percent)
    {
        if (Level is null)
        {
            return PlatformResult.Fail(ScreenBrightness.UnavailableMessage);
        }

        log.Add($"screen-set:{percent}");
        Level = percent;
        return PlatformResult.Ok();
    }
}

internal sealed class FakeAudio(CallLog log) : IAudioControl
{
    private static AudioResult Done => new(true, "ok", new VolumeState(50, false));

    public bool? InputMuted { get; set; } = false;
    public bool? MicrophoneMuted() => InputMuted;
    public PlatformResult SetMicrophoneMuted(bool? muted)
    {
        InputMuted = muted ?? !InputMuted;
        log.Add("mic:" + InputMuted);
        return PlatformResult.Ok();
    }

    public AudioResult Reading { get; set; } = Done;
    public int Reads { get; private set; }
    public Task<AudioResult> GetAsync(CancellationToken cancellationToken = default)
    {
        Reads++;
        return Task.FromResult(Reading);
    }

    public Task<AudioResult> SetVolumeAsync(int percent, CancellationToken cancellationToken = default)
    {
        log.Add($"volume-set:{percent}");
        return Task.FromResult(Done);
    }

    public Task<AudioResult> ChangeVolumeAsync(int delta, CancellationToken cancellationToken = default)
    {
        log.Add($"volume:{delta}");
        return Task.FromResult(Done);
    }

    public Task<AudioResult> SetMutedAsync(bool muted, CancellationToken cancellationToken = default)
    {
        log.Add($"mute:{(muted ? "on" : "off")}");
        return Task.FromResult(Done);
    }

    public Task<AudioResult> ToggleMuteAsync(CancellationToken cancellationToken = default)
    {
        log.Add("mute:toggle");
        return Task.FromResult(Done);
    }
}

internal sealed class FakeShortcuts(CallLog log) : IShortcutsRunner
{
    /// <summary>Never finishes on its own: it only stops when cancelled.</summary>
    public bool Hang { get; set; }

    public async Task<PlatformResult> RunAsync(string name, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
    {
        log.Add($"shortcut:{name}");
        if (Hang)
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken).ConfigureAwait(false);
        }

        return PlatformResult.Ok();
    }
}

internal sealed class FakeFrontmost : IFrontmostApp
{
    public string? Current { get; private set; }

    public event EventHandler<FrontmostAppChange>? Changed;

    public void Switch(string bundleId)
    {
        var previous = Current;
        Current = bundleId;
        Changed?.Invoke(this, new FrontmostAppChange(previous, bundleId));
    }

    public void Set(string? bundleId) => Current = bundleId;
}

/// <summary>Stands in for the file watcher: the test says when a profile "changed".</summary>
internal sealed class ManualChangeSource : IProfileChangeSource
{
    public event Action<string>? Changed;

    public bool IsDisposed { get; private set; }

    public void Raise(string profileId) => Changed?.Invoke(profileId);

    public void Dispose() => IsDisposed = true;
}
