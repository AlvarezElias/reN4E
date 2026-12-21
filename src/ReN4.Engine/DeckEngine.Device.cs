using ReN4.Core.Runtime;
using ReN4.Device.Models;
using ReN4.Engine.Actions;
using ReN4.Engine.Device;
using ReN4.Engine.Input;
using ReN4.Engine.Painting;
using ReN4.Storage;

namespace ReN4.Engine;

// Finding the deck, reacting to it going away, and reading its inputs.
public sealed partial class DeckEngine
{
    private void OnScanDue()
    {
        if (Volatile.Read(ref _device) is not null)
        {
            SpawnState(async () =>
            {
                var awake = _deps.ReadDisplayAwake?.Invoke() ?? _displayAwake;
                if (awake != _displayAwake) await ApplyDisplayAwakeAsync(awake).ConfigureAwait(false);
                else if (awake) RequestRead();
            });

            return;
        }

        if (Interlocked.CompareExchange(ref _scanning, 1, 0) != 0)
        {
            return;
        }

        Spawn(async () =>
        {
            try
            {
                await ConnectOnceAsync().ConfigureAwait(false);
            }
            finally
            {
                Volatile.Write(ref _scanning, 0);
            }
        });
    }

    private async Task ConnectOnceAsync()
    {
        if (Volatile.Read(ref _device) is not null)
        {
            return;
        }

        var attempt = Interlocked.Increment(ref _attempt);
        IDeckDevice? device;
        try
        {
            device = await _deps.Connector.ConnectAsync(() => OnDeviceFound(attempt), _shutdown.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (Exception e) when (e is IOException or InvalidOperationException)
        {
            _log($"No se pudo conectar con el equipo: {e.GetType().Name}.");
            device = null;
        }

        try
        {
            await WithGateAsync(async () =>
            {
                _lastFinishedAttempt = attempt;
                if (device is null)
                {
                    if (_connection == DeviceConnection.Connecting)
                    {
                        _connection = DeviceConnection.Disconnected;
                        PublishStatus();
                    }
                }
                else if (_shutdown.IsCancellationRequested)
                {
                    device.Close(handBack: true);
                }
                else
                {
                    await OnDeviceConnectedAsync(device).ConfigureAwait(false);
                }

                return true;
            }, CancellationToken.None).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            device?.Close(handBack: true);
        }
    }

    /// <summary>The connector found a device and started the (slow) handshake: show "connecting".</summary>
    private void OnDeviceFound(int attempt) =>
        SpawnState(() =>
        {
            if (_device is null && _lastFinishedAttempt < attempt)
            {
                _connection = DeviceConnection.Connecting;
                PublishStatus();
            }

            return Task.CompletedTask;
        });

    private async Task OnDeviceConnectedAsync(IDeckDevice device)
    {
        _lastSerial = device.Serial;
        TryStorage(() => _db.AppState.Set(LastSerialKey, device.Serial));

        _inputHandler = e => OnDeviceInput(device, e);
        _lostHandler = _ => OnDeviceLost(device);
        device.Input += _inputHandler;
        device.Lost += _lostHandler;

        _geometry = device.Geometry;
        Volatile.Write(ref _router, new InputRouter(
            device.Geometry, _time, _options.LongPress, _options.KnobWindow,
            () => Volatile.Read(ref _view), _runner.Submit, Emit,
            surface => SpawnState(() => _displayAwake && _painter is { } painter
                ? painter.PaintAsync(_view, false, _shutdown.Token, surface)
                : Task.CompletedTask)));
        _painter = new DeckPainter(
            device, new ArtBuilder(device.Geometry, _files!, _options.LoadGiphy,
                surface => SpawnState(() => _displayAwake && _painter is { } active
                    ? active.PaintAsync(_view, false, _shutdown.Token, surface)
                    : Task.CompletedTask), _options.TraceGif), _gifs, _time, OnOverlayElapsed, _log);
        _displayAwake = _deps.ReadDisplayAwake?.Invoke() ?? _displayAwake;
        _gifs.SetPaused(!_displayAwake);

        TryRestoreFor(device.Serial);
        Volatile.Write(ref _device, device);
        _connection = DeviceConnection.Connected;
        device.SetBrightness(_brightness);

        RefreshView();
        PersistSelection();
        await RepaintAsync(force: true).ConfigureAwait(false);
        if (_frontmost is not null)
        {
            await EvaluateAppRuleAsync().ConfigureAwait(false);
        }

        PublishStatus();
    }

    /// <summary>A returning device brings back the profile and page it showed last.</summary>
    private void TryRestoreFor(string serial)
    {
        if (_user is null)
        {
            return;
        }

        DeviceStateRecord? record = null;
        TryStorage(() => record = _db.Devices.Get(_user.UserId, serial));
        if (record?.ProfileId is { } id && IsUsable(id))
        {
            var pages = _loaded[id].Profile!.Pages;
            var index = Math.Max(record.PageId is null ? 0 : pages.ToList().FindIndex(p => p.Id == record.PageId), 0);
            _manual = new Selection(id, pages[index].Id);
            _autoProfileId = null;
            _pageIndex = index;
        }
    }

    private void OnDeviceLost(IDeckDevice device) =>
        SpawnState(() =>
        {
            if (!ReferenceEquals(_device, device))
            {
                return Task.CompletedTask;
            }

            Volatile.Write(ref _device, null);
            _connection = DeviceConnection.Disconnected;
            if (_inputHandler is not null)
            {
                device.Input -= _inputHandler;
            }

            if (_lostHandler is not null)
            {
                device.Lost -= _lostHandler;
            }

            Volatile.Read(ref _router)?.Dispose();
            Volatile.Write(ref _router, null);
            StopWatchingControls();
            _painter?.Reset();
            _painter = null;
            _gifs.SetPaused(true);
            try
            {
                device.Close(handBack: false);
            }
            catch (Exception e) when (e is IOException or InvalidOperationException or ObjectDisposedException)
            {
                // The device is already gone.
            }

            PublishStatus();
            return Task.CompletedTask;
        });

    /// <summary>
    /// The HID callback. It only reads snapshots and arms timers: nothing here waits for an action, the gate or the disk.
    /// </summary>
    private void OnDeviceInput(IDeckDevice source, ControlEvent e)
    {
        if (ReferenceEquals(Volatile.Read(ref _device), source))
        {
            Volatile.Read(ref _router)?.Handle(e);
        }
    }

    // ---- Animation and feedback ----

    private void OnGifDue()
    {
        if (Interlocked.Exchange(ref _gifTickQueued, 1) == 1)
        {
            return;
        }

        SpawnState(() =>
        {
            Volatile.Write(ref _gifTickQueued, 0);
            var frames = _gifs.Tick();
            _painter?.Send(frames);
            return Task.CompletedTask;
        });
    }

    public void RefreshGiphy() => SpawnState(() =>
    {
        _painter?.Art.StopStreams();
        return _displayAwake && _painter is { } painter
            ? painter.PaintAsync(_view, false, _shutdown.Token)
            : Task.CompletedTask;
    });

    private void OnOverlayElapsed(Surface surface) =>
        SpawnState(() =>
        {
            if (_displayAwake)
            {
                _painter?.RestoreOverlay(surface);
            }

            return Task.CompletedTask;
        });

    void IEngineOps.Flash(string control, FlashKind kind)
    {
        var geometry = Volatile.Read(ref _geometry);
        if (geometry is null || SurfaceFor(control, geometry) is not { } surface)
        {
            return;
        }

        SpawnState(() =>
        {
            if (_displayAwake)
            {
                _painter?.ShowFrame(surface, kind, _options.FrameDuration);
            }

            return Task.CompletedTask;
        });
    }

    void IEngineOps.ShowLevel(string control, string label, int? percent, bool muted)
    {
        var geometry = Volatile.Read(ref _geometry);
        if (geometry is null || SurfaceFor(control, geometry) is not { } surface)
        {
            return;
        }

        SpawnState(() =>
        {
            if (_displayAwake && _painter is { } painter && painter.Art.BuildLevel(surface.Kind, label, percent, muted) is { } jpeg)
            {
                painter.ShowOverlay(surface, jpeg, _options.LevelDuration);
            }

            return Task.CompletedTask;
        });
    }

    /// <summary>The screen that shows a control: a key's own, or for a knob the strip zone above it.</summary>
    private static Surface? SurfaceFor(string control, DeckGeometry geometry)
    {
        if (control.StartsWith("knobs/", StringComparison.Ordinal)
            && int.TryParse(control["knobs/".Length..], out var knob) && knob >= 1 && knob <= geometry.Zones)
        {
            return new Surface(DeckSurfaceKind.Zone, knob - 1);
        }

        if (control.StartsWith("keys/", StringComparison.Ordinal) && geometry.KeyIndex(control["keys/".Length..]) is { } key)
        {
            return new Surface(DeckSurfaceKind.Key, key);
        }

        if (control.StartsWith("strip/zones/", StringComparison.Ordinal)
            && int.TryParse(control["strip/zones/".Length..], out var zone) && zone >= 1 && zone <= geometry.Zones)
        {
            return new Surface(DeckSurfaceKind.Zone, zone - 1);
        }

        return null;
    }
}
