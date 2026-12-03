namespace ReN4.Platform.MacOS;

public sealed record FrontmostAppChange(string? Previous, string Current);

public interface IFrontmostApp
{
    /// <summary>Bundle id of the app in front, as of the last poll. Null until the first successful read.</summary>
    string? Current { get; }

    /// <summary>Raised from a background thread when the app in front changes. Not raised for the first read.</summary>
    event EventHandler<FrontmostAppChange>? Changed;
}

/// <summary>
/// Watches the app in front by polling every 500 ms. It needs no AppKit application and no main run loop, so it works
/// in a plain console or background process. A poll that fails or cannot tell keeps the last known app.
/// </summary>
public sealed class FrontmostApp : IFrontmostApp, IAsyncDisposable
{
    public static readonly TimeSpan DefaultInterval = TimeSpan.FromMilliseconds(500);

    private readonly IFrontmostAppSource _source;
    private readonly TimeSpan _interval;
    private readonly Lock _gate = new();
    private CancellationTokenSource? _cancellation;
    private Task? _loop;
    private string? _current;

    public FrontmostApp(IFrontmostAppSource? source = null, TimeSpan? interval = null)
    {
        _source = source ?? new LsAppInfoSource();
        _interval = interval ?? DefaultInterval;
        if (_interval <= TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(interval), "The polling interval must be positive.");
    }

    public event EventHandler<FrontmostAppChange>? Changed;

    public string? Current
    {
        get
        {
            lock (_gate)
                return _current;
        }
    }

    /// <summary>Reads the app in front right now, without waiting for the next poll.</summary>
    public async Task<string?> GetCurrentAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            return await _source.GetBundleIdAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            return null;
        }
    }

    /// <summary>Takes the first reading (so <see cref="Current"/> is set when this returns) and starts polling.</summary>
    public async Task StartAsync(CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            if (_loop is not null)
                return;
            _cancellation = new CancellationTokenSource();
            _loop = Task.CompletedTask;
        }

        var token = _cancellation!.Token;
        await PollAsync(raise: false, token).ConfigureAwait(false);
        lock (_gate)
            _loop = Task.Run(() => LoopAsync(token), CancellationToken.None);
    }

    public async Task StopAsync()
    {
        Task? loop;
        CancellationTokenSource? cancellation;
        lock (_gate)
        {
            loop = _loop;
            cancellation = _cancellation;
            _loop = null;
            _cancellation = null;
        }

        if (cancellation is null)
            return;
        await cancellation.CancelAsync().ConfigureAwait(false);
        if (loop is not null)
            await loop.ConfigureAwait(false);
        cancellation.Dispose();
    }

    public async ValueTask DisposeAsync() => await StopAsync().ConfigureAwait(false);

    private async Task LoopAsync(CancellationToken token)
    {
        using var timer = new PeriodicTimer(_interval);
        try
        {
            while (await timer.WaitForNextTickAsync(token).ConfigureAwait(false))
                await PollAsync(raise: true, token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // Stopped.
        }
    }

    private async Task PollAsync(bool raise, CancellationToken token)
    {
        string? bundleId;
        try
        {
            bundleId = await _source.GetBundleIdAsync(token).ConfigureAwait(false);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            return;
        }

        if (string.IsNullOrEmpty(bundleId))
            return;

        string? previous;
        lock (_gate)
        {
            previous = _current;
            if (previous == bundleId)
                return;
            _current = bundleId;
        }

        if (raise && previous is not null)
            Raise(new FrontmostAppChange(previous, bundleId));
    }

    private void Raise(FrontmostAppChange change)
    {
        var handlers = Changed;
        if (handlers is null)
            return;

        // One subscriber that throws must not stop the polling or the other subscribers.
        foreach (var handler in handlers.GetInvocationList().Cast<EventHandler<FrontmostAppChange>>())
        {
            try
            {
                handler(this, change);
            }
            catch (Exception)
            {
                // Ignored on purpose.
            }
        }
    }
}
