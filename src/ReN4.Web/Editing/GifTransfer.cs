using ReN4.Web.Api;

namespace ReN4.Web.Editing;

/// <summary>One selection at a time, including the upload. Only the current draft can receive its result.</summary>
public sealed class GifTransfer(ProfileSession session, ApiClient api) : IDisposable
{
    private CancellationTokenSource? _current;
    private bool _disposed;

    public void Cancel()
    {
        var old = _current;
        _current = null;
        old?.Cancel();
    }

    public async Task RunAsync(string id, Action uploading, Func<string, Task> apply, Action<string> failed)
    {
        if (_disposed || session.State is not { } state) return;
        Cancel();
        using var request = new CancellationTokenSource();
        _current = request;
        var profile = state.Profile;
        var selected = state.Selected;
        var page = state.PageIndex;
        var ct = request.Token;
        void CheckDraft()
        {
            if (!ReferenceEquals(profile, state.Profile) || state.Selected != selected || state.PageIndex != page)
                request.Cancel();
        }

        state.Changed += CheckDraft;
        session.Loading += request.Cancel;
        try
        {
            var download = await api.DownloadGiphyAsync(id, ct);
            ct.ThrowIfCancellationRequested();
            if (!download.IsOk)
            {
                failed(download.Message ?? "No se pudo descargar el GIF.");
                return;
            }

            uploading();
            var (path, error) = await session.UploadIconAsync($"giphy-{id}.gif", download.Value!, ct);
            ct.ThrowIfCancellationRequested();
            if (path is null) failed(error ?? "No se pudo copiar el GIF al perfil.");
            else
            {
                state.Changed -= CheckDraft;
                await apply(path);
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        finally
        {
            state.Changed -= CheckDraft;
            session.Loading -= request.Cancel;
            if (_current == request) _current = null;
        }
    }

    public void Dispose()
    {
        _disposed = true;
        Cancel();
    }
}
