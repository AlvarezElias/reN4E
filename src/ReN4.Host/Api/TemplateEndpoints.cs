using ReN4.Host.Profiles;

namespace ReN4.Host.Api;

/// <summary>The template library: list, preview images, use, save and delete.</summary>
internal static class TemplateEndpoints
{
    public static void Map(IEndpointRouteBuilder app, HostServices services)
    {
        var templates = new TemplateService(services);

        app.MapGet("/api/templates", async (HttpContext context) =>
        {
            context.Response.Headers.CacheControl = "no-store";
            var list = await templates.ListAsync(context.RequestAborted).ConfigureAwait(false);
            await ApiHelpers.WriteJsonAsync(context, StatusCodes.Status200OK, list, HostJsonContext.Default.TemplateListResponse).ConfigureAwait(false);
        });

        app.MapGet("/api/templates/{source}/{id}/assets/{*path}", async (HttpContext context) =>
        {
            var result = await templates.GetAssetAsync(
                ApiHelpers.RouteValue(context, "source"), ApiHelpers.RouteValue(context, "id"), ApiHelpers.RouteValue(context, "path"),
                context.RequestAborted).ConfigureAwait(false);
            if (!result.IsOk)
            {
                await ProfileEndpoints.Fail(context, result).ConfigureAwait(false);
                return;
            }

            context.Response.ContentType = result.Value.ContentType;
            await context.Response.Body.WriteAsync(result.Value.Data, context.RequestAborted).ConfigureAwait(false);
        });

        app.MapPost("/api/templates/{source}/{id}/use", async (HttpContext context) =>
        {
            if (await ApiHelpers.ReadJsonAsync(context, HostJsonContext.Default.DuplicateRequest).ConfigureAwait(false) is not { } request)
            {
                return;
            }

            var result = await templates.UseAsync(
                ApiHelpers.RouteValue(context, "source"), ApiHelpers.RouteValue(context, "id"), request.Id, request.Name,
                context.RequestAborted).ConfigureAwait(false);
            if (result.IsOk)
            {
                context.Response.Headers.Location = "/api/profiles/" + result.Value!.Id;
                await services.Runtime.ReloadProfileAsync(result.Value.Id, context.RequestAborted).ConfigureAwait(false);
            }

            await ProfileEndpoints.Respond(context, result, HostJsonContext.Default.SaveResponse, StatusCodes.Status201Created).ConfigureAwait(false);
        });

        app.MapPost("/api/templates", async (HttpContext context) =>
        {
            if (await ApiHelpers.ReadJsonAsync(context, HostJsonContext.Default.TemplateSaveRequest).ConfigureAwait(false) is not { } request)
            {
                return;
            }

            var result = await templates.SaveAsync(request, context.RequestAborted).ConfigureAwait(false);
            await ProfileEndpoints.Respond(context, result, HostJsonContext.Default.SaveResponse, StatusCodes.Status201Created).ConfigureAwait(false);
        });

        app.MapDelete("/api/templates/" + TemplateService.Own + "/{id}", async (HttpContext context) =>
            await ProfileEndpoints.Respond(context, templates.Delete(ApiHelpers.RouteValue(context, "id")), HostJsonContext.Default.DeleteResponse)
                .ConfigureAwait(false));
    }
}
