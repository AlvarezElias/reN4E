using ReN4.Web.Api;

namespace ReN4.Web.Editing;

/// <summary>
/// The search over the installed packs, as the picker shows it. Only the answer to the latest criteria counts. It talks
/// to the local host and to nothing else.
/// </summary>
public sealed class PackSearch(ApiClient api, TimeSpan? pause = null)
{
    public const int PageSize = 24;

    private readonly TimeSpan _pause = pause ?? TimeSpan.FromMilliseconds(200);
    private readonly List<FoundImage> _items = [];
    private CancellationTokenSource? _current;
    private int _read;
    private bool _waiting;

    public string Query { get; private set; } = "";

    public ImageFilter Filter { get; private set; }

    /// <summary>Null searches every pack.</summary>
    public string? PackId { get; private set; }

    public IReadOnlyList<FoundImage> Items => _items;

    public int Total { get; private set; }

    public bool Loading { get; private set; }

    public bool HasMore => _read < Total;

    /// <summary>Counts the changes of <see cref="Items"/>, so a view can tell one set of results from the next.</summary>
    public int Version { get; private set; }

    /// <summary>The results answer the current criteria.</summary>
    public bool Loaded { get; private set; }

    public string? Error { get; private set; }

    public event Action? Changed;

    /// <summary>Waits for a pause in the typing. The results on screen stay until the new ones arrive.</summary>
    public Task TypeAsync(string query)
    {
        Query = query;
        return LoadAsync(reset: true, _pause);
    }

    public Task SetFilterAsync(ImageFilter filter)
    {
        if (filter == Filter) return Task.CompletedTask;
        Filter = filter;
        Clear();
        return RefreshAsync();
    }

    public Task SetPackAsync(string? id)
    {
        if (id == PackId) return Task.CompletedTask;
        PackId = id;
        Clear();
        return RefreshAsync();
    }

    public Task RefreshAsync() => LoadAsync(reset: true, TimeSpan.Zero);

    /// <summary>Searches without the pause, for a text that was not typed letter by letter.</summary>
    public Task SubmitAsync(string query)
    {
        Query = query;
        return RefreshAsync();
    }

    /// <summary>Searches at once what is still waiting for a pause in the typing.</summary>
    public Task FlushAsync() => _waiting ? RefreshAsync() : Task.CompletedTask;

    public Task MoreAsync() => Loading || !HasMore ? Task.CompletedTask : LoadAsync(reset: false, TimeSpan.Zero);

    public void Cancel()
    {
        var old = _current;
        _current = null;
        old?.Cancel();
        Loading = false;
        _waiting = false;
    }

    private void Clear()
    {
        _items.Clear();
        Total = 0;
        _read = 0;
        Version++;
    }

    private async Task LoadAsync(bool reset, TimeSpan pause)
    {
        Cancel();
        using var request = new CancellationTokenSource();
        var ct = request.Token;
        _current = request;
        Loading = true;
        Error = null;
        if (reset) Loaded = false;
        _waiting = pause > TimeSpan.Zero;
        Changed?.Invoke();
        try
        {
            if (pause > TimeSpan.Zero) await Task.Delay(pause, ct);
            _waiting = false;
            var result = await api.SearchImagesAsync(
                Query.Trim(), ImageText.Alternative(Query), Filter, PackId, reset ? 0 : _read, PageSize, ct);
            if (ct.IsCancellationRequested) return;
            if (reset) Clear();
            if (result.IsOk)
            {
                // A pack may have grown since the page before, so an image already listed can come again.
                var listed = _items.Select(i => (i.PackId, i.Path)).ToHashSet();
                _items.AddRange(result.Value!.Items.Where(i => !listed.Contains((i.PackId, i.Path))));
                _read += result.Value.Items.Count;
                Total = result.Value.Total;
                Loaded = true;
                Version++;
            }
            else
            {
                Error = result.Message ?? "No se pudieron leer los packs.";
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
        }
        finally
        {
            if (_current == request)
            {
                _current = null;
                Loading = false;
                Changed?.Invoke();
            }
        }
    }
}
