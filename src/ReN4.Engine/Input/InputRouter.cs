using ReN4.Core.Actions;
using ReN4.Core.Model;
using ReN4.Core.Runtime;
using ReN4.Device.Models;
using ReN4.Engine.Actions;
using ReN4.Engine.Device;

namespace ReN4.Engine.Input;

/// <summary>
/// Turns raw deck inputs into action requests: long and short key presses, knob turns merged over a short window,
/// strip taps and swipes. It runs on the HID thread, so it only updates small state under a lock, arms timers and
/// hands work over; it never waits for an action.
/// </summary>
internal sealed class InputRouter : IDisposable
{
    private readonly DeckGeometry _geometry;
    private readonly TimeProvider _time;
    private readonly TimeSpan _longPress;
    private readonly TimeSpan _knobWindow;
    private readonly Func<ActiveView?> _view;
    private readonly Action<ActionRequest> _submit;
    private readonly Action<RuntimeEvent> _emit;
    private readonly Lock _lock = new();
    private readonly Dictionary<int, PressState> _presses = [];
    private readonly Dictionary<int, KnobGroup> _knobs = [];
    private bool _disposed;

    public InputRouter(
        DeckGeometry geometry, TimeProvider time, TimeSpan longPress, TimeSpan knobWindow,
        Func<ActiveView?> view, Action<ActionRequest> submit, Action<RuntimeEvent> emit)
    {
        _geometry = geometry;
        _time = time;
        _longPress = longPress;
        _knobWindow = knobWindow;
        _view = view;
        _submit = submit;
        _emit = emit;
    }

    public void Handle(ControlEvent e)
    {
        switch (e.Kind)
        {
            case ControlKind.Key:
                HandleKey(e.Index, e.Action);
                break;
            case ControlKind.Knob:
                HandleKnob(e.Index, e.Action);
                break;
            case ControlKind.Zone:
                // The firmware reports a zone only when the finger lifts.
                if (e.Action == InputAction.Up)
                {
                    HandleZone(e.Index);
                }

                break;
            case ControlKind.Swipe:
                HandleSwipe(e.Action == InputAction.SwipeLeft);
                break;
        }
    }

    public void Dispose()
    {
        lock (_lock)
        {
            _disposed = true;
            foreach (var press in _presses.Values)
            {
                press.Timer?.Dispose();
            }

            foreach (var group in _knobs.Values)
            {
                group.Timer?.Dispose();
            }

            _presses.Clear();
            _knobs.Clear();
        }
    }

    // ---- Keys ----

    private sealed class PressState
    {
        public required string Control { get; init; }
        public required string Coordinate { get; init; }
        public required ActiveView? View { get; init; }
        public required KeySpec? Spec { get; init; }
        public ITimer? Timer { get; set; }
        public bool LongFired { get; set; }
        public bool Done { get; set; }
    }

    private void HandleKey(int index, InputAction action)
    {
        if (action == InputAction.Down)
        {
            KeyDown(index);
        }
        else if (action == InputAction.Up)
        {
            KeyUp(index);
        }
    }

    private void KeyDown(int index)
    {
        var coordinate = _geometry.KeyCoordinate(index);
        var view = _view();
        var spec = view?.Page.Keys?.GetValueOrDefault(coordinate);
        var state = new PressState { Control = "keys/" + coordinate, Coordinate = coordinate, View = view, Spec = spec };

        lock (_lock)
        {
            if (_disposed)
            {
                return;
            }

            if (_presses.Remove(index, out var stale))
            {
                stale.Done = true;
                stale.Timer?.Dispose();
            }

            _presses[index] = state;
            if (spec?.OnLongPress is not null)
            {
                state.Timer = _time.CreateTimer(OnLongPressElapsed, state, _longPress, Timeout.InfiniteTimeSpan);
            }
        }

        _emit(new ControlInputEvent { At = _time.GetUtcNow(), Control = state.Control, Input = ControlInput.Down });

        // Without a long-press action there is nothing to wait for: press fires on the way down.
        if (spec is { OnLongPress: null, OnPress: { } press })
        {
            Submit(state, press, "onPress", "press");
        }
    }

    private void KeyUp(int index)
    {
        PressState? state;
        lock (_lock)
        {
            if (!_presses.Remove(index, out state))
            {
                return;
            }

            state.Done = true;
            state.Timer?.Dispose();
        }

        _emit(new ControlInputEvent { At = _time.GetUtcNow(), Control = state.Control, Input = ControlInput.Up });

        var spec = state.Spec;
        if (spec is { OnLongPress: not null, OnPress: { } press } && !state.LongFired)
        {
            Submit(state, press, "onPress", "press");
        }

        if (spec?.OnRelease is { } release)
        {
            Submit(state, release, "onRelease", "release", release: true);
        }
    }

    private void OnLongPressElapsed(object? stateObject)
    {
        var state = (PressState)stateObject!;
        lock (_lock)
        {
            if (state.Done || state.LongFired)
            {
                return;
            }

            state.LongFired = true;
        }

        if (state.Spec?.OnLongPress is { } action)
        {
            Submit(state, action, "onLongPress", "longPress");
        }
    }

    private void Submit(PressState state, ProfileAction action, string slot, string trigger, bool release = false)
    {
        if (state.View is not { } view)
        {
            return;
        }

        _submit(new ActionRequest
        {
            BusyKey = release ? state.Control + "#release" : state.Control,
            Control = state.Control,
            UserId = view.UserId,
            ProfileId = view.ProfileId,
            Pointer = $"/pages/{view.PageIndex}/keys/{state.Coordinate}/{slot}",
            Trigger = trigger,
            Action = action,
            Variables = view.Variables,
        });
    }

    // ---- Knobs ----

    private sealed class KnobGroup
    {
        public required bool Left { get; init; }
        public required ActiveView? View { get; init; }
        public required KnobSpec? Spec { get; init; }
        public int Count { get; set; } = 1;
        public ITimer? Timer { get; set; }
    }

    private void HandleKnob(int index, InputAction action)
    {
        switch (action)
        {
            case InputAction.Down:
                KnobPress(index);
                break;
            case InputAction.RotateLeft:
            case InputAction.RotateRight:
                KnobTurn(index, action == InputAction.RotateLeft);
                break;
        }
    }

    private void KnobPress(int index)
    {
        var view = _view();
        var id = (index + 1).ToString();
        var control = "knobs/" + id;
        _emit(new ControlInputEvent { At = _time.GetUtcNow(), Control = control, Input = ControlInput.Down });
        if (view?.Page.Knobs?.GetValueOrDefault(id)?.OnPress is { } press)
        {
            _submit(new ActionRequest
            {
                BusyKey = control,
                Control = control,
                UserId = view.UserId,
                ProfileId = view.ProfileId,
                Pointer = $"/pages/{view.PageIndex}/knobs/{id}/onPress",
                Trigger = "press",
                Action = press,
                Variables = view.Variables,
            });
        }
    }

    private void KnobTurn(int index, bool left)
    {
        KnobGroup? flushNow = null;
        lock (_lock)
        {
            if (_disposed)
            {
                return;
            }

            if (_knobs.TryGetValue(index, out var current))
            {
                if (current.Left == left)
                {
                    current.Count++;
                    return;
                }

                // The direction changed: what was gathered goes out now, in order.
                flushNow = current;
                current.Timer?.Dispose();
                _knobs.Remove(index);
            }

            var view = _view();
            var group = new KnobGroup
            {
                Left = left,
                View = view,
                Spec = view?.Page.Knobs?.GetValueOrDefault((index + 1).ToString()),
            };
            _knobs[index] = group;
            group.Timer = _time.CreateTimer(_ => FlushKnob(index, group), null, _knobWindow, Timeout.InfiniteTimeSpan);
        }

        if (flushNow is not null)
        {
            Emit(index, flushNow);
        }
    }

    private void FlushKnob(int index, KnobGroup group)
    {
        lock (_lock)
        {
            if (!_knobs.TryGetValue(index, out var current) || !ReferenceEquals(current, group))
            {
                return;
            }

            _knobs.Remove(index);
            group.Timer?.Dispose();
        }

        Emit(index, group);
    }

    private void Emit(int index, KnobGroup group)
    {
        var id = (index + 1).ToString();
        var control = "knobs/" + id;
        _emit(new ControlInputEvent
        {
            At = _time.GetUtcNow(),
            Control = control,
            Input = group.Left ? ControlInput.RotateLeft : ControlInput.RotateRight,
            Count = group.Count,
        });

        var action = group.Left ? group.Spec?.OnRotateLeft : group.Spec?.OnRotateRight;
        if (action is null || group.View is not { } view)
        {
            return;
        }

        var slot = group.Left ? "onRotateLeft" : "onRotateRight";
        _submit(new ActionRequest
        {
            BusyKey = control,
            Control = control,
            UserId = view.UserId,
            ProfileId = view.ProfileId,
            Pointer = $"/pages/{view.PageIndex}/knobs/{id}/{slot}",
            Trigger = group.Left ? "rotateLeft" : "rotateRight",
            Action = action,
            Variables = view.Variables,
            Count = group.Count,
            Coalesce = true,
        });
    }

    // ---- Strip ----

    private void HandleZone(int index)
    {
        var view = _view();
        var id = (index + 1).ToString();
        var control = "strip/zones/" + id;
        _emit(new ControlInputEvent { At = _time.GetUtcNow(), Control = control, Input = ControlInput.Tap });
        if (view is null)
        {
            return;
        }

        // The zone shows the knob below it, so a zone without its own action does what pressing that knob does.
        var (action, pointer) = view.Page.Strip?.Zones?.GetValueOrDefault(id)?.OnTap is { } tap
            ? (tap, $"/pages/{view.PageIndex}/strip/zones/{id}/onTap")
            : (view.Page.Knobs?.GetValueOrDefault(id)?.OnPress, $"/pages/{view.PageIndex}/knobs/{id}/onPress");
        if (action is null)
        {
            return;
        }

        _submit(new ActionRequest
        {
            BusyKey = control,
            Control = control,
            UserId = view.UserId,
            ProfileId = view.ProfileId,
            Pointer = pointer,
            Trigger = "tap",
            Action = action,
            Variables = view.Variables,
        });
    }

    private void HandleSwipe(bool left)
    {
        var view = _view();
        _emit(new ControlInputEvent
        {
            At = _time.GetUtcNow(),
            Control = "strip",
            Input = left ? ControlInput.SwipeLeft : ControlInput.SwipeRight,
        });

        var action = left ? view?.Page.Strip?.OnSwipeLeft : view?.Page.Strip?.OnSwipeRight;
        if (action is null || view is null)
        {
            return;
        }

        _submit(new ActionRequest
        {
            BusyKey = "strip",
            Control = "strip",
            UserId = view.UserId,
            ProfileId = view.ProfileId,
            Pointer = $"/pages/{view.PageIndex}/strip/{(left ? "onSwipeLeft" : "onSwipeRight")}",
            Trigger = left ? "swipeLeft" : "swipeRight",
            Action = action,
            Variables = view.Variables,
        });
    }
}
