using System.Diagnostics;
using ReN4.Device;
using ReN4.Core.Model;
using ReN4.Engine.Actions;
using ReN4.Engine.Device;
using ReN4.Rendering;

namespace ReN4.Engine.Painting;

/// <summary>
/// Keeps the deck's screens in line with the active page. It remembers what each key shows and sends only what
/// changed, as one batch. All members must be called under the engine's state lock.
/// </summary>
internal sealed class DeckPainter
{
    private static readonly RgbColor ErrorColor = new(0xE5, 0x39, 0x35);
    private static readonly RgbColor SuccessColor = new(0x43, 0xA0, 0x47);

    private readonly IDeckDevice _device;
    private readonly ArtBuilder _art;
    private readonly GifScheduler _gifs;
    private readonly TimeProvider _time;
    private readonly Action<Surface> _onOverlayElapsed;
    private readonly Action<string> _log;
    private readonly Dictionary<Surface, SurfaceArt> _shown = [];
    private readonly Dictionary<Surface, ITimer> _overlays = [];

    public DeckPainter(
        IDeckDevice device, ArtBuilder art, GifScheduler gifs, TimeProvider time,
        Action<Surface> onOverlayElapsed, Action<string> log)
    {
        _device = device;
        _art = art;
        _gifs = gifs;
        _time = time;
        _onOverlayElapsed = onOverlayElapsed;
        _log = log;
    }

    public DeckGeometry Geometry => _device.Geometry;

    public ArtBuilder Art => _art;

    /// <summary>Draws the page. Unchanged surfaces are skipped unless <paramref name="force"/> is set.</summary>
    public async Task PaintAsync(ActiveView? view, bool force, CancellationToken ct, Surface? only = null)
    {
        var start = _art.TraceGif ? Stopwatch.GetTimestamp() : 0;
        var geometry = _device.Geometry;
        var plan = new List<(Surface Surface, SurfaceArt Art)>(geometry.KeyCount + geometry.Zones);
        for (var i = 0; i < geometry.KeyCount; i++)
        {
            if (only is { } target && target != new Surface(DeckSurfaceKind.Key, i)) continue;
            var spec = view?.Page.Keys?.GetValueOrDefault(geometry.KeyCoordinate(i));
            if (spec?.States is { } states) spec = view!.Cycles.Current(states, spec.StateSource).Apply(spec);
            plan.Add((new Surface(DeckSurfaceKind.Key, i), await _art.BuildKeyAsync(view, spec, ct, i).ConfigureAwait(false)));
        }

        for (var i = 0; i < geometry.Zones; i++)
        {
            if (only is { } target && target != new Surface(DeckSurfaceKind.Zone, i)) continue;
            var knob = view is null ? null : ProfileControls.Knob(view.Profile, view.Page, (i + 1).ToString())?.Value;
            var state = view?.Cycles.Current(knob?.States, knob?.StateSource) ?? default;
            if (knob?.States is not null) knob = state.Apply(knob);
            plan.Add((new Surface(DeckSurfaceKind.Zone, i), await _art.BuildZoneAsync(view, knob, state.Style, ct, i).ConfigureAwait(false)));
        }

        var batch = new List<DeckImage>();
        foreach (var (surface, art) in plan)
        {
            // A system reading can change while a level or feedback frame is still visible.
            // Update its backing image without shortening the overlay's lifetime.
            if (only is not null && _overlays.ContainsKey(surface))
            {
                _shown[surface] = art;
                if (art is AnimatedArt next)
                {
                    _gifs.Set(surface, next);
                    _gifs.Pause(surface);
                }
                else
                {
                    _gifs.Remove(surface);
                }
                continue;
            }

            var hadOverlay = ClearOverlay(surface);
            var current = _shown.GetValueOrDefault(surface);
            if (!force && !hadOverlay && current?.Key == art.Key)
            {
                continue;
            }

            _shown[surface] = art;
            switch (art)
            {
                case StaticArt still:
                    _gifs.Remove(surface);
                    batch.Add(new DeckImage(surface.Kind, surface.Index, still.Jpeg));
                    break;
                case AnimatedArt animated:
                    var frame = new DeckImage(surface.Kind, surface.Index, _gifs.Set(surface, animated));
                    if (_art.TraceGif && current?.Key != animated.Key)
                    {
                        var probe = _device is N4DeckDevice ? new ImageWriteProbe() : null;
                        _ = TraceFirstFrameAsync(surface, animated, start, probe);
                        frame = frame with { Probe = probe };
                    }
                    batch.Add(frame);
                    break;
            }
        }

        Send(batch);
        _art.Trim(_shown.Values);
    }

    private async Task TraceFirstFrameAsync(Surface surface, AnimatedArt art, long paintStart, ImageWriteProbe? probe)
    {
        var prepared = art.Preparation;
        art.Preparation = null;
        var source = art.Key.StartsWith("giphy:", StringComparison.Ordinal) ? "giphy" : "local";
        var load = prepared is null ? "cache=hit" : FormattableString.Invariant(
            $"prepare_ms={Stopwatch.GetElapsedTime(prepared.Started, prepared.Ready).TotalMilliseconds:F1} decode_ms={prepared.Decode.TotalMilliseconds:F1} compose_ms={prepared.Compose.TotalMilliseconds:F1} repaint_ms={Stopwatch.GetElapsedTime(prepared.Ready).TotalMilliseconds:F1}");
        var prefix = $"gif surface={surface.Kind}-{surface.Index + 1} source={source} frames={art.Frames.Count} {load}";
        if (probe is null)
        {
            _log($"{prefix} transport=simulated");
            return;
        }

        if (await probe.Completion.ConfigureAwait(false) is not { } result)
        {
            _log($"{prefix} status=dropped");
            return;
        }

        var total = Stopwatch.GetElapsedTime(prepared?.Started ?? paintStart, result.QueuedAt) + result.Queue + result.WriteThroughFlush;
        _log(FormattableString.Invariant($"{prefix} queue_ms={result.Queue.TotalMilliseconds:F1} write_flush_ms={result.WriteThroughFlush.TotalMilliseconds:F1} total_ms={total.TotalMilliseconds:F1}"));
    }

    /// <summary>Forgets what was on screen, for a new or returning deck. The next paint draws everything.</summary>
    public void Reset()
    {
        foreach (var timer in _overlays.Values)
        {
            timer.Dispose();
        }

        _overlays.Clear();
        _art.StopStreams();
        _shown.Clear();
        _gifs.Clear();
    }

    /// <summary>Sends frames the scheduler says are due.</summary>
    public void Send(IReadOnlyList<DeckImage> images)
    {
        if (images.Count == 0)
        {
            return;
        }

        try
        {
            _device.SetImages(images);
        }
        catch (Exception e) when (e is IOException or InvalidOperationException or ObjectDisposedException)
        {
            // The device's Lost event reports the disconnection; the engine reacts there.
            _log($"No se pudo enviar imágenes al equipo: {e.GetType().Name}.");
        }
    }

    /// <summary>Shows a colored frame on a surface for a while, then restores what it showed.</summary>
    public void ShowFrame(Surface surface, FlashKind kind, TimeSpan duration)
    {
        if (!_shown.TryGetValue(surface, out var art))
        {
            return;
        }

        var baseImage = art switch
        {
            StaticArt still => still.Jpeg,
            AnimatedArt => _gifs.CurrentFrame(surface),
            _ => null,
        };
        if (baseImage is null)
        {
            return;
        }

        var framed = FrameOverlay.Draw(baseImage, kind == FlashKind.Error ? ErrorColor : SuccessColor);
        if (framed is null)
        {
            return;
        }

        ShowOverlay(surface, framed, duration);
    }

    /// <summary>Shows <paramref name="jpeg"/> on a surface for a while, then restores what it showed. Showing another
    /// overlay before that restarts the wait, so a turning knob keeps its level on screen.</summary>
    public void ShowOverlay(Surface surface, byte[] jpeg, TimeSpan duration)
    {
        if (!_shown.ContainsKey(surface))
        {
            return;
        }

        ClearOverlay(surface);
        _gifs.Pause(surface);
        _overlays[surface] = _time.CreateTimer(_ => _onOverlayElapsed(surface), null, duration, Timeout.InfiniteTimeSpan);
        Send([new DeckImage(surface.Kind, surface.Index, jpeg)]);
    }

    /// <summary>Removes the frame and draws the surface as it was.</summary>
    public void RestoreOverlay(Surface surface)
    {
        if (!ClearOverlay(surface) || !_shown.TryGetValue(surface, out var art))
        {
            return;
        }

        switch (art)
        {
            case StaticArt still:
                Send([new DeckImage(surface.Kind, surface.Index, still.Jpeg)]);
                break;
            case AnimatedArt:
                _gifs.Resume(surface);
                break;
        }
    }

    private bool ClearOverlay(Surface surface)
    {
        if (!_overlays.Remove(surface, out var timer))
        {
            return false;
        }

        timer.Dispose();
        return true;
    }
}
