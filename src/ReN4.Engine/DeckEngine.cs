using ReN4.Core.Model;
using ReN4.Core.Runtime;
using ReN4.Core.Storage;
using ReN4.Device.Models;
using ReN4.Engine.Actions;
using ReN4.Engine.Device;
using ReN4.Engine.Infrastructure;
using ReN4.Engine.Input;
using ReN4.Engine.Painting;
using ReN4.Engine.Watching;
using ReN4.Platform.MacOS;
using ReN4.Storage;

namespace ReN4.Engine;

/// <summary>
/// The only owner of the deck. It connects to the device, keeps the active profile and page on screen, turns inputs
/// into actions and reports everything through <see cref="IDeckRuntime"/>.
/// </summary>
/// <remarks>
/// Threading: the HID callback only reads immutable snapshots and hands work over, so it never blocks. Everything that
/// changes engine state (commands, reloads, connection, painting, animation ticks) takes <c>_gate</c>, one at a time.
/// Actions run on their own tasks and never hold the gate while they work.
/// </remarks>
public sealed partial class DeckEngine : IDeckRuntime, IEngineOps, IAsyncDisposable
{
    private const string BrightnessPreference = "brightness";
    private const string LastSerialKey = "last_device_serial";

    private readonly DeckEngineDependencies _deps;
    private readonly DeckEngineOptions _options;
    private readonly Ren4Database _db;
    private readonly TimeProvider _time;
    private readonly Action<string> _log;
    private readonly CancellationTokenSource _shutdown = new();
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly TaskTracker _tracker = new();
    private readonly EventPump _events;
    private readonly ActionRunner _runner;
    private readonly GifScheduler _gifs;
    private readonly Lock _dirtyLock = new();
    private readonly HashSet<string> _dirty = [];

    // Read from the HID thread without the gate: always replaced as a whole.
    private ActiveView? _view;
    private IDeckDevice? _device;
    private InputRouter? _router;
    private DeckGeometry? _geometry;
    private RuntimeStatus _status;

    // Guarded by _gate.
    private UserContext? _user;
    private IProfileFileStore? _files;
    private ProfileStore? _store;
    private IProfileChangeSource? _changes;
    private DeckPainter? _painter;
    private Action<ControlEvent>? _inputHandler;
    private Action<Exception>? _lostHandler;
    private readonly Dictionary<string, ProfileLoadResult> _loaded = [];
    private readonly Dictionary<string, int> _pending = [];
    private Selection? _manual;
    private string? _autoProfileId;
    private int _pageIndex;
    private string? _frontmost;
    private string? _lastSerial;
    private int _brightness;
    private bool _displayAwake = true;
    private DeviceConnection _connection = DeviceConnection.Disconnected;
    private int _attempt;
    private int _lastFinishedAttempt;

    private ITimer? _scanTimer;
    private ITimer? _reloadTimer;
    private int _scanning;
    private int _gifTickQueued;
    private int _started;
    private int _disposed;

    private sealed record Selection(string ProfileId, string? PageId);

    public DeckEngine(DeckEngineDependencies dependencies, DeckEngineOptions? options = null)
    {
        _deps = dependencies;
        _options = options ?? new DeckEngineOptions();
        _db = dependencies.Database;
        _time = dependencies.TimeProvider;
        var userLog = _options.Log;
        _log = message => userLog?.Invoke(message);
        _brightness = _options.DefaultBrightness;

        _events = new EventPump(_tracker, _log);
        var limits = new EngineLimits(
            _options.DefaultActionTimeout, _options.MaxParallelActions, _options.MaxKnobRepeat, _options.HomeDirectory);
        var services = new ExecutorServices(
            dependencies.AppLauncher, dependencies.ProcessRunner, dependencies.Terminal, dependencies.Keyboard,
            dependencies.MediaKeys, dependencies.Audio, dependencies.Shortcuts, dependencies.ScreenBrightness);
        _runner = new ActionRunner(
            new ActionExecutor(services, this, _time, limits), _db, this, _time, _tracker, limits, _log, _shutdown.Token);
        _gifs = new GifScheduler(_time, _options.MaxGifUpdatesPerSecond, OnGifDue);

        _status = new RuntimeStatus
        {
            UserId = _options.UserId ?? ReN4.Storage.UserId.Owner,
            Device = new DeviceStatus { Connection = DeviceConnection.Disconnected, Brightness = _brightness },
        };
    }

    public event Action<RuntimeEvent>? EventRaised
    {
        add => _events.Raised += value;
        remove => _events.Raised -= value;
    }

    public RuntimeStatus GetStatus() => Volatile.Read(ref _status);

    /// <summary>
    /// Loads the user's profiles, starts watching them and looks for the deck (a first attempt happens before this
    /// returns, so a deck that is plugged in is already connected). Call once.
    /// </summary>
    public async Task<RuntimeCommandResult> StartAsync(CancellationToken cancellationToken = default)
    {
        if (Interlocked.Exchange(ref _started, 1) != 0)
        {
            return RuntimeCommandResult.Fail("El motor ya está en marcha.");
        }

        var result = await WithGateAsync(async () =>
        {
            _db.Users.EnsureOwner(_options.OwnerDisplayName);
            var resolved = UserContext.Resolve(_db, _options.UserId);
            if (!resolved.IsSuccess)
            {
                return RuntimeCommandResult.Fail(resolved.Error!);
            }

            _lastSerial = _db.AppState.Get(LastSerialKey);
            TryStorage(() => _db.ActionRuns.Purge());
            await LoadUserAsync(resolved.Value!, cancellationToken).ConfigureAwait(false);

            if (_deps.Frontmost is { } frontmost)
            {
                _frontmost = frontmost.Current;
                frontmost.Changed += OnFrontmostChanged;
                await EvaluateAppRuleAsync().ConfigureAwait(false);
            }

            RefreshView();
            PublishStatus();
            return RuntimeCommandResult.Success;
        }, cancellationToken).ConfigureAwait(false);

        if (!result.Ok)
        {
            return result;
        }

        _reloadTimer = _time.CreateTimer(_ => OnReloadDue(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        await ConnectOnceAsync().ConfigureAwait(false);
        _scanTimer = _time.CreateTimer(_ => OnScanDue(), null, _options.ScanInterval, _options.ScanInterval);
        return RuntimeCommandResult.Success;
    }

    /// <summary>Stops everything and hands the deck back to its firmware.</summary>
    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        await _shutdown.CancelAsync().ConfigureAwait(false);
        _scanTimer?.Dispose();
        _reloadTimer?.Dispose();
        _gifs.Dispose();
        if (_deps.Frontmost is { } frontmost)
        {
            frontmost.Changed -= OnFrontmostChanged;
        }

        _changes?.Dispose();
        Volatile.Read(ref _router)?.Dispose();

        try
        {
            await _tracker.WaitIdleAsync().WaitAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            _log("El motor se cerró con trabajo pendiente.");
        }

        var device = Interlocked.Exchange(ref _device, null);
        if (device is not null)
        {
            try
            {
                device.Close(handBack: true);
            }
            catch (Exception e) when (e is IOException or InvalidOperationException or ObjectDisposedException)
            {
                _log("No se pudo devolver el equipo.");
            }
        }

        await _events.CompleteAsync(TimeSpan.FromSeconds(1)).ConfigureAwait(false);
    }

    /// <summary>Tells the engine whether the display is on. Animations pause while it is off.</summary>
    public void SetDisplayAwake(bool awake) =>
        SpawnState(() => ApplyDisplayAwakeAsync(awake));

    private async Task ApplyDisplayAwakeAsync(bool awake)
    {
        if (_displayAwake == awake)
        {
            return;
        }

        _displayAwake = awake;
        _gifs.SetPaused(!awake || _device is null);
        if (awake)
        {
            await RepaintAsync(force: true).ConfigureAwait(false);
        }
        else
        {
            StopWatchingControls();
        }
    }

    /// <summary>Waits until the engine has no work in flight. For tests and for tools that need a quiet moment.</summary>
    internal Task WaitIdleAsync(CancellationToken cancellationToken = default) => _tracker.WaitIdleAsync(cancellationToken);

    // ---- Plumbing ----

    private void Emit(RuntimeEvent runtimeEvent) => _events.Enqueue(runtimeEvent);

    void IEngineOps.Emit(RuntimeEvent runtimeEvent)
    {
        Emit(runtimeEvent);
        if (runtimeEvent is ActionRunEvent { Outcome: ActionOutcome.Succeeded })
        {
            SpawnState(() =>
            {
                RequestRead();
                return Task.CompletedTask;
            });
        }
    }

    /// <summary>Runs <paramref name="work"/> in the background, if the engine is still alive.</summary>
    private void Spawn(Func<Task> work)
    {
        if (_shutdown.IsCancellationRequested)
        {
            return;
        }

        _tracker.Run(work, e => _log($"Falló una tarea del motor: {e.GetType().Name}."));
    }

    /// <summary>Runs <paramref name="work"/> in the background while holding the state gate.</summary>
    private void SpawnState(Func<Task> work) =>
        Spawn(async () =>
        {
            await WithGateAsync(async () =>
            {
                await work().ConfigureAwait(false);
                return true;
            }, CancellationToken.None).ConfigureAwait(false);
        });

    private async Task<T> WithGateAsync<T>(Func<Task<T>> work, CancellationToken cancellationToken)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(_shutdown.Token, cancellationToken);
        await _gate.WaitAsync(linked.Token).ConfigureAwait(false);
        try
        {
            return await work().ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Gate plus the translation of a shutdown into a normal "failed" answer for command callers.</summary>
    private async Task<RuntimeCommandResult> CommandAsync(Func<Task<RuntimeCommandResult>> work, CancellationToken cancellationToken)
    {
        try
        {
            return await WithGateAsync(work, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return RuntimeCommandResult.Fail(_shutdown.IsCancellationRequested ? "El motor se está cerrando." : "La operación se canceló.");
        }
    }

    private void TryStorage(Action work)
    {
        try
        {
            work();
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            _log($"No se pudo usar la base de datos: {e.GetType().Name}.");
        }
    }
}
