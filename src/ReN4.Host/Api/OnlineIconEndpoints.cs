using System.Globalization;
using ReN4.Host.OnlineIcons;
using ReN4.Rendering;

namespace ReN4.Host.Api;

/// <summary>
/// Search and save icons from a public catalogue (Iconify). These endpoints
/// answer 403 while the user's <c>icons.online</c> preference is off.
/// </summary>
internal static class OnlineIconEndpoints
{
    public const string PreferenceKey = "icons.online";
    public const int DefaultLimit = 60;
    public const int MaxLimit = 200;
    public const int MaxPrefixes = 16;
    private const int SaveSize = 256;
    private const string Disabled = "La búsqueda de iconos en internet está desactivada.";

    public static void Map(IEndpointRouteBuilder app, HostServices services)
    {
        var handler = services.Options.OnlineIconsHandler ?? new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            UseCookies = false,
            ConnectTimeout = OnlineIconClient.DefaultTimeout,
        };
        var catalog = new OnlineIconCatalog(new OnlineIconClient(handler), services.Clock);

        bool Enabled() => services.Database.Preferences.GetBoolean(services.Workspace.Current.UserId, PreferenceKey) ?? true;

        async Task<bool> Allowed(HttpContext context)
        {
            if (Enabled())
            {
                return true;
            }

            await ApiHelpers.ErrorAsync(context, StatusCodes.Status403Forbidden, Disabled).ConfigureAwait(false);
            return false;
        }

        app.MapGet("/api/icons/online/settings", async context =>
            await ApiHelpers.WriteJsonAsync(context, StatusCodes.Status200OK, new OnlineSettings(Enabled()), HostJsonContext.Default.OnlineSettings).ConfigureAwait(false));

        app.MapPut("/api/icons/online/settings", async context =>
        {
            if (await ApiHelpers.ReadJsonAsync(context, HostJsonContext.Default.OnlineSettings).ConfigureAwait(false) is not { } settings)
            {
                return;
            }

            services.Database.Preferences.SetBoolean(services.Workspace.Current.UserId, PreferenceKey, settings.Enabled);
            await ApiHelpers.WriteJsonAsync(context, StatusCodes.Status200OK, settings, HostJsonContext.Default.OnlineSettings).ConfigureAwait(false);
        });

        app.MapGet("/api/icons/online/collections", async context =>
        {
            if (!await Allowed(context).ConfigureAwait(false))
            {
                return;
            }

            var result = await catalog.GetCollectionsAsync(context.RequestAborted).ConfigureAwait(false);
            if (result.Value is not { } collections)
            {
                await Fail(context, result.Failure, result.Error!).ConfigureAwait(false);
                return;
            }

            var response = new OnlineCollectionsResponse(collections.Select(c => new OnlineCollectionItem(
                c.Prefix, c.Name, new OnlineAuthor(c.AuthorName, c.AuthorUrl), new OnlineLicense(c.LicenseTitle, c.LicenseSpdx, c.LicenseUrl), c.Total)).ToList());
            await ApiHelpers.WriteJsonAsync(context, StatusCodes.Status200OK, response, HostJsonContext.Default.OnlineCollectionsResponse).ConfigureAwait(false);
        });

        app.MapGet("/api/icons/online/search", async context =>
        {
            if (!await Allowed(context).ConfigureAwait(false))
            {
                return;
            }

            var query = context.Request.Query["q"].ToString().Trim();
            if (query.Length is 0 or > 100)
            {
                await ApiHelpers.ErrorAsync(context, StatusCodes.Status400BadRequest, "Escribe qué icono buscas (hasta 100 caracteres).").ConfigureAwait(false);
                return;
            }

            var prefix = context.Request.Query["prefix"].ToString();
            if (prefix.Length > 0 && !OnlineIconClient.IsValidName(prefix))
            {
                await ApiHelpers.ErrorAsync(context, StatusCodes.Status400BadRequest, "El prefijo de la colección no es válido.").ConfigureAwait(false);
                return;
            }

            string[]? prefixes = null;
            if (context.Request.Query["prefixes"].ToString() is { Length: > 0 } list)
            {
                prefixes = list.Split(',');
                var problem = prefix.Length > 0 ? "Usa \"prefix\" o \"prefixes\", no los dos."
                    : prefixes.Length > MaxPrefixes ? $"Se pueden pedir hasta {MaxPrefixes} colecciones a la vez."
                    : prefixes.All(OnlineIconClient.IsValidName) ? null : "El prefijo de la colección no es válido.";
                if (problem is not null)
                {
                    await ApiHelpers.ErrorAsync(context, StatusCodes.Status400BadRequest, problem).ConfigureAwait(false);
                    return;
                }
            }

            var limit = DefaultLimit;
            if (context.Request.Query["limit"].ToString() is { Length: > 0 } text
                && (!int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out limit) || limit is < 1 or > MaxLimit))
            {
                await ApiHelpers.ErrorAsync(context, StatusCodes.Status400BadRequest, $"El parámetro \"limit\" debe ser un número entre 1 y {MaxLimit}.").ConfigureAwait(false);
                return;
            }

            var result = await catalog.SearchAsync(query, prefix.Length == 0 ? null : prefix, limit, context.RequestAborted, prefixes).ConfigureAwait(false);
            if (result.Value is not { } icons)
            {
                await Fail(context, result.Failure, result.Error!).ConfigureAwait(false);
                return;
            }

            var response = new OnlineSearchResponse(icons.Select(i => new OnlineIconItem(i.Collection.Prefix, i.Name, catalog.IsAnimated(i.Collection.Prefix, i.Name))).ToList());
            await ApiHelpers.WriteJsonAsync(context, StatusCodes.Status200OK, response, HostJsonContext.Default.OnlineSearchResponse).ConfigureAwait(false);
        });

        app.MapGet("/api/icons/online/preview/{prefix}/{file}", async context =>
        {
            if (!await Allowed(context).ConfigureAwait(false))
            {
                return;
            }

            var file = ApiHelpers.RouteValue(context, "file") ?? "";
            var size = 64;
            if (context.Request.Query["size"].ToString() is { Length: > 0 } sizeText
                && (!int.TryParse(sizeText, NumberStyles.None, CultureInfo.InvariantCulture, out size) || size is < 32 or > 256))
            {
                await ApiHelpers.ErrorAsync(context, StatusCodes.Status400BadRequest, "El parámetro \"size\" debe ser un número entre 32 y 256.").ConfigureAwait(false);
                return;
            }

            var color = OnlineIconPackWriter.NormalizeColor(context.Request.Query.TryGetValue("color", out var c) ? c.ToString() : null);
            var webp = file.EndsWith(".webp", StringComparison.Ordinal);
            if ((!webp && !file.EndsWith(".png", StringComparison.Ordinal)) || color is null)
            {
                await ApiHelpers.ErrorAsync(context, StatusCodes.Status400BadRequest, "Pide un archivo .png o .webp y un color como #RRGGBB.").ConfigureAwait(false);
                return;
            }

            var drawn = await DrawAsync(catalog, ApiHelpers.RouteValue(context, "prefix") ?? "", webp ? file[..^5] : file[..^4], color, size, context.RequestAborted).ConfigureAwait(false);
            if (drawn.Value is not { } rendered)
            {
                await Fail(context, drawn.Failure, drawn.Error!).ConfigureAwait(false);
                return;
            }

            context.Response.StatusCode = StatusCodes.Status200OK;
            if (webp != rendered.Data.AsSpan().StartsWith("RIFF"u8))
            {
                await ApiHelpers.ErrorAsync(context, 400, "La extensión no corresponde al icono.").ConfigureAwait(false);
                return;
            }
            var (type, data) = (webp ? "image/webp" : "image/png", rendered.Data);
            if (webp && StillThumbnails.Wanted(context))
            {
                var still = StillImage.Png(data);
                if (!still.IsSuccess)
                {
                    await ApiHelpers.ErrorAsync(context, StatusCodes.Status422UnprocessableEntity, still.Error!).ConfigureAwait(false);
                    return;
                }

                (type, data) = ("image/png", still.Value!);
            }

            context.Response.ContentType = type;
            context.Response.ContentLength = data.Length;
            await context.Response.Body.WriteAsync(data, context.RequestAborted).ConfigureAwait(false);
        });

        app.MapPost("/api/icons/online/save", async context =>
        {
            if (!await Allowed(context).ConfigureAwait(false))
            {
                return;
            }

            if (await ApiHelpers.ReadJsonAsync(context, HostJsonContext.Default.OnlineSaveRequest).ConfigureAwait(false) is not { } request)
            {
                return;
            }

            var color = OnlineIconPackWriter.NormalizeColor(request.Color);
            if (color is null)
            {
                await ApiHelpers.ErrorAsync(context, StatusCodes.Status400BadRequest, "El color debe tener la forma #RRGGBB.").ConfigureAwait(false);
                return;
            }

            var prefix = request.Prefix ?? "";
            var name = request.Name ?? "";
            var drawn = await DrawAsync(catalog, prefix, name, color, SaveSize, context.RequestAborted).ConfigureAwait(false);
            if (drawn.Value is not { } icon)
            {
                await Fail(context, drawn.Failure, drawn.Error!).ConfigureAwait(false);
                return;
            }

            var packs = services.Database.Paths.EnsureIconPacksDirectory(services.Workspace.Current.UserId);
            var saved = await OnlineIconPackWriter.SaveAsync(packs, icon.Collection, name, color, icon.Data, services.Clock, context.RequestAborted).ConfigureAwait(false);
            if (saved.Value is not { } value)
            {
                await Fail(context, saved.Failure, saved.Error!).ConfigureAwait(false);
                return;
            }

            await ApiHelpers.WriteJsonAsync(context, StatusCodes.Status200OK, new OnlineSaveResponse(value.PackId, value.Path), HostJsonContext.Default.OnlineSaveResponse).ConfigureAwait(false);
        });
    }

    private sealed record Drawn(RemoteCollection Collection, byte[] Data);

    private static async Task<OnlineResult<Drawn>> DrawAsync(
        OnlineIconCatalog catalog, string prefix, string name, string color, int size, CancellationToken ct)
    {
        var found = await catalog.GetIconAsync(prefix, name, ct).ConfigureAwait(false);
        if (found.Value is not { } icon)
        {
            return OnlineResult<Drawn>.Fail(found.Failure, found.Error!);
        }

        var rendered = SvgIconRasterizer.RenderIcon(icon.Icon.Body, icon.Icon.Width, icon.Icon.Height, color, size, ct);
        return rendered.Value is { } bytes
            ? OnlineResult<Drawn>.Ok(new Drawn(icon.Collection, bytes))
            : OnlineResult<Drawn>.Fail(OnlineFailure.Unsupported, rendered.Error!);
    }

    private static Task Fail(HttpContext context, OnlineFailure failure, string message) =>
        ApiHelpers.ErrorAsync(context, failure switch
        {
            OnlineFailure.NotFound => StatusCodes.Status404NotFound,
            OnlineFailure.Unsupported => StatusCodes.Status422UnprocessableEntity,
            OnlineFailure.Invalid => StatusCodes.Status400BadRequest,
            OnlineFailure.Conflict => StatusCodes.Status409Conflict,
            OnlineFailure.Storage => StatusCodes.Status500InternalServerError,
            _ => StatusCodes.Status502BadGateway,
        }, message);
}
