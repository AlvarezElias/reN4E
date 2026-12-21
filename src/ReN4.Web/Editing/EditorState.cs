using ReN4.Core.Model;
using ReN4.Core.Validation;

namespace ReN4.Web.Editing;

/// <summary>
/// The profile being edited: current and saved versions, undo and redo, selection, the clipboard for keys
/// and live validation. Pure logic: it knows nothing about the browser or the API.
/// </summary>
public sealed class EditorState
{
    public const int MaxHistory = 100;

    /// <summary>Edits to the same field closer than this are one undo step (typing a title is not 20 steps).</summary>
    public static readonly TimeSpan CoalesceWindow = TimeSpan.FromSeconds(1.5);

    public sealed class Snapshot
    {
        internal Snapshot(long id, Profile profile) => (Id, Profile) = (id, profile);

        internal long Id { get; }
        public Profile Profile { get; }
    }

    private readonly TimeProvider _clock;
    private readonly List<Snapshot> _undo = [];
    private readonly List<Snapshot> _redo = [];
    private Snapshot _current;
    private long _savedId;
    private long _nextId;
    private string? _lastKey;
    private DateTimeOffset _lastEditAt;
    private IReadOnlySet<string> _knownProfiles = new HashSet<string>();
    private IssueIndex _issues;
    private IReadOnlyList<ValidationIssue> _serverIssues = [];

    public EditorState(Profile profile, string? revision, TimeProvider? clock = null)
    {
        _clock = clock ?? TimeProvider.System;
        _current = new Snapshot(_nextId++, profile);
        _savedId = _current.Id;
        Saved = profile;
        Revision = revision;
        _issues = Validate();
    }

    public event Action? Changed;

    public Profile Profile => _current.Profile;

    /// <summary>The version on disk as far as this editor knows.</summary>
    public Profile Saved { get; private set; }

    public string? Revision { get; private set; }

    public bool IsDirty => _current.Id != _savedId;

    public bool CanUndo => _undo.Count > 0;

    public bool CanRedo => _redo.Count > 0;

    public int UndoDepth => _undo.Count;

    public int PageIndex { get; private set; }

    public ControlRef? Selected { get; private set; }

    public KeySpec? Clipboard { get; private set; }

    /// <summary>Local validation plus whatever the server reported on the last save attempt.</summary>
    public IssueIndex Issues => _issues;

    public Page? CurrentPage => PageIndex >= 0 && PageIndex < Profile.Pages.Count ? Profile.Pages[PageIndex] : null;

    // ---- edits ----

    /// <summary>Applies an edit. Returns false (and records nothing) when it changed nothing.</summary>
    public bool Apply(Func<Profile, Profile> edit, string? coalesceKey = null)
    {
        var next = edit(_current.Profile);
        if (ReferenceEquals(next, _current.Profile) || next == _current.Profile) return false;

        var now = _clock.GetUtcNow();
        var merge = coalesceKey is not null
            && coalesceKey == _lastKey
            && now - _lastEditAt <= CoalesceWindow
            && _undo.Count > 0
            && _current.Id != _savedId;
        if (!merge)
        {
            _undo.Add(_current);
            if (_undo.Count > MaxHistory) _undo.RemoveAt(0);
        }

        _current = new Snapshot(_nextId++, next);
        _redo.Clear();
        _lastKey = coalesceKey;
        _lastEditAt = now;
        _serverIssues = [];
        AfterProfileChange();
        return true;
    }

    public bool Undo()
    {
        if (_undo.Count == 0) return false;
        _redo.Add(_current);
        _current = _undo[^1];
        _undo.RemoveAt(_undo.Count - 1);
        _lastKey = null;
        _serverIssues = [];
        AfterProfileChange();
        return true;
    }

    public bool Redo()
    {
        if (_redo.Count == 0) return false;
        _undo.Add(_current);
        _current = _redo[^1];
        _redo.RemoveAt(_redo.Count - 1);
        _lastKey = null;
        _serverIssues = [];
        AfterProfileChange();
        return true;
    }

    /// <summary>Keep the sent version reachable by undo even if typing continues during the request.</summary>
    public Snapshot CaptureForSave()
    {
        _lastKey = null;
        return _current;
    }

    internal bool IsCurrent(Snapshot snapshot) => _current == snapshot;

    public void MarkSaved(Snapshot sent, string revision)
    {
        _savedId = sent.Id;
        Saved = sent.Profile;
        Revision = revision;
        _serverIssues = [];
        _issues = Validate();
        Changed?.Invoke();
    }

    /// <summary>Takes a new revision without touching the content: used to overwrite after a conflict.</summary>
    public void AdoptRevision(string revision)
    {
        Revision = revision;
        Changed?.Invoke();
    }

    /// <summary>Replaces everything with a fresh copy from disk. Clears undo, redo and the dirty flag.</summary>
    public void Reset(Profile profile, string? revision)
    {
        _undo.Clear();
        _redo.Clear();
        // A copied key could carry an action from a version that never reached the history (for example, two
        // external edits in a row); pasting it later must not look like something typed in the editor.
        Clipboard = null;
        _current = new Snapshot(_nextId++, profile);
        _savedId = _current.Id;
        Saved = profile;
        Revision = revision;
        _lastKey = null;
        _serverIssues = [];
        ClampSelection();
        _issues = Validate();
        Changed?.Invoke();
    }

    public void SetServerIssues(IReadOnlyList<ValidationIssue> issues)
    {
        _serverIssues = issues;
        _issues = Validate();
        Changed?.Invoke();
    }

    /// <summary>Other profiles' ids, for <c>profile.switch</c> checks.</summary>
    public void SetKnownProfiles(IEnumerable<string> ids)
    {
        _knownProfiles = new HashSet<string>(ids) { Profile.Id };
        _issues = Validate();
        Changed?.Invoke();
    }

    // ---- selection and clipboard ----

    // -1 shows the base fields. Other controls preview their initial position.
    public int StateIndex { get; private set; } = -1;

    public void PreviewState(int index)
    {
        StateIndex = index;
        Changed?.Invoke();
    }

    public ControlState Preview(ControlRef control, IReadOnlyList<ControlState>? states)
    {
        var index = Selected == control ? StateIndex : 0;
        return states is not null && index >= 0 && index < states.Count ? states[index] : default;
    }

    public void SelectPage(int index)
    {
        if (index < 0 || index >= Profile.Pages.Count || index == PageIndex) return;
        PageIndex = index;
        Selected = null;
        Changed?.Invoke();
    }

    public void Select(ControlRef? control)
    {
        if (Selected == control) return;
        StateIndex = 0;
        Selected = control;
        Changed?.Invoke();
    }

    /// <summary>Goes to the page and control an issue points at, when the editor can show it.</summary>
    public bool Reveal(string pointer)
    {
        var location = PointerLocation.Parse(pointer);
        StateIndex = location.StateIndex ?? -1;
        if (location is { IsCommon: true, Control: { } common })
        {
            // Shared controls show on every page: stay on the current one.
            Selected = common;
            Changed?.Invoke();
            return true;
        }

        if (location.PageIndex is not { } page || page >= Profile.Pages.Count) return false;
        PageIndex = page;
        Selected = location.Control;
        Changed?.Invoke();
        return true;
    }

    public void CopyKey(string coordinate)
    {
        Clipboard = ProfileOps.GetKey(Profile, PageIndex, coordinate);
        Changed?.Invoke();
    }

    // ---- page edits keep the selection valid ----

    public bool AddPage(string name)
    {
        var changed = Apply(p => ProfileOps.AddPage(p, name));
        if (changed)
        {
            PageIndex = Profile.Pages.Count - 1;
            Selected = null;
            Changed?.Invoke();
        }

        return changed;
    }

    public bool RemovePage(int index)
    {
        var changed = Apply(p => ProfileOps.RemovePage(p, index));
        if (changed) ClampSelection();
        if (changed) Changed?.Invoke();
        return changed;
    }

    public bool MovePage(int index, int delta)
    {
        var changed = Apply(p => ProfileOps.MovePage(p, index, delta));
        if (changed && PageIndex == index)
        {
            PageIndex = index + delta;
            Changed?.Invoke();
        }

        return changed;
    }

    public bool DuplicatePage(int index)
    {
        var changed = Apply(p => ProfileOps.DuplicatePage(p, index));
        if (changed)
        {
            PageIndex = index + 1;
            Selected = null;
            Changed?.Invoke();
        }

        return changed;
    }

    private void AfterProfileChange()
    {
        ClampSelection();
        _issues = Validate();
        Changed?.Invoke();
    }

    private void ClampSelection()
    {
        if (PageIndex >= Profile.Pages.Count)
        {
            PageIndex = Math.Max(0, Profile.Pages.Count - 1);
            Selected = null;
        }
    }

    private IssueIndex Validate()
    {
        var local = ProfileValidator.Validate(Profile, new ValidationOptions { KnownProfileIds = _knownProfiles.Count == 0 ? null : _knownProfiles });
        if (_serverIssues.Count == 0) return new IssueIndex(local);
        // The server also checks things the browser cannot (icon files); do not show the same problem twice.
        var extra = _serverIssues.Where(s => !local.Any(l => l.Path == s.Path && l.Code == s.Code));
        return new IssueIndex(local.Concat(extra));
    }
}
