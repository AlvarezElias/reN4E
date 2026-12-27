using System.Globalization;
using ReN4.Host.IconPacks;
using ReN4.Host.Profiles;

namespace ReN4.Host.Api;

/// <summary>Icon packs (<c>.sdIconPack</c>) installed for the current user: import, browse, search and delete.</summary>
internal static class IconPackEndpoints
{
    public static void Map(IEndpointRouteBuilder app, HostServices services)
    {
        IconPackStore Store() => new(services.Database.Paths.IconPacksDirectory(services.Workspace.Current.UserId));

        static Task NotFound(HttpContext context, string id) =>
            ApiHelpers.ErrorAsync(context, StatusCodes.Status404NotFound, $"No existe el pack de iconos \"{id}\".");

        app.MapPost("/api/iconpacks/import", async (HttpContext context) =>
        {
            if (await ApiHelpers.ReadJsonAsync(context, HostJsonContext.Default.IconPackImportRequest).ConfigureAwait(false) is not { } request)
            {
                return;
            }

            if (string.IsNullOrWhiteSpace(request.Path))
            {
                await ApiHelpers.ErrorAsync(context, StatusCodes.Status400BadRequest, "Indica la carpeta de packs de iconos (o un pack .sdIconPack).").ConfigureAwait(false);
                return;
            }

            var path = ExpandHome(request.Path.Trim());
            if (!Path.IsPathRooted(path))
            {
                await ApiHelpers.ErrorAsync(context, StatusCodes.Status400BadRequest, "La ruta debe ser absoluta (o empezar con ~/).").ConfigureAwait(false);
                return;
            }

            if (!Directory.Exists(path))
            {
                await ApiHelpers.ErrorAsync(context, StatusCodes.Status404NotFound, "No existe esa carpeta.").ConfigureAwait(false);
                return;
            }

            var packs = services.Database.Paths.EnsureIconPacksDirectory(services.Workspace.Current.UserId);
            IconPackImportResult result;
            try
            {
                result = await IconPackImporter.ImportAsync(path, packs, IconPackLimits.Default, context.RequestAborted).ConfigureAwait(false);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                await ApiHelpers.ErrorAsync(context, StatusCodes.Status400BadRequest, "No se pudo leer esa carpeta: " + e.Message).ConfigureAwait(false);
                return;
            }

            var response = new IconPackImportResponse(
                result.Success,
                result.Imported.Select(p => new ImportedIconPackItem(p.Id, p.Name, p.Icons)).ToList(),
                result.Omitted.Select(o => new OmittedIconItem(o.Pack, o.Item, o.Reason)).ToList(),
                result.ToText());
            await ApiHelpers.WriteJsonAsync(context, StatusCodes.Status200OK, response, HostJsonContext.Default.IconPackImportResponse).ConfigureAwait(false);
        });

        app.MapGet("/api/iconpacks", async (HttpContext context) =>
        {
            var (packs, problems) = Store().List();
            var response = new IconPackListResponse(
                packs.Select(p => new IconPackItem(
                    p.Id, p.Name, p.Author, p.Version, p.Url, p.Description, p.IconCount,
                    p.IconFile is null ? null : FileUrl(p.Id, p.IconFile), p.HasLicense)).ToList(),
                problems.Select(p => new IconPackProblemItem(p.Id, p.Message)).ToList());
            await ApiHelpers.WriteJsonAsync(context, StatusCodes.Status200OK, response, HostJsonContext.Default.IconPackListResponse).ConfigureAwait(false);
        });

        app.MapGet("/api/iconpacks/search", async (HttpContext context) =>
        {
            if (!TryInt(context, "offset", 0, 0, int.MaxValue, out var offset, out var error)
                || !TryInt(context, "limit", 24, 1, 100, out var limit, out error))
            {
                await ApiHelpers.ErrorAsync(context, StatusCodes.Status400BadRequest, error!).ConfigureAwait(false);
                return;
            }

            IconSearchType? type = context.Request.Query["type"].ToString() switch
            {
                "" or "all" => IconSearchType.All,
                "icons" => IconSearchType.Icons,
                "gifs" => IconSearchType.Gifs,
                _ => null,
            };
            if (type is null)
            {
                await ApiHelpers.ErrorAsync(context, StatusCodes.Status400BadRequest, "El parámetro \"type\" debe ser all, icons o gifs.").ConfigureAwait(false);
                return;
            }

            var pack = context.Request.Query["pack"].ToString();
            var store = Store();
            if (pack.Length > 0 && !store.Exists(pack))
            {
                await NotFound(context, pack).ConfigureAwait(false);
                return;
            }

            var page = store.SearchAll(Words(context, "q"), Words(context, "alt"), type.Value, pack, offset, limit, context.RequestAborted);
            await ApiHelpers.WriteJsonAsync(context, StatusCodes.Status200OK, page, HostJsonContext.Default.IconSearchPage).ConfigureAwait(false);
        });

        app.MapGet("/api/iconpacks/{id}/icons", async (HttpContext context) =>
        {
            var id = ApiHelpers.RouteValue(context, "id")!;
            if (!TryInt(context, "offset", 0, 0, int.MaxValue, out var offset, out var error)
                || !TryInt(context, "limit", IconPackStore.DefaultPageSize, 1, IconPackStore.MaxPageSize, out var limit, out error))
            {
                await ApiHelpers.ErrorAsync(context, StatusCodes.Status400BadRequest, error!).ConfigureAwait(false);
                return;
            }

            if (Store().Search(id, Words(context, "q"), offset, limit) is not { } page)
            {
                await NotFound(context, id).ConfigureAwait(false);
                return;
            }

            var response = new IconPageResponse(page.Total, page.Offset, page.Icons.Select(i => new IconItem(i.Path, i.Name, i.Tags)).ToList());
            await ApiHelpers.WriteJsonAsync(context, StatusCodes.Status200OK, response, HostJsonContext.Default.IconPageResponse).ConfigureAwait(false);
        });

        app.MapGet("/api/iconpacks/{id}/files/{*path}", async (HttpContext context) =>
        {
            var id = ApiHelpers.RouteValue(context, "id")!;
            var path = ApiHelpers.RouteValue(context, "path") ?? "";
            if (Store().FindImage(id, path) is not { } file)
            {
                await ApiHelpers.ErrorAsync(context, StatusCodes.Status404NotFound, "No existe esa imagen en el pack.").ConfigureAwait(false);
                return;
            }

            if (StillThumbnails.Wanted(context))
            {
                await StillThumbnails.WriteAsync(context, file).ConfigureAwait(false);
                return;
            }

            context.Response.StatusCode = StatusCodes.Status200OK;
            context.Response.ContentType = AssetRules.ContentType(path);
            context.Response.ContentLength = file.Length;
            await using var stream = file.OpenRead();
            await stream.CopyToAsync(context.Response.Body, context.RequestAborted).ConfigureAwait(false);
        });

        app.MapGet("/api/iconpacks/{id}/license", async (HttpContext context) =>
        {
            var id = ApiHelpers.RouteValue(context, "id")!;
            if (Store().FindLicense(id) is not { } file || file.Length > IconPackFormat.MaxLicenseBytes)
            {
                await ApiHelpers.ErrorAsync(context, StatusCodes.Status404NotFound, "Este pack no incluye una licencia.").ConfigureAwait(false);
                return;
            }

            // Always shown as plain text: the file is the pack author's and may hold anything.
            context.Response.StatusCode = StatusCodes.Status200OK;
            context.Response.ContentType = "text/plain; charset=utf-8";
            await context.Response.WriteAsync(await File.ReadAllTextAsync(file.FullName, context.RequestAborted).ConfigureAwait(false), context.RequestAborted).ConfigureAwait(false);
        });

        app.MapDelete("/api/iconpacks/{id}", async (HttpContext context) =>
        {
            var id = ApiHelpers.RouteValue(context, "id")!;
            // Same gate as the import: a pack is never deleted while it is being replaced.
            await IconPackImporter.Gate.WaitAsync(context.RequestAborted).ConfigureAwait(false);
            (bool Found, string? Error) result;
            try
            {
                result = Store().Delete(id);
            }
            finally
            {
                IconPackImporter.Gate.Release();
            }

            if (!result.Found)
            {
                await NotFound(context, id).ConfigureAwait(false);
            }
            else if (result.Error is not null)
            {
                await ApiHelpers.ErrorAsync(context, StatusCodes.Status409Conflict, result.Error).ConfigureAwait(false);
            }
            else
            {
                context.Response.StatusCode = StatusCodes.Status204NoContent;
            }
        });
    }

    private static string FileUrl(string id, string relative) =>
        $"/api/iconpacks/{Uri.EscapeDataString(id)}/files/{string.Join('/', relative.Split('/').Select(Uri.EscapeDataString))}";

    /// <summary>A search text, cut to a length that is still a search.</summary>
    private static string Words(HttpContext context, string name)
    {
        var text = context.Request.Query[name].ToString();
        return text[..Math.Min(200, text.Length)];
    }

    private static bool TryInt(HttpContext context, string name, int fallback, int min, int max, out int value, out string? error)
    {
        error = null;
        value = fallback;
        var text = context.Request.Query[name].ToString();
        if (text.Length == 0)
        {
            return true;
        }

        if (!int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out value) || value < min || value > max)
        {
            error = $"El parámetro \"{name}\" debe ser un número entre {min} y {max}.";
            return false;
        }

        return true;
    }

    private static string ExpandHome(string path) =>
        path == "~" ? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)
        : path.StartsWith("~/", StringComparison.Ordinal) ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), path[2..])
        : path;
}
