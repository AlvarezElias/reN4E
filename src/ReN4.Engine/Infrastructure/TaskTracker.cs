namespace ReN4.Engine.Infrastructure;

/// <summary>
/// Counts background work so the engine can wait for it on shutdown (and tests can wait for idleness).
/// <see cref="Begin"/> runs synchronously, so work started from a timer callback is counted before the callback returns.
/// </summary>
internal sealed class TaskTracker
{
    private readonly Lock _gate = new();
    private int _pending;
    private TaskCompletionSource? _idle;

    public int Pending
    {
        get
        {
            lock (_gate)
            {
                return _pending;
            }
        }
    }

    public void Begin()
    {
        lock (_gate)
        {
            _pending++;
        }
    }

    public void End()
    {
        TaskCompletionSource? idle = null;
        lock (_gate)
        {
            if (--_pending == 0)
            {
                idle = _idle;
                _idle = null;
            }
        }

        idle?.TrySetResult();
    }

    /// <summary>Runs <paramref name="work"/> on the thread pool. Failures go to <paramref name="onError"/>, never up.</summary>
    public void Run(Func<Task> work, Action<Exception> onError)
    {
        Begin();
        _ = Task.Run(async () =>
        {
            try
            {
                await work().ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                // Shutting down.
            }
            catch (Exception e)
            {
                onError(e);
            }
            finally
            {
                End();
            }
        });
    }

    /// <summary>Completes when nothing is pending. Work that is waiting for a fake clock keeps it pending.</summary>
    public async Task WaitIdleAsync(CancellationToken cancellationToken = default)
    {
        while (true)
        {
            Task wait;
            lock (_gate)
            {
                if (_pending == 0)
                {
                    return;
                }

                _idle ??= new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                wait = _idle.Task;
            }

            await wait.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
    }
}
