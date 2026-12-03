using System.Net.WebSockets;
using System.Text.Json;
using ReN4.Core.Runtime;

namespace ReN4.Web.Live;

/// <summary>
/// Keeps the <c>/api/events</c> WebSocket open and feeds <see cref="LiveState"/>. If the socket drops (ren4 restarted,
/// the Mac slept) it reconnects with a growing pause, so the editor recovers without a reload.
/// </summary>
public sealed class LiveConnection(Uri eventsUri, LiveState state) : IAsyncDisposable
{
    private static readonly TimeSpan[] Pauses = [TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(10)];
    private const int MaxMessageBytes = 256 * 1024;

    private CancellationTokenSource? _stop;
    private Task? _loop;

    public static Uri EventsUri(Uri baseUri)
    {
        var builder = new UriBuilder(baseUri) { Scheme = baseUri.Scheme == "https" ? "wss" : "ws", Path = "/api/events", Query = "" };
        return builder.Uri;
    }

    public void Start()
    {
        if (_loop is not null) return;
        _stop = new CancellationTokenSource();
        _loop = RunAsync(_stop.Token);
    }

    private async Task RunAsync(CancellationToken ct)
    {
        var attempt = 0;
        while (!ct.IsCancellationRequested)
        {
            try
            {
                using var socket = new ClientWebSocket();
                await socket.ConnectAsync(eventsUri, ct).ConfigureAwait(false);
                state.SetConnected(true);
                attempt = 0;
                await ReceiveAsync(socket, ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                break;
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                // Whatever the browser or the network throws, the loop must survive: it falls through to the pause below.
                Console.Error.WriteLine($"Evento en vivo: {e.GetType().Name}: {e.Message}");
            }

            state.SetConnected(false);
            try
            {
                await Task.Delay(Pauses[Math.Min(attempt++, Pauses.Length - 1)], ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    private async Task ReceiveAsync(ClientWebSocket socket, CancellationToken ct)
    {
        var buffer = new byte[16 * 1024];
        using var message = new MemoryStream();
        while (socket.State == WebSocketState.Open && !ct.IsCancellationRequested)
        {
            var received = await socket.ReceiveAsync(buffer, ct).ConfigureAwait(false);
            if (received.MessageType == WebSocketMessageType.Close) return;
            if (message.Length + received.Count > MaxMessageBytes)
            {
                message.SetLength(0);
                continue;
            }

            message.Write(buffer, 0, received.Count);
            if (!received.EndOfMessage) continue;

            var bytes = message.ToArray();
            message.SetLength(0);
            if (received.MessageType != WebSocketMessageType.Text) continue;
            try
            {
                if (JsonSerializer.Deserialize(bytes, RuntimeJsonContext.Default.RuntimeEvent) is { } runtimeEvent)
                {
                    state.Apply(runtimeEvent);
                }
            }
            catch (JsonException)
            {
                // An event this version does not know is skipped, not fatal.
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_stop is null) return;
        await _stop.CancelAsync().ConfigureAwait(false);
        if (_loop is not null)
        {
            try
            {
                await _loop.ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
            }
        }

        _stop.Dispose();
    }
}
