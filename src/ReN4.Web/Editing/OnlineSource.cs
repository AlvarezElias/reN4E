using ReN4.Web.Api;

namespace ReN4.Web.Editing;

/// <summary>What a section of the picker shows for one source on the internet.</summary>
public enum OnlineState
{
    /// <summary>Nothing was asked of it: there is no section.</summary>
    Idle,
    Searching,
    Results,
    Empty,
    Failed,

    /// <summary>Turned off or without its key: nothing was sent.</summary>
    Off,

    /// <summary>The text is longer than the source takes: nothing was sent.</summary>
    TooLong,
}

/// <summary>One source of images on the internet. Only the answer to the latest search counts, whatever the other sources do.</summary>
public sealed class OnlineSource<T>(int maxLength, Func<string, CancellationToken, Task<ApiResult<IReadOnlyList<T>>>> fetch)
{
    /// <summary>Two rows of the grid: what is shown first, and what each «Ver más» adds.</summary>
    public const int Batch = 8;

    private IReadOnlyList<T> _items = [];
    private int _visible = Batch;
    private CancellationTokenSource? _current;

    public int MaxLength => maxLength;

    public OnlineState State { get; private set; }

    /// <summary>The last text asked of this source, whether or not it went out.</summary>
    public string? Term { get; private set; }

    /// <summary><see cref="Term"/> was sent to the source.</summary>
    public bool Sent { get; private set; }

    /// <summary>What the host said about a failure.</summary>
    public string? Detail { get; private set; }

    public IReadOnlyList<T> Shown => _items.Count <= _visible ? _items : [.. _items.Take(_visible)];

    public bool HasMore => _items.Count > _visible;

    public event Action? Changed;

    public async Task SearchAsync(string term)
    {
        Start(term);
        if (term.Length > maxLength)
        {
            State = OnlineState.TooLong;
            Changed?.Invoke();
            return;
        }

        using var request = new CancellationTokenSource();
        var ct = request.Token;
        _current = request;
        Sent = true;
        State = OnlineState.Searching;
        Changed?.Invoke();
        try
        {
            var result = await fetch(term, ct);
            if (ct.IsCancellationRequested) return;
            if (result.IsOk)
            {
                _items = result.Value!;
                State = _items.Count > 0 ? OnlineState.Results : OnlineState.Empty;
            }
            else
            {
                Detail = result.Message;
                State = OnlineState.Failed;
            }

            Changed?.Invoke();
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
        }
        finally
        {
            if (_current == request) _current = null;
        }
    }

    /// <summary>Says why <paramref name="term"/> was not sent.</summary>
    public void Refuse(string term, OnlineState state, string? detail = null)
    {
        Start(term);
        State = state;
        Detail = detail;
        Changed?.Invoke();
    }

    public void More()
    {
        if (!HasMore) return;
        _visible += Batch;
        Changed?.Invoke();
    }

    /// <summary>Drops the search on its way and what it had found.</summary>
    public void Reset()
    {
        var had = State != OnlineState.Idle;
        Start(null);
        State = OnlineState.Idle;
        if (had) Changed?.Invoke();
    }

    public void Cancel()
    {
        var old = _current;
        _current = null;
        old?.Cancel();
    }

    private void Start(string? term)
    {
        Cancel();
        Term = term;
        Sent = false;
        Detail = null;
        _items = [];
        _visible = Batch;
    }
}
