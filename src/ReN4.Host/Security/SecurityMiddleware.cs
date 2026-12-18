using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.Logging;
using ReN4.Host.Api;

namespace ReN4.Host.Security;

/// <summary>
/// The local API can run commands, so every request goes through this first: it must be addressed to
/// loopback (against DNS rebinding), come from our own origin, carry a session cookie and, if it changes
/// anything, the CSRF token. See docs/api-local.md.
/// </summary>
internal static class SecurityMiddleware
{
    public const string SessionCookie = "ren4_session";
    public const string CsrfHeader = "X-ReN4-CSRF";
    public const string SessionItem = "ren4.session";

    /// <summary>The login code endpoint is authenticated by the host secret instead of a cookie.</summary>
    private const string CodePath = "/auth/code";

    public static void Use(WebApplication app, HostServices services)
    {
        app.Use(async (context, next) =>
        {
            AddHeaders(context, services.Port);
            try
            {
                if (await CheckAsync(context, services).ConfigureAwait(false))
                {
                    await next(context).ConfigureAwait(false);
                }
            }
            catch (BadHttpRequestException e) when (!context.Response.HasStarted)
            {
                await ApiHelpers.ErrorAsync(context, e.StatusCode, "La solicitud no es válida.").ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
            {
            }
            catch (Exception e) when (!context.Response.HasStarted)
            {
                context.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("ReN4.Host").LogError(e, "Error al atender {Path}", context.Request.Path.Value);
                await ApiHelpers.ErrorAsync(context, StatusCodes.Status500InternalServerError, "Ocurrió un error interno. Revisa los registros de ren4.").ConfigureAwait(false);
            }
        });
    }

    /// <summary>Returns false after writing the rejection.</summary>
    private static async Task<bool> CheckAsync(HttpContext context, HostServices services)
    {
        var port = services.Port;
        var request = context.Request;

        if (!IsAllowedHost(request.Host.Value, port))
        {
            await ApiHelpers.ErrorAsync(context, StatusCodes.Status421MisdirectedRequest,
                "Solo se atiende a 127.0.0.1 y localhost en el puerto de ren4.").ConfigureAwait(false);
            return false;
        }

        var origins = request.Headers.Origin;
        var hasOrigin = origins.Count > 0;
        if (hasOrigin && (origins.Count > 1 || !IsAllowedOrigin(origins[0], port)))
        {
            await ApiHelpers.ErrorAsync(context, StatusCodes.Status403Forbidden, "El origen de la solicitud no está permitido.").ConfigureAwait(false);
            return false;
        }

        var path = request.Path;
        var isCodeRequest = path.Equals(CodePath, StringComparison.Ordinal);
        var changesData = !(HttpMethods.IsGet(request.Method) || HttpMethods.IsHead(request.Method));
        var isUpgrade = string.Equals(request.Headers.Upgrade, "websocket", StringComparison.OrdinalIgnoreCase);

        // Browsers always send Origin on writes and WebSockets; the CLI has none and proves itself with the secret.
        if (!hasOrigin && (changesData || isUpgrade) && !isCodeRequest)
        {
            await ApiHelpers.ErrorAsync(context, StatusCodes.Status403Forbidden, "Falta el encabezado Origin.").ConfigureAwait(false);
            return false;
        }

        if (path.StartsWithSegments("/api"))
        {
            var session = services.Auth.FindSession(request.Cookies[SessionCookie]);
            if (session is null)
            {
                await ApiHelpers.ErrorAsync(context, StatusCodes.Status401Unauthorized,
                    "No hay una sesión iniciada. Ejecuta \"ren4 open\" para abrir el editor.").ConfigureAwait(false);
                return false;
            }

            if (changesData && !AuthService.CsrfMatches(session, request.Headers[CsrfHeader].ToString()))
            {
                await ApiHelpers.ErrorAsync(context, StatusCodes.Status403Forbidden,
                    "Falta el token CSRF o no coincide. Vuelve a cargar el editor.").ConfigureAwait(false);
                return false;
            }

            context.Items[SessionItem] = session;
        }

        var feature = context.Features.Get<IHttpMaxRequestBodySizeFeature>();
        if (feature is { IsReadOnly: false })
        {
            feature.MaxRequestBodySize = BodyLimit(context, services.Options);
        }

        return true;
    }

    private static long BodyLimit(HttpContext context, HostOptions options)
    {
        var path = context.Request.Path;
        if (path.StartsWithSegments("/api/import/json"))
        {
            return JsonImports.BodyLimit(options);
        }

        if (path.StartsWithSegments("/api/import/ren4"))
        {
            return options.MaxPackageBytes;
        }

        if (!path.StartsWithSegments("/api/profiles"))
        {
            return ApiHelpers.SmallBodyBytes;
        }

        return HttpMethods.IsPut(context.Request.Method) && path.Value!.Contains("/assets/", StringComparison.Ordinal)
            ? options.MaxAssetBytes
            : options.MaxProfileBytes;
    }

    private static bool IsAllowedHost(string? host, int port) =>
        string.Equals(host, $"127.0.0.1:{port}", StringComparison.OrdinalIgnoreCase)
        || string.Equals(host, $"localhost:{port}", StringComparison.OrdinalIgnoreCase);

    private static bool IsAllowedOrigin(string? origin, int port) =>
        string.Equals(origin, $"http://127.0.0.1:{port}", StringComparison.OrdinalIgnoreCase)
        || string.Equals(origin, $"http://localhost:{port}", StringComparison.OrdinalIgnoreCase);

    private static void AddHeaders(HttpContext context, int port)
    {
        context.Response.OnStarting(() =>
        {
            var headers = context.Response.Headers;
            headers["X-Content-Type-Options"] = "nosniff";
            headers["Referrer-Policy"] = "no-referrer";
            headers["X-Frame-Options"] = "DENY";
            headers["Content-Security-Policy"] =
                "default-src 'self'; script-src 'self' 'wasm-unsafe-eval'; style-src 'self'; " +
                $"img-src 'self' data: blob: https://media.giphy.com https://media0.giphy.com https://media1.giphy.com https://media2.giphy.com https://media3.giphy.com https://media4.giphy.com; connect-src 'self' ws://127.0.0.1:{port} ws://localhost:{port}; " +
                "object-src 'none'; base-uri 'self'; frame-ancestors 'none'; form-action 'self'";
            if (context.Request.Path.StartsWithSegments("/api") || context.Request.Path.StartsWithSegments("/auth"))
            {
                headers["Cache-Control"] = "no-store";
            }
            else
            {
                // The editor's files are not fingerprinted: always revalidate so an update is picked up.
                headers["Cache-Control"] = "no-cache";
            }

            return Task.CompletedTask;
        });
    }
}
