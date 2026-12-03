using System.Threading.Channels;
using ReN4.Core.Runtime;

namespace ReN4.Engine.Infrastructure;

/// <summary>
/// Delivers runtime events in order on its own task. The HID callback only enqueues, so a slow or stuck
/// subscriber can never block reading the deck.
/// </summary>
internal sealed class EventPump
{
    private readonly Channel<RuntimeEvent> _channel = Channel.CreateUnbounded<RuntimeEvent>(
        new UnboundedChannelOptions { SingleReader = true, AllowSynchronousContinuations = false });
    private readonly TaskTracker _tracker;
    private readonly Action<string> _log;
    private readonly Task _reader;

    public EventPump(TaskTracker tracker, Action<string> log)
    {
        _tracker = tracker;
        _log = log;
        _reader = Task.Run(ReadAsync);
    }

    /// <summary>Handlers run on the pump's task; one that throws is skipped.</summary>
    public event Action<RuntimeEvent>? Raised;

    public void Enqueue(RuntimeEvent runtimeEvent)
    {
        _tracker.Begin();
        if (!_channel.Writer.TryWrite(runtimeEvent))
        {
            _tracker.End();
        }
    }

    /// <summary>Stops accepting events and waits for the queued ones to be delivered.</summary>
    public async Task CompleteAsync(TimeSpan timeout)
    {
        _channel.Writer.TryComplete();
        await Task.WhenAny(_reader, Task.Delay(timeout)).ConfigureAwait(false);
    }

    private async Task ReadAsync()
    {
        await foreach (var runtimeEvent in _channel.Reader.ReadAllAsync().ConfigureAwait(false))
        {
            try
            {
                var handlers = Raised;
                if (handlers is not null)
                {
                    foreach (var handler in handlers.GetInvocationList().Cast<Action<RuntimeEvent>>())
                    {
                        try
                        {
                            handler(runtimeEvent);
                        }
                        catch (Exception e)
                        {
                            _log($"Un suscriptor de eventos falló: {e.GetType().Name}.");
                        }
                    }
                }
            }
            finally
            {
                _tracker.End();
            }
        }
    }
}
