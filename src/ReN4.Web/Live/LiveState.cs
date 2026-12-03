using ReN4.Core.Runtime;
using ReN4.Web.Editing;

namespace ReN4.Web.Live;

public enum NoticeKind
{
    Info,
    Warning,
    Error,
}

public sealed record Notice(long Id, NoticeKind Kind, string Text, DateTimeOffset At);

/// <summary>
/// What the editor knows about the running device, fed by the <c>/api/events</c> WebSocket: connection, active profile
/// and page, controls being pressed and the notices for blocked or failed actions. Pure: tests feed it events.
/// </summary>
public sealed class LiveState(TimeProvider? clock = null)
{
    public static readonly TimeSpan PulseLength = TimeSpan.FromMilliseconds(450);
    public static readonly TimeSpan NoticeLifetime = TimeSpan.FromSeconds(12);
    private const int MaxNotices = 5;

    private readonly TimeProvider _clock = clock ?? TimeProvider.System;
    private readonly HashSet<ControlRef> _pressed = [];
    private readonly Dictionary<ControlRef, DateTimeOffset> _pulses = [];
    private readonly Dictionary<string, string?> _reloaded = [];
    private readonly List<Notice> _notices = [];
    private long _nextNotice;

    public event Action? Changed;

    /// <summary>True while the WebSocket to ren4 is open.</summary>
    public bool Connected { get; private set; }

    public RuntimeStatus? Status { get; private set; }

    public bool DeviceConnected => Status?.Device.Connection == DeviceConnection.Connected;

    public IReadOnlyList<Notice> Notices => _notices;

    public bool HasActivity => _pressed.Count > 0 || _pulses.Count > 0 || _notices.Count > 0;

    public void SetConnected(bool connected)
    {
        if (Connected == connected) return;
        Connected = connected;
        if (!connected)
        {
            _pressed.Clear();
            _pulses.Clear();
        }

        Changed?.Invoke();
    }

    public void SetStatus(RuntimeStatus status)
    {
        Status = status;
        Changed?.Invoke();
    }

    public void Apply(RuntimeEvent runtimeEvent)
    {
        switch (runtimeEvent)
        {
            case StatusChangedEvent status:
                Status = status.Status;
                break;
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

    public void Dismiss(long id)
    {
        if (_notices.RemoveAll(n => n.Id == id) > 0) Changed?.Invoke();
    }

    /// <summary>True while the control is held down or was just touched, turned or swiped.</summary>
    public bool IsLit(ControlRef control) => _pressed.Contains(control) || _pulses.ContainsKey(control);

    /// <summary>Whether the live control is on the page the editor shows.</summary>
    public bool IsShowing(string profileId, string? pageId) =>
        Status is { } s && s.ActiveProfileId == profileId && (pageId is null || s.ActivePageId == pageId);

    /// <summary>Drops pulses and notices that are over. Returns true when something changed.</summary>
    public bool Expire()
    {
        var now = _clock.GetUtcNow();
        var changed = false;
        foreach (var control in _pulses.Where(p => p.Value <= now).Select(p => p.Key).ToList())
        {
            _pulses.Remove(control);
            changed = true;
        }

        changed |= _notices.RemoveAll(n => now - n.At > NoticeLifetime) > 0;
        if (changed) Changed?.Invoke();
        return changed;
    }

    private void ApplyInput(ControlInputEvent input)
    {
        if (!ControlRef.TryParse(input.Control, out var control)) return;
        switch (input.Input)
        {
            case ControlInput.Down:
                _pressed.Add(control);
                break;
            case ControlInput.Up:
                _pressed.Remove(control);
                Pulse(control);
                break;
            default:
                Pulse(control);
                break;
        }
    }

    private void Pulse(ControlRef control) => _pulses[control] = _clock.GetUtcNow() + PulseLength;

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

    private void Add(NoticeKind kind, string text)
    {
        _notices.Add(new Notice(_nextNotice++, kind, text, _clock.GetUtcNow()));
        if (_notices.Count > MaxNotices) _notices.RemoveAt(0);
    }
}
