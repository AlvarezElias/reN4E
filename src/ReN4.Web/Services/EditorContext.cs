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

    public string AssetUrl(string file) => ApiClient.AssetUrl(ProfileId, file, Session.AssetVersion);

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

    public bool IsActivePage(string pageId) =>
        ActivationBlock is null && Live.IsShowing(ProfileId, pageId);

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
