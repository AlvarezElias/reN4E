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

    /// <summary>Whether the control the runtime reports is on the screen the editor shows.</summary>
    public bool IsLit(ControlRef control) =>
        Live.IsLit(control) && Live.IsShowing(ProfileId, State.CurrentPage?.Id);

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
