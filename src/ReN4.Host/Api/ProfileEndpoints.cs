using System.Globalization;
using ReN4.Core.Validation;
using ReN4.Host.Profiles;

namespace ReN4.Host.Api;

internal static class ProfileEndpoints
{
    public static void Map(IEndpointRouteBuilder app, HostServices services)
    {
        ProfileService Profiles() => new(services);
        ApprovalService Approvals() => new(services.Database, services.Workspace);

        // Tells the runtime to pick up a change. Whether it succeeds does not change what was saved.
        Task Reload(string id, HttpContext context) =>
            services.Runtime.ReloadProfileAsync(id, context.RequestAborted);

        app.MapGet("/api/profiles", async (HttpContext context) =>
        {
            IReadOnlyList<ReN4.Core.Runtime.ProfileSummary> list = await services.Catalog.SummarizeAsync(context.RequestAborted).ConfigureAwait(false);
            await ApiHelpers.WriteJsonAsync(context, StatusCodes.Status200OK, list, HostJsonContext.Default.IReadOnlyListProfileSummary).ConfigureAwait(false);
        });

        app.MapGet("/api/profiles/{id}", async (HttpContext context) =>
        {
            var result = await Profiles().GetAsync(ApiHelpers.RouteValue(context, "id")!, context.RequestAborted).ConfigureAwait(false);
            if (result.IsOk && result.Value!.Revision is { } revision)
            {
                context.Response.Headers.ETag = $"\"{revision}\"";
            }

            await Respond(context, result, HostJsonContext.Default.ProfileResponse).ConfigureAwait(false);
        });

        app.MapPost("/api/profiles", async (HttpContext context) =>
        {
            if (await ApiHelpers.ReadBodyAsync(context, services.Options.MaxProfileBytes).ConfigureAwait(false) is not { } body)
            {
                return;
            }

            var result = await Profiles().CreateAsync(body, ApproveEdited(context), context.RequestAborted).ConfigureAwait(false);
            if (result.IsOk)
            {
                context.Response.Headers.Location = "/api/profiles/" + result.Value!.Id;
                await Reload(result.Value.Id, context).ConfigureAwait(false);
            }

            await Respond(context, result, HostJsonContext.Default.SaveResponse, StatusCodes.Status201Created).ConfigureAwait(false);
        });

        app.MapPut("/api/profiles/{id}", async (HttpContext context) =>
        {
            var id = ApiHelpers.RouteValue(context, "id")!;
            var expected = ParseIfMatch(context.Request.Headers.IfMatch.ToString());
            if (expected is null)
            {
                await ApiHelpers.ErrorAsync(context, StatusCodes.Status428PreconditionRequired,
                    "Falta el encabezado If-Match con la revisión que se abrió. Vuelve a cargar el perfil.").ConfigureAwait(false);
                return;
            }

            if (await ApiHelpers.ReadBodyAsync(context, services.Options.MaxProfileBytes).ConfigureAwait(false) is not { } body)
            {
                return;
            }

            var result = await Profiles().UpdateAsync(id, body, expected, ApproveEdited(context), context.RequestAborted).ConfigureAwait(false);
            if (result.IsOk)
            {
                await Reload(id, context).ConfigureAwait(false);
            }

            await Respond(context, result, HostJsonContext.Default.SaveResponse).ConfigureAwait(false);
        });

        app.MapPost("/api/profiles/{id}/duplicate", async (HttpContext context) =>
        {
            if (await ApiHelpers.ReadJsonAsync(context, HostJsonContext.Default.DuplicateRequest).ConfigureAwait(false) is not { } request)
            {
                return;
            }

            var result = await Profiles().DuplicateAsync(ApiHelpers.RouteValue(context, "id")!, request.Id, request.Name, context.RequestAborted).ConfigureAwait(false);
            if (result.IsOk)
            {
                context.Response.Headers.Location = "/api/profiles/" + result.Value!.Id;
                await Reload(result.Value.Id, context).ConfigureAwait(false);
            }

            await Respond(context, result, HostJsonContext.Default.SaveResponse, StatusCodes.Status201Created).ConfigureAwait(false);
        });

        app.MapDelete("/api/profiles/{id}", async (HttpContext context) =>
        {
            var id = ApiHelpers.RouteValue(context, "id")!;
            var result = Profiles().Delete(id);
            if (result.IsOk)
            {
                await Reload(id, context).ConfigureAwait(false);
            }

            await Respond(context, result, HostJsonContext.Default.DeleteResponse).ConfigureAwait(false);
        });

        app.MapPost("/api/profiles/{id}/validate", async (HttpContext context) =>
        {
            if (await ApiHelpers.ReadBodyAsync(context, services.Options.MaxProfileBytes).ConfigureAwait(false) is not { } body)
            {
                return;
            }

            var result = await Profiles().ValidateAsync(ApiHelpers.RouteValue(context, "id")!, body, context.RequestAborted).ConfigureAwait(false);
            await Respond(context, result, HostJsonContext.Default.ValidateResponse).ConfigureAwait(false);
        });

        app.MapGet("/api/profiles/{id}/assets/{*path}", async (HttpContext context) =>
        {
            if (StillThumbnails.Wanted(context))
            {
                var found = Profiles().FindAsset(ApiHelpers.RouteValue(context, "id")!, ApiHelpers.RouteValue(context, "path"));
                if (!found.IsOk)
                {
                    await Fail(context, found).ConfigureAwait(false);
                    return;
                }

                await StillThumbnails.WriteAsync(context, found.Value!).ConfigureAwait(false);
                return;
            }

            var result = await Profiles().GetAssetAsync(
                ApiHelpers.RouteValue(context, "id")!, ApiHelpers.RouteValue(context, "path"), context.RequestAborted).ConfigureAwait(false);
            if (!result.IsOk)
            {
                await Fail(context, result).ConfigureAwait(false);
                return;
            }

            context.Response.ContentType = result.Value.ContentType;
            await context.Response.Body.WriteAsync(result.Value.Data, context.RequestAborted).ConfigureAwait(false);
        });

        app.MapPut("/api/profiles/{id}/assets/{*path}", async (HttpContext context) =>
        {
            var id = ApiHelpers.RouteValue(context, "id")!;
            if (await ApiHelpers.ReadBodyAsync(context, services.Options.MaxAssetBytes).ConfigureAwait(false) is not { } body)
            {
                return;
            }

            var result = await Profiles().PutAssetAsync(id, ApiHelpers.RouteValue(context, "path"), body, context.RequestAborted).ConfigureAwait(false);
            if (!result.IsOk)
            {
                await Fail(context, result).ConfigureAwait(false);
                return;
            }

            await Reload(id, context).ConfigureAwait(false);
            context.Response.StatusCode = StatusCodes.Status204NoContent;
        });

        app.MapGet("/api/profiles/{id}/history", async (HttpContext context) =>
        {
            var result = Profiles().History(ApiHelpers.RouteValue(context, "id")!);
            await Respond(context, result, HostJsonContext.Default.IReadOnlyListHistoryItem).ConfigureAwait(false);
        });

        app.MapPost("/api/profiles/{id}/history/{entry}/restore", async (HttpContext context) =>
        {
            var id = ApiHelpers.RouteValue(context, "id")!;
            if (!long.TryParse(ApiHelpers.RouteValue(context, "entry"), NumberStyles.None, CultureInfo.InvariantCulture, out var entry))
            {
                await ApiHelpers.ErrorAsync(context, StatusCodes.Status400BadRequest, "El número de entrada del historial no es válido.").ConfigureAwait(false);
                return;
            }

            var result = await Profiles().RestoreAsync(id, entry, context.RequestAborted).ConfigureAwait(false);
            if (result.IsOk)
            {
                await Reload(id, context).ConfigureAwait(false);
            }

            await Respond(context, result, HostJsonContext.Default.SaveResponse).ConfigureAwait(false);
        });

        app.MapGet("/api/profiles/{id}/approvals", async (HttpContext context) =>
        {
            var result = await Approvals().ListAsync(ApiHelpers.RouteValue(context, "id")!, context.RequestAborted).ConfigureAwait(false);
            await Respond(context, result, HostJsonContext.Default.IReadOnlyListApprovalItem).ConfigureAwait(false);
        });

        app.MapPost("/api/approvals", (HttpContext context) => ChangeApproval(context, approve: true));
        app.MapDelete("/api/approvals", (HttpContext context) => ChangeApproval(context, approve: false));

        async Task ChangeApproval(HttpContext context, bool approve)
        {
            if (await ApiHelpers.ReadJsonAsync(context, HostJsonContext.Default.ApprovalRequest).ConfigureAwait(false) is not { } request)
            {
                return;
            }

            if (string.IsNullOrEmpty(request.ProfileId) || string.IsNullOrEmpty(request.Path))
            {
                await ApiHelpers.ErrorAsync(context, StatusCodes.Status400BadRequest, "Indica el perfil (profileId) y la ruta de la acción (path).").ConfigureAwait(false);
                return;
            }

            var result = await Approvals().SetAsync(request.ProfileId, request.Path, approve, context.RequestAborted).ConfigureAwait(false);
            if (result.IsOk)
            {
                await Reload(request.ProfileId, context).ConfigureAwait(false);
                result = ServiceResult<bool>.Ok(approve);
            }

            await Respond(context, result.IsOk
                ? ServiceResult<ApprovalChangeResponse>.Ok(new ApprovalChangeResponse(request.ProfileId, request.Path, approve))
                : ServiceResult<ApprovalChangeResponse>.Fail(result.Status, result.Message!, result.Issues),
                HostJsonContext.Default.ApprovalChangeResponse).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// <c>?approveEdited=true</c>: the editor asks to approve what the user just wrote. Anything else (missing, empty,
    /// or another value) is false, so a mistaken client never approves by accident.
    /// </summary>
    private static bool ApproveEdited(HttpContext context) =>
        string.Equals(context.Request.Query["approveEdited"].ToString(), "true", StringComparison.OrdinalIgnoreCase);

    /// <summary>Accepts <c>"abc"</c>, <c>W/"abc"</c> or a bare value; null when empty.</summary>
    internal static string? ParseIfMatch(string header)
    {
        var value = header.Trim();
        if (value.StartsWith("W/", StringComparison.Ordinal))
        {
            value = value[2..];
        }

        value = value.Trim('"');
        return value.Length == 0 ? null : value;
    }

    private static int StatusFor(ServiceStatus status) => status switch
    {
        ServiceStatus.NotFound => StatusCodes.Status404NotFound,
        ServiceStatus.Conflict => StatusCodes.Status409Conflict,
        ServiceStatus.Invalid => StatusCodes.Status422UnprocessableEntity,
        _ => StatusCodes.Status400BadRequest,
    };

    internal static Task Fail<T>(HttpContext context, ServiceResult<T> result) =>
        ApiHelpers.ErrorAsync(context, StatusFor(result.Status), result.Message!, result.Issues);

    internal static Task Respond<T>(
        HttpContext context, ServiceResult<T> result, System.Text.Json.Serialization.Metadata.JsonTypeInfo<T> typeInfo, int okStatus = StatusCodes.Status200OK) =>
        result.IsOk
            ? ApiHelpers.WriteJsonAsync(context, okStatus, result.Value!, typeInfo)
            : Fail(context, result);
}
