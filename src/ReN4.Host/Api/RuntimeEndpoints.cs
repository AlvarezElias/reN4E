using System.Net.WebSockets;
using System.Text.Json;
using System.Threading.Channels;
using ReN4.Core.Runtime;
using ReN4.Core.Validation;
using ReN4.Host.Profiles;

namespace ReN4.Host.Api;

/// <summary>Status, users, runtime commands and the live event socket.</summary>
internal static class RuntimeEndpoints
{
    private const int MaxSockets = 16;
    private static int _sockets;

    public static void Map(IEndpointRouteBuilder app, HostServices services, IHostApplicationLifetime lifetime)
    {
        app.MapGet("/api/status", async (HttpContext context) =>
            await ApiHelpers.WriteJsonAsync(context, StatusCodes.Status200OK, services.Runtime.GetStatus(), HostJsonContext.Default.RuntimeStatus).ConfigureAwait(false));

        app.MapGet("/api/users", async (HttpContext context) =>
        {
            IReadOnlyList<UserItem> users = services.Database.Users.List()
                .Select(u => new UserItem(u.Id, u.DisplayName, u.Id == services.Workspace.Current.UserId, u.CreatedAt, u.LastUsedAt))
                .ToList();
            await ApiHelpers.WriteJsonAsync(context, StatusCodes.Status200OK, users, HostJsonContext.Default.IReadOnlyListUserItem).ConfigureAwait(false);
        });

        app.MapPut("/api/users/active", async (HttpContext context) =>
        {
            if (await ApiHelpers.ReadJsonAsync(context, HostJsonContext.Default.SetActiveUserRequest).ConfigureAwait(false) is not { } request)
            {
                return;
            }

            if (string.IsNullOrEmpty(request.Id) || !services.Database.Users.Exists(request.Id))
            {
                await ApiHelpers.ErrorAsync(context, StatusCodes.Status404NotFound, $"No existe el usuario \"{request.Id}\".").ConfigureAwait(false);
                return;
            }

            var result = await services.Runtime.SwitchUserAsync(request.Id, context.RequestAborted).ConfigureAwait(false);
            if (result.Ok)
            {
                services.Database.AppState.SetActiveUserId(request.Id);
                services.Database.Users.MarkUsed(request.Id);
                services.Workspace.Switch(request.Id);
            }

            await Command(context, result).ConfigureAwait(false);
        });

        app.MapPost("/api/profiles/{id}/activate", async (HttpContext context) =>
        {
            var id = ApiHelpers.RouteValue(context, "id")!;
            if (!ProfileValidator.IsValidId(id))
            {
                await ApiHelpers.ErrorAsync(context, StatusCodes.Status404NotFound, $"No existe el perfil \"{id}\".").ConfigureAwait(false);
                return;
            }

            var request = context.Request.ContentLength is 0 or null
                ? new ActivateRequest(null)
                : await ApiHelpers.ReadJsonAsync(context, HostJsonContext.Default.ActivateRequest).ConfigureAwait(false);
            if (request is null)
            {
                return;
            }

            await Command(context, await services.Runtime.ActivateProfileAsync(id, request.PageId, context.RequestAborted).ConfigureAwait(false)).ConfigureAwait(false);
        });

        app.MapPut("/api/device/brightness", async (HttpContext context) =>
        {
            if (await ApiHelpers.ReadJsonAsync(context, HostJsonContext.Default.BrightnessRequest).ConfigureAwait(false) is not { } request)
            {
                return;
            }

            if (request.Value is not { } value || value is < 0 or > 100)
            {
                await ApiHelpers.ErrorAsync(context, StatusCodes.Status422UnprocessableEntity,
                    "El brillo debe ser un número entre 0 y 100.").ConfigureAwait(false);
                return;
            }

            await Command(context, await services.Runtime.SetBrightnessAsync(value, context.RequestAborted).ConfigureAwait(false)).ConfigureAwait(false);
        });

        app.MapPost("/api/profiles/{id}/test-action", async (HttpContext context) =>
        {
            var id = ApiHelpers.RouteValue(context, "id")!;
            if (await ApiHelpers.ReadJsonAsync(context, HostJsonContext.Default.TestActionRequest).ConfigureAwait(false) is not { } request)
            {
                return;
            }

            if (!ProfileValidator.IsValidId(id) || request.Pointer is not { Length: > 0 and <= 300 } pointer || pointer[0] != '/')
            {
                await ApiHelpers.ErrorAsync(context, StatusCodes.Status400BadRequest,
                    "Indica el perfil y la ruta (JSON Pointer) de la acción, por ejemplo /pages/0/keys/1,1/onPress.").ConfigureAwait(false);
                return;
            }

            await Command(context, await services.Runtime.TestActionAsync(id, pointer, context.RequestAborted).ConfigureAwait(false)).ConfigureAwait(false);
        });

        app.Map("/api/events", async (HttpContext context) => await Events(context, services, lifetime).ConfigureAwait(false));

        app.Map("/api/{**rest}", (HttpContext context) =>
            ApiHelpers.ErrorAsync(context, StatusCodes.Status404NotFound, "No existe ese recurso de la API."));
    }

    /// <summary>A runtime command that could not run (for example, the device is not connected) is a 409.</summary>
    private static Task Command(HttpContext context, RuntimeCommandResult result) =>
        result.Ok
            ? ApiHelpers.WriteJsonAsync(context, StatusCodes.Status200OK, result, HostJsonContext.Default.RuntimeCommandResult)
            : ApiHelpers.ErrorAsync(context, StatusCodes.Status409Conflict, result.Message ?? "No se pudo completar el comando.");

    private static async Task Events(HttpContext context, HostServices services, IHostApplicationLifetime lifetime)
    {
        if (!context.WebSockets.IsWebSocketRequest)
        {
            await ApiHelpers.ErrorAsync(context, StatusCodes.Status400BadRequest, "Este recurso solo acepta conexiones WebSocket.").ConfigureAwait(false);
            return;
        }

        if (Interlocked.Increment(ref _sockets) > MaxSockets)
        {
            Interlocked.Decrement(ref _sockets);
            await ApiHelpers.ErrorAsync(context, StatusCodes.Status503ServiceUnavailable, "Hay demasiadas conexiones de eventos abiertas.").ConfigureAwait(false);
            return;
        }

        var runtime = services.Runtime;
        var queue = Channel.CreateBounded<RuntimeEvent>(new BoundedChannelOptions(256)
        {
            FullMode = BoundedChannelFullMode.DropOldest,
            SingleReader = true,
        });
        void OnEvent(RuntimeEvent e) => queue.Writer.TryWrite(e);

        using var socket = await context.WebSockets.AcceptWebSocketAsync().ConfigureAwait(false);
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(context.RequestAborted, lifetime.ApplicationStopping);
        // Cancelling a pending SendAsync aborts the socket, so the client's close only stops the wait for the
        // next event; a send already in flight finishes and the close handshake can still complete.
        using var clientClosed = CancellationTokenSource.CreateLinkedTokenSource(cancellation.Token);
        Task receiver = Task.CompletedTask;
        runtime.EventRaised += OnEvent;
        try
        {
            queue.Writer.TryWrite(new StatusChangedEvent { At = services.Clock.GetUtcNow(), Status = runtime.GetStatus() });
            receiver = DrainIncomingAsync(socket, cancellation.Token, clientClosed);
            await foreach (var e in queue.Reader.ReadAllAsync(clientClosed.Token).ConfigureAwait(false))
            {
                var json = JsonSerializer.SerializeToUtf8Bytes(e, RuntimeJsonContext.Default.RuntimeEvent);
                await socket.SendAsync(json, WebSocketMessageType.Text, endOfMessage: true, cancellation.Token).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (WebSocketException)
        {
        }
        finally
        {
            runtime.EventRaised -= OnEvent;
            queue.Writer.TryComplete();
            await cancellation.CancelAsync().ConfigureAwait(false);
            await receiver.ConfigureAwait(false);
            Interlocked.Decrement(ref _sockets);
            if (socket.State is WebSocketState.Open or WebSocketState.CloseReceived)
            {
                try
                {
                    await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "ren4", CancellationToken.None).ConfigureAwait(false);
                }
                catch (WebSocketException)
                {
                }
            }
        }
    }

    /// <summary>Clients send nothing we act on; this only notices when they close or vanish, then stops the sender.</summary>
    private static async Task DrainIncomingAsync(WebSocket socket, CancellationToken cancellationToken, CancellationTokenSource clientClosed)
    {
        var buffer = new byte[256];
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                var received = await socket.ReceiveAsync(buffer, cancellationToken).ConfigureAwait(false);
                if (received.MessageType == WebSocketMessageType.Close) break;
            }
        }
        catch (Exception e) when (e is OperationCanceledException or WebSocketException)
        {
        }

        await clientClosed.CancelAsync().ConfigureAwait(false);
    }
}
