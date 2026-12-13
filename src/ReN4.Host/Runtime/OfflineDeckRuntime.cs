using ReN4.Core.Runtime;
using ReN4.Engine.Watching;
using ReN4.Host.Profiles;
using ReN4.Storage;

namespace ReN4.Host.Runtime;

/// <summary>
/// Stand-in for the engine: reports the device as not connected, reads profiles from disk so the editor
/// works, and answers device commands with a clear message. The engine replaces it through
/// <see cref="HostOptions.RuntimeFactory"/>.
/// </summary>
public sealed class OfflineDeckRuntime(
    Ren4Database db, UserWorkspace workspace, ProfileCatalog catalog, TimeProvider clock, TimeSpan? reloadDebounce = null)
    : IDeckRuntime, IDisposable
{
    private const string NotConnected = "El equipo no está conectado: reN4 está funcionando sin el motor del equipo.";
    private readonly Lock _gate = new();
    private readonly HashSet<string> _dirty = [];
    private readonly TimeSpan _debounce = reloadDebounce ?? TimeSpan.FromMilliseconds(300);
    private IReadOnlyList<ProfileSummary> _profiles = [];
    private IProfileChangeSource? _watcher;
    private Timer? _timer;
    private readonly SemaphoreSlim _reloadGate = new(1, 1);
    // Covers a whole pass of ReloadDirtyAsync, which still reads the database after RefreshAsync releases _reloadGate.
    private readonly SemaphoreSlim _passGate = new(1, 1);
    private bool _disposed;

    public event Action<RuntimeEvent>? EventRaised;

    /// <summary>Reads the profiles from disk and starts watching them; call it once before serving.</summary>
    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        await RefreshAsync(cancellationToken).ConfigureAwait(false);
        Watch();
    }

    public void Dispose()
    {
        IProfileChangeSource? watcher;
        Timer? timer;
        lock (_gate)
        {
            _disposed = true;
            watcher = _watcher;
            timer = _timer;
            _watcher = null;
            _timer = null;
        }

        watcher?.Dispose();
        timer?.Dispose();

        // Let a reload in progress finish (it drops its result, as _disposed is set), but never hang on it.
        if (_passGate.Wait(TimeSpan.FromSeconds(2)))
        {
            _passGate.Release();
        }

        if (_reloadGate.Wait(TimeSpan.FromSeconds(2)))
        {
            _reloadGate.Release();
        }
    }

    public RuntimeStatus GetStatus()
    {
        IReadOnlyList<ProfileSummary> profiles;
        lock (_gate)
        {
            profiles = _profiles;
        }

        var userId = workspace.Current.UserId;
        return new RuntimeStatus
        {
            UserId = userId,
            Device = new DeviceStatus
            {
                Connection = DeviceConnection.Disconnected,
                Brightness = db.Preferences.GetInt32(userId, "brightness") ?? 100,
            },
            Profiles = profiles,
        };
    }

    public async Task<RuntimeCommandResult> SwitchUserAsync(string userId, CancellationToken cancellationToken = default)
    {
        var switched = workspace.Switch(userId);
        if (!switched.IsSuccess)
        {
            return RuntimeCommandResult.Fail(switched.Error!);
        }

        await RefreshAsync(cancellationToken).ConfigureAwait(false);
        Watch();
        Raise(new StatusChangedEvent { At = clock.GetUtcNow(), Status = GetStatus() });
        return RuntimeCommandResult.Success;
    }

    public async Task<RuntimeCommandResult> ReloadProfileAsync(string profileId, CancellationToken cancellationToken = default)
    {
        if (!(await RefreshAsync(cancellationToken).ConfigureAwait(false)).Applied)
        {
            return RuntimeCommandResult.Success;
        }

        var summary = GetStatus().Profiles.FirstOrDefault(p => p.Id == profileId);
        Raise(new ProfileReloadedEvent { At = clock.GetUtcNow(), ProfileId = profileId, Revision = summary?.Revision });
        return RuntimeCommandResult.Success;
    }

    public Task<RuntimeCommandResult> ActivateProfileAsync(string profileId, string? pageId = null, CancellationToken cancellationToken = default) =>
        Task.FromResult(RuntimeCommandResult.Fail(NotConnected + " No se activó el perfil."));

    public Task<RuntimeCommandResult> SetBrightnessAsync(int value, CancellationToken cancellationToken = default) =>
        Task.FromResult(RuntimeCommandResult.Fail(NotConnected + " No se cambió el brillo."));

    public Task<RuntimeCommandResult> TestActionAsync(string profileId, string actionPointer, CancellationToken cancellationToken = default) =>
        Task.FromResult(RuntimeCommandResult.Fail(NotConnected + " No se probó la acción."));

    /// <summary>Watches the current user's profiles folder, so edits made outside the editor reach it too.</summary>
    private void Watch()
    {
        IProfileChangeSource? created = null;
        try
        {
            created = new FileSystemProfileWatcher(workspace.Current.User.ProfilesDirectory);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
        {
            // Without a watcher the editor still works; it just does not hear about outside edits.
        }

        IProfileChangeSource? previous;
        lock (_gate)
        {
            if (_disposed)
            {
                created?.Dispose();
                return;
            }

            previous = _watcher;
            _watcher = created;
            _timer ??= new Timer(_ => _ = ReloadDirtyAsync(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
            _dirty.Clear();
            if (created is not null)
            {
                created.Changed += OnChanged;
            }
        }

        previous?.Dispose();
    }

    private void OnChanged(string profileId)
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _dirty.Add(profileId);
            // Each change pushes the reload back, so a burst of writes becomes one.
            _timer?.Change(_debounce, Timeout.InfiniteTimeSpan);
        }
    }

    private async Task ReloadDirtyAsync()
    {
        await _passGate.WaitAsync().ConfigureAwait(false);
        try
        {
            string[] ids;
            lock (_gate)
            {
                ids = [.. _dirty];
                _dirty.Clear();
            }

            if (ids.Length == 0)
            {
                return;
            }

            var (applied, before) = await RefreshAsync(CancellationToken.None).ConfigureAwait(false);
            if (!applied)
            {
                return;
            }

            lock (_gate)
            {
                if (_disposed)
                {
                    return;
                }
            }

            var status = GetStatus();
            var after = status.Profiles;
            // A profile that appeared or vanished changes the list the editor shows, so it gets the new status too.
            var listChanged = !before.Select(p => p.Id).Order(StringComparer.Ordinal).SequenceEqual(after.Select(p => p.Id).Order(StringComparer.Ordinal));
            // An empty id means the watcher lost track: compare everything.
            var targets = ids.Contains("") ? before.Select(p => p.Id).Concat(after.Select(p => p.Id)) : ids;
            foreach (var id in targets.Distinct())
            {
                var previous = before.FirstOrDefault(p => p.Id == id);
                var current = after.FirstOrDefault(p => p.Id == id);
                // The editor's own saves already announced this revision through ReloadProfileAsync.
                if (previous?.Revision != current?.Revision || previous?.Errors != current?.Errors)
                {
                    Raise(new ProfileReloadedEvent { At = clock.GetUtcNow(), ProfileId = id, Revision = current?.Revision });
                }
            }

            if (listChanged)
            {
                Raise(new StatusChangedEvent { At = clock.GetUtcNow(), Status = status });
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ObjectDisposedException)
        {
            // A folder that disappears mid-read is not worth failing for; the next change tries again.
        }
        finally
        {
            _passGate.Release();
        }
    }

    /// <summary>
    /// Reads the profiles, one reload at a time. The result is dropped (Applied false) when the user changed or the
    /// runtime was disposed meanwhile, so a slow read of the old user's folder never overwrites the new user's list.
    /// <c>Before</c> is the list that was current when this reload got its turn.
    /// </summary>
    private async Task<(bool Applied, IReadOnlyList<ProfileSummary> Before)> RefreshAsync(CancellationToken cancellationToken)
    {
        await _reloadGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var userId = workspace.Current.UserId;
            IReadOnlyList<ProfileSummary> before;
            lock (_gate)
            {
                before = _profiles;
            }

            var profiles = await catalog.SummarizeAsync(cancellationToken).ConfigureAwait(false);
            lock (_gate)
            {
                if (_disposed || workspace.Current.UserId != userId)
                {
                    return (false, before);
                }

                _profiles = profiles;
            }

            return (true, before);
        }
        finally
        {
            _reloadGate.Release();
        }
    }

    private void Raise(RuntimeEvent runtimeEvent)
    {
        try
        {
            EventRaised?.Invoke(runtimeEvent);
        }
        catch (Exception)
        {
            // Handlers must not throw; one that does cannot be allowed to break the command.
        }
    }
}
