using ReN4.Core.Model;
using ReN4.Core.Validation;

namespace ReN4.Web.Editing;

/// <summary>
/// The profile being edited: current and saved versions, undo and redo, selection, the clipboard for keys and dials
/// and live validation. Pure logic: it knows nothing about the browser or the API.
/// </summary>
public sealed class EditorState
{
    public const int MaxHistory = 100;

    /// <summary>Edits to the same field closer than this are one undo step (typing a title is not 20 steps).</summary>
    public static readonly TimeSpan CoalesceWindow = TimeSpan.FromSeconds(1.5);

    public sealed class Snapshot
    {
        internal Snapshot(long id, Profile profile, long layout) => (Id, Profile, Layout) = (id, profile, layout);

        internal long Id { get; }
        internal long Layout { get; }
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
    private IssueIndex? _shown;
    private string? _unfinished;
    private IReadOnlyList<ValidationIssue> _serverIssues = [];

    public EditorState(Profile profile, string? revision, TimeProvider? clock = null)
    {
        _clock = clock ?? TimeProvider.System;
        _current = Fresh(profile);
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

    /// <summary>Changes with every edit, undo or redo: equal values mean the same draft.</summary>
    public object Version => _current;

    /// <summary>
    /// Equal values mean that every key, knob and look is still where it was: nothing was swapped, pasted, cleared, added,
    /// removed or reordered in between, also through undo and redo. See <see cref="ProfileLayout"/>.
    /// </summary>
    public long Layout => _current.Layout;

    public bool CanUndo => _undo.Count > 0;

    public bool CanRedo => _redo.Count > 0;

    public int UndoDepth => _undo.Count;

    public int PageIndex { get; private set; }

    public ControlRef? Selected { get; private set; }

    public ControlContent? Clipboard { get; private set; }

    /// <summary>The part of the control being edited. Null shows its summary. See <see cref="ControlParts"/>.</summary>
    public string? Part { get; private set; }

    /// <summary>Local validation plus whatever the server reported on the last save attempt.</summary>
    public IssueIndex AllIssues => _issues;

    /// <summary>What the editor shows: an action that was just chosen is not wrong yet, it is unfinished.</summary>
    public IssueIndex Issues => _shown ??= _unfinished is { } path
        ? new IssueIndex(_issues.All.Where(i => !Pointers.IsWithin(i.Path, path)))
        : _issues;

    public Page? CurrentPage => PageIndex >= 0 && PageIndex < Profile.Pages.Count ? Profile.Pages[PageIndex] : null;

    // ---- edits ----

    /// <summary>Applies an edit. Returns false (and records nothing) when it changed nothing.</summary>
    /// <param name="replaces">The edit puts something else in a place, in a way the two profiles alone do not show.</param>
    public bool Apply(Func<Profile, Profile> edit, string? coalesceKey = null, bool replaces = false)
    {
        var page = CurrentPage?.Id;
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

        var id = _nextId++;
        _current = new Snapshot(id, next, replaces || ProfileLayout.Changed(_current.Profile, next) ? id : _current.Layout);
        _redo.Clear();
        _lastKey = coalesceKey;
        _lastEditAt = now;
        _serverIssues = [];
        AfterProfileChange(page);
        return true;
    }

    public bool Undo()
    {
        if (_undo.Count == 0) return false;
        var page = CurrentPage?.Id;
        _redo.Add(_current);
        _current = _undo[^1];
        _undo.RemoveAt(_undo.Count - 1);
        _lastKey = null;
        _serverIssues = [];
        AfterProfileChange(page);
        return true;
    }

    public bool Redo()
    {
        if (_redo.Count == 0) return false;
        var page = CurrentPage?.Id;
        _undo.Add(_current);
        _current = _redo[^1];
        _redo.RemoveAt(_redo.Count - 1);
        _lastKey = null;
        _serverIssues = [];
        AfterProfileChange(page);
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
        SetIssues();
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
        // A copied key or dial could carry an action from a version that never reached the history (for example, two
        // external edits in a row); pasting it later must not look like something typed in the editor.
        Clipboard = null;
        _current = Fresh(profile);
        _savedId = _current.Id;
        Saved = profile;
        Revision = revision;
        _lastKey = null;
        _serverIssues = [];
        ClampSelection();
        SetIssues();
        Changed?.Invoke();
    }

    public void SetServerIssues(IReadOnlyList<ValidationIssue> issues)
    {
        _serverIssues = issues;
        SetIssues();
        Changed?.Invoke();
    }

    /// <summary>Other profiles' ids, for <c>profile.switch</c> checks.</summary>
    public void SetKnownProfiles(IEnumerable<string> ids)
    {
        _knownProfiles = new HashSet<string>(ids) { Profile.Id };
        SetIssues();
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
        var index = IsSelected(control) ? StateIndex : 0;
        return states is not null && index >= 0 && index < states.Count ? states[index] : default;
    }

    /// <summary>A knob and the screen above it are edited together, so choosing either selects both.</summary>
    public bool IsSelected(ControlRef control) =>
        Selected is { } selected && (selected == control
            || selected.Id == control.Id && selected.Kind is ControlKind.Knob or ControlKind.Zone
                && control.Kind is ControlKind.Knob or ControlKind.Zone);

    public int PageIndexOf(string pageId)
    {
        for (var i = 0; i < Profile.Pages.Count; i++)
        {
            if (Profile.Pages[i].Id == pageId) return i;
        }

        return -1;
    }

    /// <summary>Shows one part of the selected control, or its summary with null.</summary>
    public void OpenPart(string? part)
    {
        if (Selected is null || Part == part) return;
        SetPart(part);
        // The replica shows what is being edited: the base look, or the state.
        StateIndex = part is null ? 0 : ControlParts.InState(part) ? Math.Max(0, StateIndex) : -1;
        Changed?.Invoke();
    }

    private void SetPart(string? part)
    {
        Part = part;
        FinishAction();
    }

    /// <summary>Keeps the problems of an action that was just chosen quiet until its part is closed or the profile is saved.</summary>
    public void BeginAction(string pointer)
    {
        _unfinished = pointer;
        _shown = null;
        Changed?.Invoke();
    }

    internal void FinishAction()
    {
        _unfinished = null;
        _shown = null;
    }

    public void SelectPage(int index)
    {
        if (index < 0 || index >= Profile.Pages.Count || index == PageIndex) return;
        PageIndex = index;
        Selected = null;
        SetPart(null);
        Changed?.Invoke();
    }

    public void Select(ControlRef? control)
    {
        if (Selected == control) return;
        StateIndex = 0;
        Selected = control;
        SetPart(null);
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
            SetPart(ControlParts.Of(location, pointer));
            Changed?.Invoke();
            return true;
        }

        if (location.PageIndex is not { } page || page >= Profile.Pages.Count) return false;
        PageIndex = page;
        Selected = location.Control;
        SetPart(ControlParts.Of(location, pointer));
        Changed?.Invoke();
        return true;
    }

    /// <summary>Keeps what the key or dial holds to paste it elsewhere. An empty one leaves the clipboard as it was.</summary>
    public bool Copy(ControlRef control)
    {
        if (ControlMoves.Read(Profile, new Spot(PageIndex, control)) is not { } content) return false;
        Clipboard = content;
        Changed?.Invoke();
        return true;
    }

    public void ForgetClipboard()
    {
        if (Clipboard is null) return;
        Clipboard = null;
        Changed?.Invoke();
    }

    public bool Paste(ControlRef control) =>
        Clipboard is { } clip && Apply(p => ControlMoves.Paste(p, new Spot(PageIndex, control), clip), replaces: true);

    public bool Clear(ControlRef control) => Apply(p => ControlMoves.Clear(p, new Spot(PageIndex, control)), replaces: true);

    // ---- shared controls that give way to another one ----

    public bool UseCommon(ControlRef control) => Apply(p => ProfileOps.UseCommon(p, PageIndex, control), replaces: true);

    public bool BlankHere(ControlRef control) => Apply(p => ProfileOps.BlankHere(p, PageIndex, control), replaces: true);

    public bool MakeLocal(ControlRef control) => Apply(p => ProfileOps.MakeLocal(p, PageIndex, control), replaces: true);

    // ---- page edits keep the selection valid ----

    public bool AddPage(string name)
    {
        var changed = Apply(p => ProfileOps.AddPage(p, name));
        if (changed)
        {
            PageIndex = Profile.Pages.Count - 1;
            Selected = null;
            SetPart(null);
            Changed?.Invoke();
        }

        return changed;
    }

    public bool RemovePage(int index) => Apply(p => ProfileOps.RemovePage(p, index));

    public bool MovePage(int index, int delta) => Apply(p => ProfileOps.MovePage(p, index, delta));

    public bool DuplicatePage(int index)
    {
        var changed = Apply(p => ProfileOps.DuplicatePage(p, index));
        if (changed)
        {
            PageIndex = index + 1;
            Selected = null;
            SetPart(null);
            Changed?.Invoke();
        }

        return changed;
    }

    private Snapshot Fresh(Profile profile)
    {
        var id = _nextId++;
        return new Snapshot(id, profile, id);
    }

    private void AfterProfileChange(string? pageId)
    {
        // Moving or undoing can change the position of the page on screen, not which page it is.
        if (CurrentPage is not { } current || current.Id != pageId)
        {
            var index = pageId is null ? -1 : PageIndexOf(pageId);
            if (index >= 0) PageIndex = index;
            else Selected = null;
        }

        ClampSelection();
        SetIssues();
        Changed?.Invoke();
    }

    private void ClampSelection()
    {
        if (PageIndex >= Profile.Pages.Count)
        {
            PageIndex = Math.Max(0, Profile.Pages.Count - 1);
            Selected = null;
        }

        if (Selected is null) SetPart(null);
    }

    private void SetIssues()
    {
        _issues = Validate();
        _shown = null;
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
