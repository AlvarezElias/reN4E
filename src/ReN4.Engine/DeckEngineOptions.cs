using ReN4.Engine.Device;
using ReN4.Engine.Watching;
using ReN4.Platform.MacOS;
using ReN4.Storage;

namespace ReN4.Engine;

/// <summary>Timings and limits. The defaults are the ones the product is specified with.</summary>
public sealed record DeckEngineOptions
{
    public bool TraceGif { get; init; }
    public Func<string, string, CancellationToken, Task<byte[]?>>? LoadGiphy { get; init; }
    /// <summary>User to start as. Null uses the active user stored in the database.</summary>
    public string? UserId { get; init; }

    /// <summary>Name shown for the <c>owner</c> user when it is created.</summary>
    public string OwnerDisplayName { get; init; } = Environment.UserName;

    public string HomeDirectory { get; init; } = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    /// <summary>How often to look for a deck or check display power while connected.</summary>
    public TimeSpan ScanInterval { get; init; } = TimeSpan.FromSeconds(2);

    public TimeSpan LongPress { get; init; } = TimeSpan.FromMilliseconds(500);

    /// <summary>Knob clicks that arrive within this window of the first one are merged.</summary>
    public TimeSpan KnobWindow { get; init; } = TimeSpan.FromMilliseconds(60);

    public TimeSpan ReloadDebounce { get; init; } = TimeSpan.FromMilliseconds(300);

    public TimeSpan DefaultActionTimeout { get; init; } = TimeSpan.FromSeconds(30);

    public TimeSpan FrameDuration { get; init; } = TimeSpan.FromSeconds(1);

    /// <summary>How long a volume or brightness level stays on screen after the last change.</summary>
    public TimeSpan LevelDuration { get; init; } = TimeSpan.FromSeconds(1.5);

    public int MaxParallelActions { get; init; } = 4;

    /// <summary>Most times an action is repeated for merged knob clicks (volume and brightness scale instead).</summary>
    public int MaxKnobRepeat { get; init; } = 5;

    public int MaxGifUpdatesPerSecond { get; init; } = 60;

    public int DefaultBrightness { get; init; } = 60;

    /// <summary>Diagnostics for the host's log. Never receives command output or typed text.</summary>
    public Action<string>? Log { get; init; }
}

/// <summary>Everything the engine uses from outside. Tests pass doubles; the host passes <see cref="CreateDefault"/>.</summary>
public sealed record DeckEngineDependencies
{
    public required Ren4Database Database { get; init; }
    public required IDeckConnector Connector { get; init; }
    public required IAppLauncher AppLauncher { get; init; }
    public required IProcessRunner ProcessRunner { get; init; }
    public required ITerminalLauncher Terminal { get; init; }
    public required IKeyboard Keyboard { get; init; }
    public required IMediaKeys MediaKeys { get; init; }
    public required IAudioControl Audio { get; init; }
    public required IShortcutsRunner Shortcuts { get; init; }

    /// <summary>Exact brightness of the Mac's screen. Null means this Mac cannot read or set it (steps still work).</summary>
    public IScreenBrightness? ScreenBrightness { get; init; }

    /// <summary>Source of "which app is in front". Null disables switching profiles by app.</summary>
    public IFrontmostApp? Frontmost { get; init; }

    /// <summary>True if any display is awake. An unknown reading preserves the previous state.</summary>
    public Func<bool?>? ReadDisplayAwake { get; init; }

    public Func<string, bool?>? IsAppRunning { get; init; }

    public TimeProvider TimeProvider { get; init; } = TimeProvider.System;

    /// <summary>Creates the watcher for a user's profiles folder. Null uses <see cref="FileSystemProfileWatcher"/>.</summary>
    public Func<string, IProfileChangeSource>? WatcherFactory { get; init; }

    /// <summary>The real macOS services and the N4E connector.</summary>
    public static DeckEngineDependencies CreateDefault(Ren4Database database, IFrontmostApp? frontmost = null)
    {
        var runner = new ProcessRunner(new LoginShellPath());
        return new DeckEngineDependencies
        {
            Database = database,
            Connector = new N4DeckConnector(),
            AppLauncher = new AppLauncher(runner),
            ProcessRunner = runner,
            Terminal = new TerminalLauncher(runner),
            Keyboard = new Keyboard(),
            MediaKeys = new MediaKeys(),
            Audio = new AudioControl(runner),
            Shortcuts = new ShortcutsRunner(runner),
            ScreenBrightness = new ScreenBrightness(),
            Frontmost = frontmost,
            ReadDisplayAwake = DisplayPower.IsAwake,
            IsAppRunning = AppStatus.IsRunning,
        };
    }
}
