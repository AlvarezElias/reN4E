using ReN4.Core.Json;
using ReN4.Core.Runtime;
using ReN4.Engine.Actions;
using ReN4.Engine.Simulation;
using ReN4.Engine.Watching;
using ReN4.Storage;

namespace ReN4.Engine.Tests;

/// <summary>
/// A whole engine on a throwaway data folder, with a simulated deck, a fake clock and fake system services.
/// Nothing here touches the real machine, the real N4E or the real reN4 folders.
/// </summary>
internal sealed class EngineHarness : IAsyncDisposable
{
    public const string HomeDirectory = "/home/tester";

    private readonly List<RuntimeEvent> _events = [];
    private readonly List<string> _logs = [];
    private readonly Lock _lock = new();

    public EngineHarness(bool deckAvailable = true, bool realWatcher = false, DeckEngineOptions? options = null, bool withFrontmost = false,
        Func<bool?>? readDisplayAwake = null, Func<string, bool?>? isAppRunning = null)
    {
        Root = Path.Combine(Path.GetTempPath(), "ren4-engine-tests-" + Guid.NewGuid().ToString("N"));
        Db = Ren4Database.Open(DataPaths.FromRoot(Root), Time).Value!;
        Db.Users.EnsureOwner("Tester");
        Db.Paths.EnsureUserDirectories(UserId.Owner);

        Connector = new SimulatedDeckConnector(deckAvailable);
        Processes = new FakeProcessRunner(Calls);
        Frontmost = withFrontmost ? new FakeFrontmost() : null;

        var dependencies = new DeckEngineDependencies
        {
            Database = Db,
            Connector = Connector,
            AppLauncher = Apps = new FakeAppLauncher(Calls),
            ProcessRunner = Processes,
            Terminal = Terminal = new FakeTerminal(Calls),
            Keyboard = Keyboard = new FakeKeyboard(Calls),
            MediaKeys = new FakeMediaKeys(Calls),
            Audio = Audio = new FakeAudio(Calls),
            ScreenBrightness = Screen = new FakeScreenBrightness(Calls),
            Shortcuts = Shortcuts = new FakeShortcuts(Calls),
            Frontmost = Frontmost,
            TimeProvider = Time,
            ReadDisplayAwake = readDisplayAwake,
            IsAppRunning = isAppRunning,
            WatcherFactory = realWatcher ? null : (_ => Changes = new ManualChangeSource()),
        };
        Engine = new DeckEngine(dependencies, (options ?? new DeckEngineOptions()) with
        {
            OwnerDisplayName = "Tester",
            HomeDirectory = HomeDirectory,
            Log = line =>
            {
                lock (_lock)
                {
                    _logs.Add(line);
                }
            },
        });
        Engine.EventRaised += e =>
        {
            lock (_lock)
            {
                _events.Add(e);
            }
        };
    }

    public string Root { get; }

    public FakeTimeProvider Time { get; } = new();

    public Ren4Database Db { get; }

    public CallLog Calls { get; } = new();

    public SimulatedDeckConnector Connector { get; }

    public FakeProcessRunner Processes { get; }

    public FakeAppLauncher Apps { get; }

    public FakeTerminal Terminal { get; }

    public FakeKeyboard Keyboard { get; }

    public FakeShortcuts Shortcuts { get; }

    public FakeAudio Audio { get; }
    public FakeScreenBrightness Screen { get; }

    public FakeFrontmost? Frontmost { get; }

    public ManualChangeSource? Changes { get; private set; }

    public DeckEngine Engine { get; }

    public SimulatedDeck Deck => Connector.Current ?? throw new InvalidOperationException("El equipo simulado no está conectado.");

    public string ProfilesDirectory => Db.Paths.ProfilesDirectory(UserId.Owner);

    public IReadOnlyList<RuntimeEvent> Events
    {
        get
        {
            lock (_lock)
            {
                return [.. _events];
            }
        }
    }

    public IReadOnlyList<string> Logs
    {
        get
        {
            lock (_lock)
            {
                return [.. _logs];
            }
        }
    }

    public IEnumerable<ActionRunEvent> Runs => Events.OfType<ActionRunEvent>();

    public string ProfileFolder(string id, string user = UserId.Owner) => Path.Combine(Db.Paths.ProfilesDirectory(user), id);

    public void WriteProfile(string id, string json, string user = UserId.Owner)
    {
        Db.Paths.EnsureUserDirectories(user);
        var folder = ProfileFolder(id, user);
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "profile.json"), json);
    }

    public void WriteAsset(string profileId, string relativePath, byte[] bytes)
    {
        var path = Path.Combine(ProfileFolder(profileId), relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, bytes);
    }

    public async Task StartAsync()
    {
        var result = await Engine.StartAsync();
        Assert.True(result.Ok, result.Message);
        await IdleAsync();
    }

    /// <summary>Waits until the engine, its tasks and its event queue have nothing left to do.</summary>
    public async Task IdleAsync() => await Engine.WaitIdleAsync().WaitAsync(TimeSpan.FromSeconds(10));

    /// <summary>Moves the fake clock and lets everything that woke up finish.</summary>
    public async Task AdvanceAsync(TimeSpan delta)
    {
        Time.Advance(delta);
        await IdleAsync();
    }

    /// <summary>
    /// Moves the clock and gives woken tasks a moment, without waiting for idleness. For actions that are still
    /// running on purpose (a delay or a hung process), where "idle" would never come.
    /// The moment is real time, so on a busy machine it does not prove that an action got anywhere: before moving the
    /// clock past an action's delay or time limit, use <see cref="TimerArmedAsync"/>.
    /// </summary>
    public async Task StepAsync(int milliseconds)
    {
        Time.Advance(TimeSpan.FromMilliseconds(milliseconds));
        await Task.Delay(50);
    }

    /// <summary>
    /// Waits until actions started in the background have armed <paramref name="count"/> timers that elapse
    /// <paramref name="milliseconds"/> from now. A timer armed after the clock moved would count from the new time and
    /// never fire, so the action would never end.
    /// </summary>
    public Task TimerArmedAsync(int milliseconds, int count = 1) => EventuallyAsync(
        () => Time.TimersDueIn(TimeSpan.FromMilliseconds(milliseconds)) == count,
        $"debía haber {count} temporizador(es) a {milliseconds} ms");

    public Task AdvanceAsync(int milliseconds) => AdvanceAsync(TimeSpan.FromMilliseconds(milliseconds));

    /// <summary>Approves the action at a pointer exactly as the host does: with <see cref="ApprovalKey"/>.</summary>
    public void Approve(string profileId, string pointer, string user = UserId.Owner)
    {
        var profile = ProfileJson.Deserialize(File.ReadAllText(Path.Combine(ProfileFolder(profileId, user), "profile.json")))!;
        Assert.True(ActionPointer.TryResolve(profile, pointer, out var action, out var error), error);
        Db.Approvals.Approve(user, ApprovalKey.Compute(action!, profile.Variables), "prueba");
    }

    public async ValueTask DisposeAsync()
    {
        await Engine.DisposeAsync();
        Ren4Database.ReleaseConnections();
        if (Directory.Exists(Root))
        {
            Directory.Delete(Root, recursive: true);
        }
    }

    /// <summary>Polls until a condition holds. For work that finishes on its own thread without a clock to advance.</summary>
    public static async Task EventuallyAsync(Func<bool> condition, string? because = null, int timeoutMs = 10_000)
    {
        var deadline = Environment.TickCount64 + timeoutMs;
        while (!condition())
        {
            if (Environment.TickCount64 > deadline)
            {
                Assert.Fail("No se cumplió a tiempo: " + (because ?? "condición"));
            }

            await Task.Delay(10);
        }
    }
}
