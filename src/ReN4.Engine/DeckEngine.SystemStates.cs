using ReN4.Core.Model;
using ReN4.Engine.Device;
using ReN4.Engine.Painting;
using ReN4.Platform.MacOS;

namespace ReN4.Engine;

public sealed partial class DeckEngine
{
    private sealed record Watch(Surface Surface, StateSource Source, IReadOnlyList<ControlState> States);

    // Replacing the list invalidates reads started for a previous page, user or device.
    private List<Watch> _watches = [];
    private bool _readingStates;
    private bool _readAgain;
    private CancellationTokenSource? _stateRead;

    private void StopWatchingControls()
    {
        _watches = [];
        _readAgain = false;
        _stateRead?.Cancel();
    }

    private void WatchVisibleControls(DeckGeometry geometry)
    {
        StopWatchingControls();
        if (_view is not { } view) return;

        foreach (var (coordinate, key) in view.Page.Keys ?? new Dictionary<string, KeySpec>())
        {
            if (key is { StateSource: { } source, States: { Count: 2 } states } && geometry.KeyIndex(coordinate) is { } i)
                _watches.Add(new Watch(new Surface(DeckSurfaceKind.Key, i), source, states));
        }
        for (var i = 0; i < geometry.Zones; i++)
        {
            var knob = ProfileControls.Knob(view.Profile, view.Page, (i + 1).ToString())?.Value;
            if (knob is { StateSource: { } source, States: { Count: 2 } states })
                _watches.Add(new Watch(new Surface(DeckSurfaceKind.Zone, i), source, states));
        }

        foreach (var watch in _watches) ObserveFrontmost(watch);
        RequestRead();
    }

    private bool ObserveFrontmost(Watch watch) =>
        watch.Source.Type == "app.frontmost" && _frontmost is not null &&
        _cycles.Observe(watch.States, string.Equals(_frontmost, watch.Source.BundleId, StringComparison.OrdinalIgnoreCase));

    private async Task UpdateFrontmostStatesAsync()
    {
        foreach (var watch in _watches)
            if (ObserveFrontmost(watch)) await PaintWatchAsync(watch).ConfigureAwait(false);
    }

    private Task PaintWatchAsync(Watch watch) =>
        _displayAwake && _painter is { } painter
            ? painter.PaintAsync(_view, false, _shutdown.Token, watch.Surface)
            : Task.CompletedTask;

    // Called under the state gate. Do not hold it across osascript or delay GIFs and input.
    private void RequestRead()
    {
        if (!_watches.Any(w => w.Source.Type != "app.frontmost")) return;
        if (_readingStates)
        {
            _readAgain = true;
            return;
        }

        var watches = _watches;
        var read = CancellationTokenSource.CreateLinkedTokenSource(_shutdown.Token);
        _stateRead = read;
        _readingStates = true;
        Spawn(async () =>
        {
            try
            {
                await ReadStatesAsync(watches, read.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (read.IsCancellationRequested) { }
            finally
            {
                await _gate.WaitAsync(CancellationToken.None).ConfigureAwait(false);
                try
                {
                    _stateRead = null;
                    _readingStates = false;
                    if (_readAgain)
                    {
                        _readAgain = false;
                        RequestRead();
                    }
                }
                finally
                {
                    _gate.Release();
                    read.Dispose();
                }
            }
        });
    }

    private async Task ReadStatesAsync(List<Watch> watches, CancellationToken ct)
    {
        var running = new Dictionary<string, bool?>(StringComparer.OrdinalIgnoreCase);
        bool? IsRunning(string id)
        {
            if (!running.TryGetValue(id, out var result))
                running[id] = result = _deps.IsAppRunning?.Invoke(id);
            return result;
        }

        foreach (var group in watches.Where(w => w.Source.Type != "app.frontmost").GroupBy(w => w.Source))
        {
            ct.ThrowIfCancellationRequested();
            var source = group.Key;
            bool? active = source.Type switch
            {
                "microphone.muted" => _deps.Audio.MicrophoneMuted(),
                "audio.muted" => (await _deps.Audio.GetAsync(ct).ConfigureAwait(false)) is { Success: true } audio
                    ? audio.State?.Muted : null,
                "app.running" => IsRunning(source.BundleId!),
                "media.playing" => IsRunning(source.BundleId!) switch
                {
                    true => await AppStatus.IsPlayingAsync(_deps.ProcessRunner, source.BundleId!, ct).ConfigureAwait(false),
                    false => false,
                    _ => null,
                },
                _ => null,
            };
            // Never keep a "muted" badge when switching to an input that cannot report mute.
            if (active is null && source.Type != "microphone.muted") continue;
            await WithGateAsync(async () =>
            {
                if (!ReferenceEquals(watches, _watches)) return false;
                foreach (var watch in group)
                    if (_cycles.Observe(watch.States, active)) await PaintWatchAsync(watch).ConfigureAwait(false);
                return true;
            }, ct).ConfigureAwait(false);
        }
    }
}
