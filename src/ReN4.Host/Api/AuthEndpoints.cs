using ReN4.Host.Security;

namespace ReN4.Host.Api;

internal static class AuthEndpoints
{
    public static void Map(IEndpointRouteBuilder app, HostServices services)
    {
        var auth = services.Auth;

        // Called by `ren4 open` with the secret from run/host.json. Returns a code good for one login.
        app.MapPost("/auth/code", async (HttpContext context) =>
        {
            if (await ApiHelpers.ReadJsonAsync(context, HostJsonContext.Default.AuthCodeRequest).ConfigureAwait(false) is not { } request)
            {
                return;
            }

            if (!auth.VerifySecret(request.Secret))
            {
                await ApiHelpers.ErrorAsync(context, StatusCodes.Status401Unauthorized, "El secreto no es válido.").ConfigureAwait(false);
                return;
            }

            if (auth.IssueCode() is not { } code)
            {
                await ApiHelpers.ErrorAsync(context, StatusCodes.Status429TooManyRequests, "Hay demasiados códigos pendientes. Espera un minuto.").ConfigureAwait(false);
                return;
            }

            await ApiHelpers.WriteJsonAsync(context, StatusCodes.Status200OK,
                new AuthCodeResponse(code, AuthService.CodeLifetimeSeconds), HostJsonContext.Default.AuthCodeResponse).ConfigureAwait(false);
        });

        // The browser lands here once, with the code in the URL; the cookie replaces it and we redirect away.
        app.MapGet("/auth", async (HttpContext context) =>
        {
            if (auth.Redeem(context.Request.Query["code"]) is not { } session)
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                context.Response.ContentType = "text/html; charset=utf-8";
                await context.Response.WriteAsync(
                    "<!doctype html><meta charset=\"utf-8\"><title>reN4</title>" +
                    "<p>El código no es válido, ya se usó o venció. Ejecuta <code>ren4 open</code> para obtener otro.</p>",
                    context.RequestAborted).ConfigureAwait(false);
                return;
            }

            context.Response.Cookies.Append(SecurityMiddleware.SessionCookie, session.Id, new CookieOptions
            {
                HttpOnly = true,
                SameSite = SameSiteMode.Strict,
                Path = "/",
                IsEssential = true,
                MaxAge = AuthService.SessionLifetime,
            });
            context.Response.Redirect("/");
        });

        app.MapGet("/api/session", async (HttpContext context) =>
        {
            var session = (Session)context.Items[SecurityMiddleware.SessionItem]!;
            var user = services.Workspace.Current.User.User;
            await ApiHelpers.WriteJsonAsync(context, StatusCodes.Status200OK,
                new SessionResponse(user.Id, user.DisplayName, session.CsrfToken, services.Port, Version),
                HostJsonContext.Default.SessionResponse).ConfigureAwait(false);
        });

        // The CLI opens a session per command and closes it here, so short-lived sessions never push the editor's out.
        app.MapDelete("/api/session", (HttpContext context) =>
        {
            var session = (Session)context.Items[SecurityMiddleware.SessionItem]!;
            auth.EndSession(session.Id);
            context.Response.Cookies.Delete(SecurityMiddleware.SessionCookie, new CookieOptions { Path = "/" });
            context.Response.StatusCode = StatusCodes.Status204NoContent;
            return Task.CompletedTask;
        });
    }

    public static string Version { get; } = typeof(AuthEndpoints).Assembly.GetName().Version?.ToString(3) ?? "0.0.0";
}
