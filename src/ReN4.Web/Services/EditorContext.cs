using ReN4.Core.Actions;
using ReN4.Core.Model;
using ReN4.Core.Validation;
using ReN4.Web.Api;
using ReN4.Web.Editing;
using ReN4.Web.Live;

namespace ReN4.Web.Services;

/// <summary>What the editor's components need from the open profile, handed down as a cascading value.</summary>
public sealed class EditorContext(ProfileSession session, AppState app)
{
    public ProfileSession Session { get; } = session;

    public AppState App { get; } = app;

    public EditorState State => Session.State!;

    public LiveState Live => App.Live;

    public string ProfileId => Session.ProfileId!;

    public bool Edit(Func<Profile, Profile> edit, string? coalesceKey = null) => State.Apply(edit, coalesceKey);

    public bool SetAction(ActionPointer pointer, ProfileAction? action, string? coalesceKey = null) =>
        State.Apply(p => ProfileOps.SetAction(p, pointer, action), coalesceKey);

    public IReadOnlyList<ValidationIssue> IssuesAt(string path) => State.Issues.At(path);

    public string AssetUrl(string file) => ApiClient.AssetUrl(ProfileId, file);

    public ImagePickerSession Images { get; } = new(session, app.Api);

    public ControlCommands Commands { get; } = new(() => session.State, app.Live);

    public ApprovalItem? ApprovalFor(string pointer) => Session.Approvals.FirstOrDefault(a => a.Path == pointer);

    /// <summary>Whether the control has actions waiting for approval, its own or the ones it shares with every page.</summary>
    public bool IsPending(ControlRef control)
    {
        var page = State.CurrentPage;
        var common = EffectiveControls.IsCommon(State.Profile, State.PageIndex, control);
        return Session.Approvals.Any(a => !a.Approved && a.Approvable && a.Control == control.Path
            && (a.PageId == page?.Id || common && a.PageId == ""));
    }

    public string? ScreenImageUrl(KeyPreview? screen) =>
        DeckItems.SafeIcon(State.Profile, screen) is { } file ? AssetUrl(file) : null;

    public bool Activating { get; private set; }

    public string? ActivationBlock
    {
        get
        {
            if (!Live.Connected) return "Sin señal de reN4";
            if (Live.Status is null) return "Consultando el estado del N4E…";
            if (!Live.DeviceConnected) return "N4E desconectado";
            if (Activating) return "Activando…";
            if (Session.Saving) return "Esperando el guardado…";
            if (State.Issues.Errors > 0 || State.CurrentPage is null) return "Corregí los errores antes de activar";
            if (State.IsDirty || Session.LoadKind != LoadKind.Loaded) return "Guardá antes de activar";
            if (State.Revision is null || !Live.Status.Profiles.Any(p =>
                p.Id == ProfileId && p.Revision == State.Revision && p.Errors == 0))
                return "reN4 aún no confirmó la versión guardada";
            return null;
        }
    }

    /// <summary>The page the N4E shows now, with or without unsaved changes here.</summary>
    public bool IsActivePage(string pageId) => Live.IsShowing(ProfileId, pageId);

    /// <summary>The N4E is using this profile, whichever its page.</summary>
    public bool IsActiveProfile => Live.IsShowing(ProfileId, null);

    public PageFollower Follower { get; } = new();

    // Each has its own flag: a page change during a drag closes the action search, which must not free the drag.
    public bool Searching { get; set; }

    public bool Dragging { get; set; }

    public bool MenuOpen { get; set; }

    /// <summary>Something is being dragged, searched or chosen from a menu: not a moment to change the page.</summary>
    public bool Occupied => Searching || Dragging || MenuOpen;

    private string? _wanted;
    private bool _sending;

    public void FollowDevice()
    {
        if (Session.State is { } state)
            Follower.Observe(state, IsActiveProfile ? Live.Status?.ActivePageId : null, state.Part is not null || Occupied);
    }

    /// <summary>Opens a page here and, when both go together, on the N4E.</summary>
    public Task OpenPageAsync(int index)
    {
        State.SelectPage(index);
        Follower.Dismiss();
        return Follower.Enabled ? ShowOnDeviceAsync() : Task.CompletedTask;
    }

    /// <summary>The device only has the pages of the saved version.</summary>
    public bool IsSaved(Page page) => State.Saved.Pages.Any(p => p.Id == page.Id);

    /// <summary>
    /// Shows the current page on the N4E when it is using this profile. It works with unsaved changes: the device shows
    /// the saved version of the page.
    /// </summary>
    public async Task ShowOnDeviceAsync()
    {
        if (!IsActiveProfile || State.CurrentPage is not { } page || !IsSaved(page)) return;
        if (!_sending && IsActivePage(page.Id)) return;
        _wanted = page.Id;
        Follower.Asked(page.Id);
        if (_sending) return;
        _sending = true;
        try
        {
            // One request at a time: after several quick clicks only the last page is worth asking for.
            while (_wanted is { } target)
            {
                _wanted = null;
                var result = await App.Api.ActivateProfileAsync(ProfileId, target);
                if (result.IsOk && result.Value?.Ok == true || _wanted is not null) continue;
                Follower.AskFailed();
                Live.Notify(NoticeKind.Warning, result.Message ?? result.Value?.Message ?? "No se pudo cambiar la página del N4E.");
            }
        }
        finally
        {
            _sending = false;
        }
    }

    public ActionNames Names => new(
        App.AppName,
        id => State.Profile.Pages.FirstOrDefault(p => p.Id == id)?.Name ?? id,
        id => App.Profiles.FirstOrDefault(p => p.Id == id)?.Name ?? id);

    public async Task ActivateAsync()
    {
        if (ActivationBlock is not null || State.CurrentPage is not { } page || Live.IsShowing(ProfileId, page.Id)) return;
        Activating = true;
        try
        {
            // Only the live status confirms the page. A command can succeed before that event arrives.
            var result = await App.Api.ActivateProfileAsync(ProfileId, page.Id);
            if (!result.IsOk || result.Value?.Ok != true)
                Live.Notify(NoticeKind.Warning, result.Message ?? result.Value?.Message ?? "No se pudo activar la página.");
        }
        finally
        {
            Activating = false;
        }
    }

    /// <summary>Whether the control the runtime reports is on the screen the editor shows.</summary>
    public bool IsLit(ControlRef control) =>
        State.CurrentPage is { } page && Live.IsShowing(ProfileId, page.Id) && Live.IsLit(control);

    /// <summary>Runs the saved action on the Mac. It needs the saved version because the host runs what is on disk.</summary>
    public async Task TestAsync(ActionPointer pointer)
    {
        if (State.IsDirty)
        {
            Live.Notify(NoticeKind.Warning, "Guarda el perfil antes de probar: el equipo ejecuta la versión guardada.");
            return;
        }

        var result = await App.Api.TestActionAsync(ProfileId, pointer.ToString());
        if (result.IsOk) Live.Notify(NoticeKind.Info, "Acción enviada. Si es sensible y no está aprobada, aparecerá un aviso de bloqueo.");
        else Live.Notify(NoticeKind.Warning, result.Message ?? "No se pudo probar la acción.");
    }
}
