using ReN4.Core.Model;

namespace ReN4.Web.Editing;

/// <summary>Where a chosen image comes from: bytes to copy into the profile, a file it already has, or why it failed.</summary>
public sealed record PickedImage(string? FileName, byte[]? Data, string? ProfileFile, string? Error)
{
    public static PickedImage Copy(string fileName, byte[] data) => new(fileName, data, null, null);

    public static PickedImage Reuse(string profileFile) => new(null, null, profileFile, null);

    public static PickedImage Failed(string error) => new(null, null, null, error);
}

/// <summary>One choice in the picker. The key tells the choices apart, to mark the one on its way.</summary>
public sealed record ImageRequest(string Key, Func<CancellationToken, Task<PickedImage>> Load);

/// <summary>
/// Applies the image the user chose. The latest choice wins, it only reaches the control it was made for, it is one step
/// of undo, and until it arrives the control keeps the image it had.
/// </summary>
public sealed class ImageChoice(ProfileSession session)
{
    private sealed record AppliedImage(ImageTarget Target, EditorState State, object Version, string Key);

    private CancellationTokenSource? _current;
    private AppliedImage? _applied;
    private (ImageTarget Target, string Message, Func<Task> Retry)? _error;

    /// <summary>The key of the choice being copied, to mark it on screen.</summary>
    public string? Pending { get; private set; }

    public ImageTarget? PendingTarget { get; private set; }

    public event Action? Changed;

    /// <summary>Whether undoing now would take back the image applied to <paramref name="target"/>.</summary>
    public bool CanUndo(ImageTarget? target) =>
        _applied is { } applied && applied.Target == target && applied.State == session.State && applied.State.Version == applied.Version;

    public bool Undo(ImageTarget? target) => CanUndo(target) && session.State!.Undo();

    /// <summary>The key of the choice just applied to <paramref name="target"/>, while it is still the last edit.</summary>
    public string? AppliedKey(ImageTarget? target) => CanUndo(target) ? _applied!.Key : null;

    /// <summary>Why the last choice for <paramref name="target"/> did not arrive.</summary>
    public string? ErrorFor(ImageTarget? target) => _error is { } error && error.Target == target ? error.Message : null;

    public void DismissError()
    {
        _error = null;
        Changed?.Invoke();
    }

    /// <summary>Tries again the choice for <paramref name="target"/> that did not arrive.</summary>
    public Task RetryAsync(ImageTarget? target) =>
        _error is { } error && error.Target == target ? error.Retry() : Task.CompletedTask;

    /// <summary>Drops the choice on its way, if any.</summary>
    public void Cancel()
    {
        var old = _current;
        _current = null;
        Pending = null;
        PendingTarget = null;
        old?.Cancel();
        if (old is not null) Changed?.Invoke();
    }

    /// <param name="preload">Lets the browser read the new image before the control shows it, so it is never blank.</param>
    public async Task PickAsync(
        ImageTarget target, string key, Func<CancellationToken, Task<PickedImage>> load, Func<string, Task>? preload = null)
    {
        if (session.State is not { } state || Pending == key && PendingTarget == target) return;
        Cancel();
        using var request = new CancellationTokenSource();
        var ct = request.Token;
        _current = request;
        Pending = key;
        PendingTarget = target;
        _error = null;
        var before = target.Read(state.Profile);
        var layout = state.Layout;
        void CheckTarget()
        {
            // A place is told by coordinate and index, so anything moved around means it may now hold something else.
            if (!target.IsOpenIn(state) || state.Layout != layout) Cancel();
        }

        state.Changed += CheckTarget;
        session.Loading += Cancel;
        Changed?.Invoke();
        try
        {
            var picked = await load(ct);
            ct.ThrowIfCancellationRequested();
            var (file, error) = (picked.ProfileFile, picked.Error);
            if (file is null && error is null)
            {
                (file, error) = await session.UploadIconAsync(picked.FileName!, picked.Data!, ct);
            }

            if (file is not null && preload is not null && file != before?.File) await preload(file);
            ct.ThrowIfCancellationRequested();
            if (file is null)
            {
                // Not offered for another place: keys moved around or another draft would get the image.
                _error = (target, error ?? "No se pudo copiar la imagen al perfil.",
                    () => session.State == state && state.Layout == layout ? PickAsync(target, key, load, preload) : Task.CompletedTask);
                return;
            }

            // Undo, «Quitar imagen» or a paste changed the image meanwhile: that was the latest choice.
            var now = target.Read(state.Profile);
            if (!target.Exists(state.Profile) || now?.File != before?.File || now?.GiphyId != before?.GiphyId) return;
            state.Changed -= CheckTarget;
            if (state.Apply(p => target.Write(p, ProfileOps.TidyIcon((target.Read(p) ?? new IconSpec()) with { GiphyId = null, File = file }))))
            {
                _applied = new AppliedImage(target, state, state.Version, key);
            }
        }
        catch (Exception) when (ct.IsCancellationRequested)
        {
            // A dropped choice may fail in any way; nobody is waiting for it.
        }
        finally
        {
            state.Changed -= CheckTarget;
            session.Loading -= Cancel;
            if (_current == request)
            {
                _current = null;
                Pending = null;
                PendingTarget = null;
                Changed?.Invoke();
            }
        }
    }
}
