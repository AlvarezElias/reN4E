using ReN4.Core.Actions;
using ReN4.Core.Model;
using ReN4.Core.Runtime;
using ReN4.Device.Models;
using ReN4.Engine.Actions;
using ReN4.Engine.Device;
using ReN4.Engine.Painting;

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
    private readonly Func<ActionRequest, bool> _submit;
    private readonly Action<RuntimeEvent> _emit;
    private readonly Action<Surface> _repaint;
    private readonly Lock _lock = new();
    private readonly Dictionary<int, PressState> _presses = [];
    private readonly Dictionary<int, KnobGroup> _knobs = [];
    private bool _disposed;

    public InputRouter(
        DeckGeometry geometry, TimeProvider time, TimeSpan longPress, TimeSpan knobWindow,
        Func<ActiveView?> view, Func<ActionRequest, bool> submit, Action<RuntimeEvent> emit, Action<Surface> repaint)
    {
        _geometry = geometry;
        _time = time;
        _longPress = longPress;
        _knobWindow = knobWindow;
        _view = view;
        _submit = submit;
        _emit = emit;
        _repaint = repaint;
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
        if (spec is { OnLongPress: null })
        {
            KeyPress(index, state);
        }
    }

    private void KeyPress(int index, PressState state)
    {
        if (state.View is not { } view || state.Spec is not { } key) return;
        Press(view, new Surface(DeckSurfaceKind.Key, index), state.Control, $"/pages/{view.PageIndex}/{state.Control}",
            key.States, key.StateSource, key.OnPress, "press");
    }

    private void Press(ActiveView view, Surface surface, string control, string path,
        IReadOnlyList<ControlState>? states, StateSource? source, ProfileAction? fallback, string trigger)
    {
        bool Run(ProfileAction? action, string pointer) => action is null || _submit(new ActionRequest
        {
            BusyKey = control,
            Control = control,
            UserId = view.UserId,
            ProfileId = view.ProfileId,
            Pointer = pointer,
            Trigger = trigger,
            Action = action,
            Variables = view.Variables,
        });

        if (states is not { Count: >= 2 })
        {
            Run(fallback, path + "/onPress");
            return;
        }

        bool SubmitAt(int i) => i >= 0 && states[i].OnPress is { } action
            ? Run(action, $"{path}/states/{i}/onPress")
            : Run(fallback, path + "/onPress");

        if (source is not null)
        {
            SubmitAt(view.Cycles.Index(states, source));
            return;
        }

        // Reserve the visible action before advancing. A rejected busy press leaves the display unchanged.
        if (view.Cycles.Press(states, SubmitAt))
        {
            _repaint(surface);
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
        if (spec is { OnLongPress: not null } && !state.LongFired)
        {
            KeyPress(index, state);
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
        public required Effective<KnobSpec>? Effective { get; init; }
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
        if (view is not null) PressKnob(view, index, id, control, "press");
    }

    private void PressKnob(ActiveView view, int index, string id, string control, string trigger)
    {
        if (ProfileControls.Knob(view.Profile, view.Page, id) is not { } knob) return;
        var path = knob.IsCommon ? $"/knobs/{id}" : $"/pages/{view.PageIndex}/knobs/{id}";
        Press(view, new Surface(DeckSurfaceKind.Zone, index), control, path, knob.Value.States, knob.Value.StateSource, knob.Value.OnPress, trigger);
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
                Effective = view is null ? null : ProfileControls.Knob(view.Profile, view.Page, (index + 1).ToString()),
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

        var action = group.Left ? group.Effective?.Value.OnRotateLeft : group.Effective?.Value.OnRotateRight;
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
            Pointer = ProfileControls.KnobPointer(view.PageIndex, id, slot, group.Effective!.Value.IsCommon),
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
        var zone = ProfileControls.Zone(view.Profile, view.Page, id);
        if (zone?.Value.OnTap is not { } action)
        {
            PressKnob(view, index, id, control, "tap");
            return;
        }

        var pointer = ProfileControls.ZonePointer(view.PageIndex, id, zone.Value.IsCommon);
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

        var swipe = view is null ? null : ProfileControls.Swipe(view.Profile, view.Page, left);
        if (swipe is not { } found || view is null)
        {
            return;
        }

        var action = found.Value;

        _submit(new ActionRequest
        {
            BusyKey = "strip",
            Control = "strip",
            UserId = view.UserId,
            ProfileId = view.ProfileId,
            Pointer = ProfileControls.SwipePointer(view.PageIndex, left, found.IsCommon),
            Trigger = left ? "swipeLeft" : "swipeRight",
            Action = action,
            Variables = view.Variables,
        });
    }
}
