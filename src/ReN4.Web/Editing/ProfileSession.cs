using ReN4.Core.Json;
using ReN4.Core.Model;
using ReN4.Core.Runtime;
using ReN4.Core.Validation;
using ReN4.Web.Api;

namespace ReN4.Web.Editing;

public enum SaveKind
{
    Saved,
    NothingToSave,

    /// <summary>The profile has errors; nothing was sent, or the server refused it.</summary>
    Invalid,

    /// <summary>The file on disk changed since it was opened. The user decides what to do: never resolved silently.</summary>
    Conflict,
    Unauthorized,
    Failed,
}

/// <summary>Text for the notice that lists what a save approved.</summary>
public static class ApprovedNotice
{
    private const int MaxListed = 5;

    public static string Format(IReadOnlyList<ApprovedAction> approved)
    {
        if (approved.Count == 0) return "";
        var head = approved.Count == 1 ? "Se aprobó 1 acción: " : $"Se aprobaron {approved.Count} acciones: ";
        var text = head + string.Join("; ", approved.Take(MaxListed).Select(a => a.Summary));
        return approved.Count > MaxListed ? $"{text}; y {approved.Count - MaxListed} más." : text + ".";
    }
}

public sealed record SaveOutcome(SaveKind Kind, string? Message = null, IReadOnlyList<ApprovedAction>? Approved = null)
{
    public int ApprovedCount => Approved?.Count ?? 0;

    public bool IsSaved => Kind == SaveKind.Saved;
}

public enum LoadKind
{
    Loaded,

    /// <summary>The file on disk has errors; the editor works on the last valid version and saving repairs it.</summary>
    UsingLastValid,

    /// <summary>There is no valid version to edit. <see cref="ProfileSession.RawText"/> shows the file.</summary>
    Failed,
    NotFound,
    Unauthorized,
    Unreachable,
}

public sealed record LoadOutcome(LoadKind Kind, string? Message = null);

/// <summary>
/// One profile open in the editor: loading, saving with <c>If-Match</c>, conflicts, approvals and history.
/// The state lives in <see cref="EditorState"/>; this class only talks to the API and keeps the two in step.
/// </summary>
public sealed class ProfileSession(ApiClient api, TimeProvider? clock = null)
{
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;

    public string? ProfileId { get; private set; }

    public EditorState? State { get; private set; }

    /// <summary>Issues the file on disk had when it was opened (only for <c>usingLastValid</c> and <c>failed</c>).</summary>
    public IReadOnlyList<ValidationIssue> DiskIssues { get; private set; } = [];

    /// <summary>The file's text when it could not be loaded as a profile.</summary>
    public string? RawText { get; private set; }

    public LoadKind LoadKind { get; private set; }

    public IReadOnlyList<ApprovalItem> Approvals { get; private set; } = [];

    public IReadOnlyList<HistoryItem> History { get; private set; } = [];

    /// <summary>Set after a 409: the editor shows it and offers reload or overwrite.</summary>
    public string? ConflictMessage { get; private set; }

    public bool Saving { get; private set; }

    /// <summary>Bumped after every icon upload so previews reload the image.</summary>
    public int AssetVersion { get; private set; }

    internal event Action? Loading;
    public event Action? Changed;

    public async Task<LoadOutcome> LoadAsync(string id, IEnumerable<string>? knownProfiles = null, CancellationToken ct = default)
    {
        Loading?.Invoke();
        ProfileId = id;
        ConflictMessage = null;
        var result = await api.GetProfileAsync(id, ct).ConfigureAwait(false);
        if (!result.IsOk)
        {
            State = null;
            return Fail(result.Status switch
            {
                ApiStatus.NotFound => LoadKind.NotFound,
                ApiStatus.Unauthorized => LoadKind.Unauthorized,
                ApiStatus.Unreachable => LoadKind.Unreachable,
                _ => LoadKind.Failed,
            }, result.Message);
        }

        var document = result.Value!;
        DiskIssues = document.Status == ProfileDocument.Loaded ? [] : document.Issues;
        RawText = document.Raw;
        Profile? profile = null;
        if (document.Profile is { } element)
        {
            try
            {
                profile = ProfileJson.Deserialize(element.GetRawText());
            }
            catch (System.Text.Json.JsonException)
            {
            }
        }

        if (profile is null)
        {
            State = null;
            return Fail(LoadKind.Failed, "El archivo del perfil tiene errores y no hay una versión válida para editar.");
        }

        if (State is { } existing && ProfileId == id && existing.Profile.Id == id)
        {
            existing.Reset(profile, document.Revision);
        }
        else
        {
            State = new EditorState(profile, document.Revision, _clock);
        }

        if (knownProfiles is not null) State.SetKnownProfiles(knownProfiles);
        LoadKind = document.Status == ProfileDocument.UsingLastValid ? LoadKind.UsingLastValid : LoadKind.Loaded;
        await RefreshApprovalsAsync(ct).ConfigureAwait(false);
        await RefreshHistoryAsync(ct).ConfigureAwait(false);
        Changed?.Invoke();
        return new LoadOutcome(LoadKind);

        LoadOutcome Fail(LoadKind kind, string? message)
        {
            LoadKind = kind;
            Changed?.Invoke();
            return new LoadOutcome(kind, message);
        }
    }

    /// <summary>Throws away local changes and reads the file again.</summary>
    public Task<LoadOutcome> ReloadAsync(IEnumerable<string>? knownProfiles = null, CancellationToken ct = default) =>
        ProfileId is { } id ? LoadAsync(id, knownProfiles, ct) : Task.FromResult(new LoadOutcome(LoadKind.NotFound));

    /// <param name="approveEdited">
    /// Ask the host to approve the sensitive actions typed in this editor. Only a plain save does this: after a conflict
    /// the file on disk is not the version the user was editing, so nothing is approved on their behalf.
    /// </param>
    public async Task<SaveOutcome> SaveAsync(bool approveEdited = true, CancellationToken ct = default)
    {
        if (State is not { } state || ProfileId is not { } id) return new SaveOutcome(SaveKind.Failed, "No hay un perfil abierto.");
        if (!state.IsDirty && LoadKind == LoadKind.Loaded) return new SaveOutcome(SaveKind.NothingToSave);
        state.FinishAction();
        if (state.Issues.Errors > 0)
        {
            return new SaveOutcome(SaveKind.Invalid, "El perfil tiene errores. Corrígelos para poder guardar.");
        }

        if (state.Revision is null) return new SaveOutcome(SaveKind.Failed, "No se conoce la revisión del archivo. Vuelve a cargar el perfil.");

        var sent = state.CaptureForSave();
        Saving = true;
        Changed?.Invoke();
        try
        {
            var result = await api.SaveProfileAsync(id, sent.Profile, state.Revision, approveEdited, ct).ConfigureAwait(false);
            return await AfterSaveAsync(state, sent, result, ct).ConfigureAwait(false);
        }
        finally
        {
            Saving = false;
            Changed?.Invoke();
        }
    }

    /// <summary>
    /// The user chose to keep their version over the one that appeared on disk: take the revision that is there now
    /// and save again. Only called after the conflict was shown.
    /// </summary>
    public async Task<SaveOutcome> OverwriteAsync(CancellationToken ct = default)
    {
        if (State is not { } state || ProfileId is not { } id) return new SaveOutcome(SaveKind.Failed, "No hay un perfil abierto.");
        var latest = await api.GetProfileAsync(id, ct).ConfigureAwait(false);
        if (!latest.IsOk || latest.Value!.Revision is not { } revision)
        {
            return new SaveOutcome(latest.Status == ApiStatus.Unauthorized ? SaveKind.Unauthorized : SaveKind.Failed,
                latest.Message ?? "No se pudo leer la versión nueva del archivo.");
        }

        state.AdoptRevision(revision);
        ConflictMessage = null;
        return await SaveAsync(approveEdited: false, ct).ConfigureAwait(false);
    }

    private async Task<SaveOutcome> AfterSaveAsync(EditorState state, EditorState.Snapshot sent, ApiResult<SaveResponse> result, CancellationToken ct)
    {
        switch (result.Status)
        {
            case ApiStatus.Ok:
                state.MarkSaved(sent, result.Value!.Revision);
                ConflictMessage = null;
                LoadKind = LoadKind.Loaded;
                DiskIssues = [];
                await RefreshApprovalsAsync(ct).ConfigureAwait(false);
                await RefreshHistoryAsync(ct).ConfigureAwait(false);
                return new SaveOutcome(SaveKind.Saved, Approved: result.Value.Approved);
            case ApiStatus.Conflict:
                ConflictMessage = result.Message ?? "El archivo del perfil cambió en el disco desde que lo abriste.";
                return new SaveOutcome(SaveKind.Conflict, ConflictMessage);
            case ApiStatus.Invalid:
                if (state.IsCurrent(sent) && result.Issues is { Count: > 0 } issues) state.SetServerIssues(issues);
                return new SaveOutcome(SaveKind.Invalid, result.Message);
            case ApiStatus.Unauthorized:
                return new SaveOutcome(SaveKind.Unauthorized, result.Message);
            default:
                return new SaveOutcome(SaveKind.Failed, result.Message);
        }
    }

    public async Task RefreshApprovalsAsync(CancellationToken ct = default)
    {
        if (ProfileId is not { } id) return;
        var result = await api.GetApprovalsAsync(id, ct).ConfigureAwait(false);
        if (result.IsOk) Approvals = result.Value!;
        Changed?.Invoke();
    }

    public async Task RefreshHistoryAsync(CancellationToken ct = default)
    {
        if (ProfileId is not { } id) return;
        var result = await api.GetHistoryAsync(id, ct).ConfigureAwait(false);
        if (result.IsOk) History = result.Value!;
        Changed?.Invoke();
    }

    /// <summary>Approves or revokes a saved action. The caller has already shown the user what it does.</summary>
    public async Task<ApiResult<ApprovalChange>> SetApprovalAsync(string path, bool approve, CancellationToken ct = default)
    {
        if (ProfileId is not { } id) return new ApiResult<ApprovalChange>(ApiStatus.Failed, default, "No hay un perfil abierto.");
        var result = approve
            ? await api.ApproveAsync(id, path, ct).ConfigureAwait(false)
            : await api.RevokeAsync(id, path, ct).ConfigureAwait(false);
        if (result.IsOk) await RefreshApprovalsAsync(ct).ConfigureAwait(false);
        return result;
    }

    /// <summary>Restores a history entry on disk and loads it. Local changes are replaced.</summary>
    public async Task<ApiResult<SaveResponse>> RestoreAsync(long entry, IEnumerable<string>? knownProfiles = null, CancellationToken ct = default)
    {
        if (ProfileId is not { } id) return new ApiResult<SaveResponse>(ApiStatus.Failed, default, "No hay un perfil abierto.");
        var result = await api.RestoreHistoryAsync(id, entry, ct).ConfigureAwait(false);
        if (result.IsOk) await LoadAsync(id, knownProfiles, ct).ConfigureAwait(false);
        return result;
    }

    /// <summary>Uploads an image into the profile and returns the relative path to use in <c>icon.file</c>.</summary>
    public async Task<(string? Path, string? Error)> UploadIconAsync(string fileName, byte[] data, CancellationToken ct = default)
    {
        if (ProfileId is not { } id) return (null, "No hay un perfil abierto.");
        var path = IconNaming.PathFor(fileName, data);
        if (path is null) return (null, "Solo se admiten imágenes PNG, JPG, GIF, WebP o BMP.");
        var result = await api.UploadAssetAsync(id, path, data, ct).ConfigureAwait(false);
        if (!result.IsOk) return (null, result.Message);
        ct.ThrowIfCancellationRequested();
        AssetVersion++;
        Changed?.Invoke();
        return (path, null);
    }

    public void NotifyChanged() => Changed?.Invoke();
}
