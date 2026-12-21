using ReN4.Engine.Device;

namespace ReN4.Engine.Painting;

internal readonly record struct Surface(DeckSurfaceKind Kind, int Index);

/// <summary>
/// One timer for every animated key. Each animation follows its own frame delays on the shared clock, and the whole
/// deck is capped at a number of image updates per second (extra frames are dropped, never queued, so animations
/// keep their pace). All members must be called under the engine's state lock, except the timer callback it raises.
/// </summary>
internal sealed class GifScheduler : IDisposable
{
    private sealed class Animation
    {
        public required AnimatedArt Art { get; init; }
        public int Index { get; set; }
        public int ShownIndex { get; set; }
        public bool NeedsRedraw { get; set; }
        public bool Pending => NeedsRedraw || ShownIndex != Index;
        public long LastSent { get; set; }
        public long NextDueMs { get; set; }
        public int LoopsDone { get; set; }
        public bool Finished { get; set; }
        public bool Paused { get; set; }
    }

    private readonly TimeProvider _time;
    private readonly long _origin;
    private readonly double _updatesPerSecond;
    private readonly double _burst;
    private readonly Dictionary<Surface, Animation> _animations = [];
    private readonly ITimer _timer;
    private double _tokens;
    private long _lastRefillMs;
    private bool _allPaused;
    private long _sequence;

    /// <param name="onDue">Raised from the timer thread when frames are due; the engine then calls <see cref="Tick"/>.</param>
    public GifScheduler(TimeProvider time, int maxUpdatesPerSecond, Action onDue)
    {
        _time = time;
        _origin = time.GetTimestamp();
        _updatesPerSecond = Math.Max(1, maxUpdatesPerSecond);
        // A small burst absorbs the first frames of several keys without letting the deck exceed its rate for long.
        _burst = Math.Max(1, _updatesPerSecond / 10);
        _tokens = _burst;
        _timer = time.CreateTimer(_ => onDue(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
    }

    public int Count => _animations.Count;

    private long NowMs => (long)_time.GetElapsedTime(_origin).TotalMilliseconds;

    /// <summary>Returns the frame for a page repaint, preserving progress when waking or clearing an overlay.</summary>
    public byte[] Set(Surface surface, AnimatedArt art)
    {
        if (!_animations.TryGetValue(surface, out var a) || a.Art.Key != art.Key)
        {
            a = new Animation { Art = art, NextDueMs = NowMs + art.Frames[0].DurationMs };
            _animations[surface] = a;
        }

        a.Paused = false;
        a.ShownIndex = a.Index;
        a.NeedsRedraw = false;
        Reschedule();
        return art.Frames[a.Index].Jpeg;
    }

    public void Remove(Surface surface)
    {
        if (_animations.Remove(surface))
        {
            Reschedule();
        }
    }

    public void Clear()
    {
        _animations.Clear();
        Reschedule();
    }

    /// <summary>The frame an animation is on, so a temporary overlay can be drawn over it and removed later.</summary>
    public byte[]? CurrentFrame(Surface surface) =>
        _animations.TryGetValue(surface, out var a) ? a.Art.Frames[a.ShownIndex].Jpeg : null;

    public void Pause(Surface surface)
    {
        if (_animations.TryGetValue(surface, out var a))
        {
            a.Paused = true;
            Reschedule();
        }
    }

    /// <summary>Lets an animation run again; its current frame is sent again on the next tick.</summary>
    public void Resume(Surface surface)
    {
        if (_animations.TryGetValue(surface, out var a))
        {
            a.Paused = false;
            a.NeedsRedraw = true;
            Reschedule();
        }
    }

    /// <summary>Stops every animation (screen off or deck gone); on resume they continue from their current frame.</summary>
    public void SetPaused(bool paused)
    {
        _allPaused = paused;
        if (!paused)
        {
            var now = NowMs;
            foreach (var a in _animations.Values)
            {
                a.NextDueMs = now + a.Art.Frames[a.Index].DurationMs;
                a.NeedsRedraw = true;
            }
        }

        Reschedule();
    }

    /// <summary>Advances every animation to the current time and returns the frames that should be drawn now.</summary>
    public IReadOnlyList<DeckImage> Tick()
    {
        var now = NowMs;
        Refill(now);
        var images = new List<DeckImage>();
        if (!_allPaused)
        {
            // Synchronized keys and zones tie on due time. Serve the least recently drawn first.
            foreach (var (surface, animation) in _animations.OrderBy(p => p.Value.LastSent))
            {
                if (animation.Paused)
                {
                    continue;
                }

                Advance(animation, now);
                if (animation.Pending && _tokens >= 1)
                {
                    _tokens -= 1;
                    animation.LastSent = ++_sequence;
                    animation.NeedsRedraw = false;
                    animation.ShownIndex = animation.Index;
                    images.Add(new DeckImage(surface.Kind, surface.Index, animation.Art.Frames[animation.Index].Jpeg));
                }
            }
        }

        Reschedule();
        return images;
    }

    public void Dispose() => _timer.Dispose();

    private static void Advance(Animation animation, long now)
    {
        if (animation.Finished || animation.NextDueMs > now)
        {
            return;
        }

        // After a long stall do not replay the time that was missed; pick up from now.
        if (now - animation.NextDueMs > 2000)
        {
            animation.NextDueMs = now;
        }

        var frames = animation.Art.Frames;
        while (animation.NextDueMs <= now)
        {
            var next = animation.Index + 1;
            if (next >= frames.Count)
            {
                animation.LoopsDone++;
                var repeat = animation.Art.RepeatCount;
                if (repeat != -1 && animation.LoopsDone > repeat)
                {
                    // Finished: hold the last frame.
                    animation.Finished = true;
                    animation.Index = frames.Count - 1;
                    return;
                }

                next = 0;
            }

            animation.Index = next;
            animation.NextDueMs += Math.Max(1, frames[next].DurationMs);
        }
    }

    private void Refill(long now)
    {
        _tokens = Math.Min(_burst, _tokens + (now - _lastRefillMs) * _updatesPerSecond / 1000.0);
        _lastRefillMs = now;
    }

    private void Reschedule()
    {
        if (_allPaused)
        {
            _timer.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
            return;
        }

        var now = NowMs;
        Refill(now);
        long? next = null;
        foreach (var animation in _animations.Values)
        {
            if (animation.Paused)
            {
                continue;
            }

            long? due = null;
            if (animation.Pending)
            {
                // A frame is waiting for room in the update budget.
                due = now + (_tokens >= 1 ? 0 : (long)Math.Ceiling((1 - _tokens) * 1000.0 / _updatesPerSecond));
            }
            else if (!animation.Finished)
            {
                due = animation.NextDueMs;
            }

            if (due is { } d && (next is null || d < next))
            {
                next = d;
            }
        }

        _timer.Change(
            next is { } at ? TimeSpan.FromMilliseconds(Math.Max(at - now, 1)) : Timeout.InfiniteTimeSpan,
            Timeout.InfiniteTimeSpan);
    }
}
