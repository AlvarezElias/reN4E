using System.Net.Http.Headers;
using ReN4.Core.Validation;
using ReN4.Interchange;
using ReN4.Interchange.StreamDock;

namespace ReN4.Host.Api;

/// <summary>Import and export of <c>.ren4</c> packages and import from StreamDock, on top of ReN4.Interchange.</summary>
internal static class InterchangeEndpoints
{
    public static void Map(IEndpointRouteBuilder app, HostServices services)
    {
        app.MapGet("/api/profiles/{id}/export", async (HttpContext context) =>
        {
            var id = ApiHelpers.RouteValue(context, "id")!;
            if (!ProfileValidator.IsValidId(id))
            {
                await ApiHelpers.ErrorAsync(context, StatusCodes.Status404NotFound, $"No existe el perfil \"{id}\".").ConfigureAwait(false);
                return;
            }

            await ExportAsync(context, services, [id], id).ConfigureAwait(false);
        });

        app.MapGet("/api/export", async (HttpContext context) =>
        {
            var ids = await services.Workspace.Current.Files.ListProfilesAsync(context.RequestAborted).ConfigureAwait(false);
            await ExportAsync(context, services, ids, "reN4-perfiles").ConfigureAwait(false);
        });

        app.MapPost("/api/import/ren4", async (HttpContext context) =>
        {
            if (await ApiHelpers.ReadBodyAsync(context, services.Options.MaxPackageBytes).ConfigureAwait(false) is not { } body)
            {
                return;
            }

            using var stream = new MemoryStream(body);
            var result = await Ren4Importer.ImportAsync(stream, services.Workspace.Current.Files, context.RequestAborted).ConfigureAwait(false);
            await ReloadAsync(services, result.Profiles, context).ConfigureAwait(false);
            var response = new ImportResponse(
                result.Success,
                result.Profiles.Select(Profile).ToList(),
                result.SensitiveActionCount,
                result.Messages.Select(Line).ToList(),
                null,
                null,
                result.ToText());
            await ApiHelpers.WriteJsonAsync(context, StatusCodes.Status200OK, response, HostJsonContext.Default.ImportResponse).ConfigureAwait(false);
        });

        app.MapPost("/api/import/streamdock", async (HttpContext context) =>
        {
            if (await ApiHelpers.ReadJsonAsync(context, HostJsonContext.Default.StreamDockImportRequest).ConfigureAwait(false) is not { } request)
            {
                return;
            }

            if (string.IsNullOrWhiteSpace(request.Path))
            {
                await ApiHelpers.ErrorAsync(context, StatusCodes.Status400BadRequest, "Indica la carpeta de perfiles de StreamDock.").ConfigureAwait(false);
                return;
            }

            var path = ExpandHome(request.Path.Trim());
            if (!Path.IsPathRooted(path))
            {
                await ApiHelpers.ErrorAsync(context, StatusCodes.Status400BadRequest, "La ruta debe ser absoluta (o empezar con ~/).").ConfigureAwait(false);
                return;
            }

            var result = await StreamDockImporter.ImportAsync(
                path,
                services.Workspace.Current.Files,
                new StreamDockImportOptions { Reflow = request.Reflow ?? true },
                context.RequestAborted).ConfigureAwait(false);
            await ReloadAsync(services, result.Profiles, context).ConfigureAwait(false);

            // A real backup holds thousands of actions; the screen only needs the ones that did not convert cleanly.
            var details = result.Actions
                .Where(a => a.Status != ActionStatus.Converted)
                .Take(2000)
                .Select(a => new ActionLineDto(StatusName(a.Status), a.SourceType, a.SourceLocation, a.TargetLocation, a.Message))
                .ToList();
            var response = new ImportResponse(
                result.Success,
                result.Profiles.Select(Profile).ToList(),
                result.SensitiveActionCount,
                result.Messages.Select(Line).ToList(),
                new ActionCountsDto(
                    result.Count(ActionStatus.Converted),
                    result.Count(ActionStatus.ConvertedWithWarning),
                    result.Count(ActionStatus.Unsupported),
                    result.Count(ActionStatus.Ignored)),
                details,
                result.ToSummaryText());
            await ApiHelpers.WriteJsonAsync(context, StatusCodes.Status200OK, response, HostJsonContext.Default.ImportResponse).ConfigureAwait(false);
        });
    }

    private static async Task ExportAsync(HttpContext context, HostServices services, IReadOnlyCollection<string> ids, string fileName)
    {
        using var output = new MemoryStream();
        var result = await Ren4Exporter.ExportAsync(
            services.Workspace.Current.Files, ids, output, AuthEndpoints.Version, services.Clock.GetUtcNow(), context.RequestAborted).ConfigureAwait(false);
        if (!result.Success)
        {
            await ApiHelpers.ErrorAsync(context, StatusCodes.Status422UnprocessableEntity,
                result.Messages.FirstOrDefault(m => m.Severity == MessageSeverity.Error)?.Text ?? "No se pudo exportar.").ConfigureAwait(false);
            return;
        }

        context.Response.StatusCode = StatusCodes.Status200OK;
        context.Response.ContentType = "application/zip";
        context.Response.Headers.ContentDisposition = new ContentDispositionHeaderValue("attachment") { FileName = fileName + ".ren4" }.ToString();
        output.Position = 0;
        await output.CopyToAsync(context.Response.Body, context.RequestAborted).ConfigureAwait(false);
    }

    private static async Task ReloadAsync(HostServices services, IEnumerable<ImportedProfile> profiles, HttpContext context)
    {
        foreach (var profile in profiles)
        {
            await services.Runtime.ReloadProfileAsync(profile.Id, context.RequestAborted).ConfigureAwait(false);
        }
    }

    private static string ExpandHome(string path) =>
        path == "~" ? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)
        : path.StartsWith("~/", StringComparison.Ordinal) ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), path[2..])
        : path;

    private static ImportedProfileDto Profile(ImportedProfile p) => new(p.SourceId, p.Id, p.Name, p.Renamed);

    private static ReportLineDto Line(ReportMessage m) => new(m.Severity.ToString().ToLowerInvariant(), m.Code, m.Text, m.Location);

    private static string StatusName(ActionStatus status) => status switch
    {
        ActionStatus.Converted => "converted",
        ActionStatus.ConvertedWithWarning => "convertedWithWarning",
        ActionStatus.Unsupported => "unsupported",
        _ => "ignored",
    };
}
