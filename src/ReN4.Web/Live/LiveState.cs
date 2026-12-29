using ReN4.Core.Runtime;
using ReN4.Web.Editing;

namespace ReN4.Web.Live;

public enum NoticeKind
{
    Info,
    Warning,
    Error,
}

/// <summary>Whether the device answers through its PD port, the one that goes to the computer.</summary>
public enum DeviceLink
{
    /// <summary>The editor has no signal from reN4, so it cannot tell.</summary>
    Unknown,
    Disconnected,
    Connecting,
    Connected,
}

/// <summary>
/// Totals since the editor opened: clicks turned (positive clockwise) and presses or taps. Being totals, the
/// 3D view can miss updates and still end in the right position.
/// </summary>
public readonly record struct ControlMotion(long Turned, long Presses);

public sealed record Notice(long Id, NoticeKind Kind, string Text, DateTimeOffset At)
{
    public UndoOffer? Undo { get; init; }

    public TimeSpan Lifetime { get; init; } = LiveState.NoticeLifetime;
}

/// <summary>«Deshacer» on a notice. It is offered only while undoing takes back what the notice tells.</summary>
public sealed record UndoOffer(Func<bool> Available, Action Run);

/// <summary>
/// What the editor knows about the running device, fed by the <c>/api/events</c> WebSocket: connection, active profile
/// and page, controls being pressed and the notices for blocked or failed actions. Pure: tests feed it events.
/// </summary>
public sealed class LiveState(TimeProvider? clock = null)
{
    public static readonly TimeSpan PulseLength = TimeSpan.FromMilliseconds(450);
    public static readonly TimeSpan NoticeLifetime = TimeSpan.FromSeconds(12);
    /// <summary>For notices of what was just done by hand.</summary>
    public static readonly TimeSpan ShortLifetime = TimeSpan.FromSeconds(6);

    private const int MaxNotices = 5;

    private readonly TimeProvider _clock = clock ?? TimeProvider.System;
    private readonly HashSet<ControlRef> _pressed = [];
    private readonly record struct Pulse(DateTimeOffset Until, long? Steps);
    private readonly Dictionary<ControlRef, Pulse> _pulses = [];
    private readonly Dictionary<ControlRef, ControlMotion> _motion = [];
    private readonly Dictionary<string, string?> _reloaded = [];
    private readonly List<Notice> _notices = [];
    private long _nextNotice;

    public event Action? Changed;

    /// <summary>True while the WebSocket to ren4 is open.</summary>
    public bool Connected { get; private set; }

    public RuntimeStatus? Status { get; private set; }

    public bool DeviceConnected => Status?.Device.Connection == DeviceConnection.Connected;

    public DeviceLink Link => (Connected, Status?.Device.Connection) switch
    {
        (true, DeviceConnection.Connected) => DeviceLink.Connected,
        (true, DeviceConnection.Connecting) => DeviceLink.Connecting,
        (true, DeviceConnection.Disconnected) => DeviceLink.Disconnected,
        _ => DeviceLink.Unknown,
    };

    public IReadOnlyList<Notice> Notices => _notices;

    public bool HasActivity => _pressed.Count > 0 || _pulses.Count > 0 || _notices.Count > 0;

    public void SetConnected(bool connected)
    {
        if (Connected == connected) return;
        Connected = connected;
        // Each socket starts with a fresh status event. Never reuse the previous connection's page.
        Status = null;
        ClearInputs();
        Changed?.Invoke();
    }

    private void ClearInputs()
    {
        _pressed.Clear();
        _pulses.Clear();
    }

    public void SetStatus(RuntimeStatus status)
    {
        if (status.Device.Connection != DeviceConnection.Connected ||
            Status?.UserId != status.UserId || Status?.ActiveProfileId != status.ActiveProfileId ||
            Status?.ActivePageId != status.ActivePageId)
            ClearInputs();

        Status = status;
        Changed?.Invoke();
    }

    public void Apply(RuntimeEvent runtimeEvent)
    {
        switch (runtimeEvent)
        {
            case StatusChangedEvent status:
                SetStatus(status.Status);
                return;
            case ControlInputEvent input:
                ApplyInput(input);
                break;
            case ActionRunEvent run:
                ApplyRun(run);
                break;
            case ProfileReloadedEvent reloaded:
                _reloaded[reloaded.ProfileId] = reloaded.Revision;
                if (reloaded.KeptPrevious)
                {
                    Add(NoticeKind.Warning, $"El archivo del perfil \"{reloaded.ProfileId}\" tiene errores: sigue activa su última versión válida.");
                }

                break;
        }

        Changed?.Invoke();
    }

    /// <summary>The revision the runtime last loaded for a profile, to notice edits made outside the editor.</summary>
    public string? ReloadedRevision(string profileId) => _reloaded.GetValueOrDefault(profileId);

    /// <summary>Adds a notice from outside the event stream (for example the answer to a test run).</summary>
    public void Notify(NoticeKind kind, string text)
    {
        Add(kind, text);
        Changed?.Invoke();
    }

    /// <summary>
    /// Tells what was just done. There is one such notice at a time: the previous one, and its «Deshacer», make way.
    /// </summary>
    public void Report(string text, UndoOffer? undo = null)
    {
        _notices.RemoveAll(n => n.Lifetime == ShortLifetime);
        Add(NoticeKind.Info, text, undo, ShortLifetime);
        Changed?.Invoke();
    }

    /// <summary>Takes away the notices whose «Deshacer» no longer means what they say.</summary>
    public void RetireOffers(bool all = false)
    {
        if (_notices.RemoveAll(n => n.Undo is { } undo && (all || !undo.Available())) > 0) Changed?.Invoke();
    }

    public void Dismiss(long id)
    {
        if (_notices.RemoveAll(n => n.Id == id) > 0) Changed?.Invoke();
    }

    /// <summary>True while the control is held down or was just touched, turned or swiped.</summary>
    public bool IsLit(ControlRef control) => _pressed.Contains(control) || _pulses.ContainsKey(control);

    /// <summary>True only while a key is down. Knobs and zones do not report their release.</summary>
    public bool IsHeld(ControlRef control) => _pressed.Contains(control);

    public ControlMotion MotionOf(ControlRef control) => _motion.GetValueOrDefault(control);

    /// <summary>Net clicks in the current burst, positive clockwise. Zero indicates a reversal to the starting point.</summary>
    public long? RotationSteps(ControlRef control) =>
        _pulses.TryGetValue(control, out var pulse) && pulse.Until > _clock.GetUtcNow() ? pulse.Steps : null;

    /// <summary>Whether the live control is on the page the editor shows.</summary>
    public bool IsShowing(string profileId, string? pageId) =>
        Connected && DeviceConnected && Status is { } s && s.ActiveProfileId == profileId && (pageId is null || s.ActivePageId == pageId);

    public TimeSpan NextExpiration()
    {
        DateTimeOffset? next = _notices.Count > 0 ? _notices.Min(n => n.At + n.Lifetime) : null;
        foreach (var pulse in _pulses.Values)
            if (next is null || pulse.Until < next) next = pulse.Until;
        if (next is null) return Timeout.InfiniteTimeSpan;
        var remaining = next.Value - _clock.GetUtcNow();
        return TimeSpan.FromMilliseconds(Math.Max(1, Math.Ceiling(remaining.TotalMilliseconds)));
    }

    /// <summary>Drops pulses and notices that are over. Returns true when something changed.</summary>
    public bool Expire()
    {
        var now = _clock.GetUtcNow();
        var changed = false;
        foreach (var control in _pulses.Where(p => p.Value.Until <= now).Select(p => p.Key).ToList())
        {
            _pulses.Remove(control);
            changed = true;
        }

        changed |= _notices.RemoveAll(n => now - n.At >= n.Lifetime) > 0;
        if (changed) Changed?.Invoke();
        return changed;
    }

    private void ApplyInput(ControlInputEvent input)
    {
        if (!Connected || !DeviceConnected || Status?.ActivePageId is null || Status.ActiveProfileId is null ||
            !ControlRef.TryParse(input.Control, out var control)) return;

        if (control.Kind == ControlKind.Key)
        {
            if (input.Input == ControlInput.Down)
            {
                _pulses.Remove(control);
                if (_pressed.Add(control)) Move(control, presses: 1);
                return;
            }

            // A release from the previous page must not light a key on the new one.
            if (input.Input == ControlInput.Up && !_pressed.Remove(control)) return;
        }

        long? steps = null;
        if (control.Kind == ControlKind.Knob && input.Input is ControlInput.RotateLeft or ControlInput.RotateRight)
        {
            if (input.Count <= 0) return;
            var turned = input.Input == ControlInput.RotateRight ? input.Count : -input.Count;
            steps = (RotationSteps(control) ?? 0) + turned;
            Move(control, turned: turned);
        }
        else if (input.Input is ControlInput.Down or ControlInput.Tap)
        {
            Move(control, presses: 1);
        }

        _pulses[control] = new Pulse(_clock.GetUtcNow() + PulseLength, steps);
    }

    private void Move(ControlRef control, long turned = 0, long presses = 0)
    {
        var total = MotionOf(control);
        _motion[control] = new ControlMotion(total.Turned + turned, total.Presses + presses);
    }

    private void ApplyRun(ActionRunEvent run)
    {
        var where = PointerLocation.Parse(run.ActionPointer) is { Control: { } control, Slot: { } slot }
            ? $"{control.Label}, {ControlRef.SlotLabel(slot).ToLowerInvariant()}"
            : run.ActionType;
        switch (run.Outcome)
        {
            case ActionOutcome.Blocked:
                Add(NoticeKind.Warning, $"Acción bloqueada ({where}): {run.Message ?? "necesita aprobación."}");
                break;
            case ActionOutcome.Failed:
                Add(NoticeKind.Error, $"La acción falló ({where}): {run.Message ?? "sin detalles."}");
                break;
            case ActionOutcome.TimedOut:
                Add(NoticeKind.Error, $"La acción tardó demasiado ({where}).");
                break;
        }
    }

    private void Add(NoticeKind kind, string text, UndoOffer? undo = null, TimeSpan? lifetime = null)
    {
        _notices.Add(new Notice(_nextNotice++, kind, text, _clock.GetUtcNow()) { Undo = undo, Lifetime = lifetime ?? NoticeLifetime });
        if (_notices.Count > MaxNotices) _notices.RemoveAt(0);
    }
}
