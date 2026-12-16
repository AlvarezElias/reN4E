using System.Net.Http.Headers;
using ReN4.Core.Validation;
using ReN4.Host.Profiles;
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

        app.MapPost("/api/import/json", (HttpContext context) => JsonImports.HandleAsync(context, services));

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

        app.MapPost("/api/import/streamdock/analyze", async (HttpContext context) =>
        {
            if (await ApiHelpers.ReadJsonAsync(context, HostJsonContext.Default.StreamDockAnalyzeRequest).ConfigureAwait(false) is not { } request
                || await ResolvePathAsync(context, request.Path).ConfigureAwait(false) is not { } path)
            {
                return;
            }

            // Reads only: the analysis never writes anything, in the profile folder or anywhere else.
            var analysis = await StreamDockImporter.AnalyzeAsync(path, StreamDockOptions(services), context.RequestAborted).ConfigureAwait(false);
            var response = new StreamDockAnalyzeResponse(
                analysis.Success,
                analysis.Candidates
                    .Select(c => new StreamDockCandidateDto(c.SourceId, c.Name, c.DeviceType, c.DeviceName, c.IsN4Family, c.Pages, c.Keys, c.Knobs, c.Apps, c.AssignedToN4E, c.Connected))
                    .ToList(),
                analysis.Messages.Select(Line).ToList());
            await ApiHelpers.WriteJsonAsync(context, StatusCodes.Status200OK, response, HostJsonContext.Default.StreamDockAnalyzeResponse).ConfigureAwait(false);
        });

        app.MapPost("/api/import/streamdock", async (HttpContext context) =>
        {
            if (await ApiHelpers.ReadJsonAsync(context, HostJsonContext.Default.StreamDockImportRequest).ConfigureAwait(false) is not { } request
                || await ResolvePathAsync(context, request.Path).ConfigureAwait(false) is not { } path)
            {
                return;
            }

            // One store for the backup and the import, so both look at the same user even if the session switches meanwhile.
            var store = services.Workspace.Current.Files;
            string? backup = null;
            var replace = request.Replace ?? false;
            var options = StreamDockOptions(services) with
            {
                Reflow = request.Reflow ?? true,
                SourceIds = request.Profiles,
                Replace = replace,
                BeforeReplace = !replace
                    ? null
                    : async (ids, cancellationToken) =>
                    {
                        var saved = await ImportBackup.WriteAsync(
                            store, ids, services.Database.Paths.BackupsDirectory,
                            AuthEndpoints.Version, services.Clock.GetUtcNow(), cancellationToken).ConfigureAwait(false);
                        backup = saved.Path;
                        return saved.Error;
                    },
            };
            var result = await StreamDockImporter.ImportAsync(path, store, options, context.RequestAborted).ConfigureAwait(false);
            await ReloadAsync(services, result.Profiles, context).ConfigureAwait(false);

            // A real backup holds thousands of actions; the screen only needs the ones that did not convert cleanly.
            var details = result.Actions
                .Where(a => a.Status != ActionStatus.Converted)
                .Take(2000)
                .Select(a => new ActionLineDto(StatusName(a.Status), a.SourceType, a.SourceLocation, a.TargetLocation, a.Message, a.Group))
                .ToList();
            var messages = CapMessages(result.Messages);
            if (backup is not null)
            {
                messages.Add(new ReportLineDto("info", "import.backup", $"Los perfiles reemplazados se guardaron en {backup}.", null));
            }

            var response = new ImportResponse(
                result.Success,
                result.Profiles.Select(Profile).ToList(),
                result.SensitiveActionCount,
                messages,
                new ActionCountsDto(
                    result.Count(ActionStatus.Converted),
                    result.Count(ActionStatus.ConvertedWithWarning),
                    result.Count(ActionStatus.Unsupported),
                    result.Count(ActionStatus.Ignored)),
                details,
                result.ToSummaryText(),
                backup);
            await ApiHelpers.WriteJsonAsync(context, StatusCodes.Status200OK, response, HostJsonContext.Default.ImportResponse).ConfigureAwait(false);
        });
    }

    /// <summary>The most report lines one response carries: a real backup can produce thousands.</summary>
    internal const int MaxMessages = 500;

    /// <summary>
    /// At most <see cref="MaxMessages"/> lines. Errors are always kept; the rest keep their order until the room runs out,
    /// and a last line says how many were left out.
    /// </summary>
    internal static List<ReportLineDto> CapMessages(IReadOnlyList<ReportMessage> messages)
    {
        if (messages.Count <= MaxMessages) return messages.Select(Line).ToList();

        var errors = messages.Count(m => m.Severity == MessageSeverity.Error);
        var room = Math.Max(0, MaxMessages - errors);
        var kept = new List<ReportLineDto>(MaxMessages + 1);
        var others = 0;
        foreach (var message in messages)
        {
            if (message.Severity == MessageSeverity.Error) kept.Add(Line(message));
            else if (others++ < room) kept.Add(Line(message));
        }

        var omitted = Math.Max(0, others - room);
        if (omitted > 0)
        {
            kept.Add(new ReportLineDto("info", "import.messages-omitted", $"Se omitieron {omitted} avisos más para no alargar el informe.", null));
        }

        return kept;
    }

    private static StreamDockImportOptions StreamDockOptions(HostServices services) =>
        services.Options.StreamDockAppResources is { } resources
            ? new StreamDockImportOptions { AppResourcesPath = resources }
            : new StreamDockImportOptions();

    /// <summary>The absolute path the request names (a leading <c>~/</c> is expanded), or null after answering with a 400.</summary>
    private static async Task<string?> ResolvePathAsync(HttpContext context, string? requested)
    {
        if (string.IsNullOrWhiteSpace(requested))
        {
            await ApiHelpers.ErrorAsync(context, StatusCodes.Status400BadRequest, "Indica la carpeta de perfiles de StreamDock.").ConfigureAwait(false);
            return null;
        }

        var path = ExpandHome(requested.Trim());
        if (!Path.IsPathRooted(path))
        {
            await ApiHelpers.ErrorAsync(context, StatusCodes.Status400BadRequest, "La ruta debe ser absoluta (o empezar con ~/).").ConfigureAwait(false);
            return null;
        }

        return path;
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

    private static ImportedProfileDto Profile(ImportedProfile p) => new(
        p.SourceId, p.Id, p.Name, p.Renamed, p.Replaced,
        p.Actions is { } a ? new ActionCountsDto(a.Converted, a.ConvertedWithWarning, a.Unsupported, a.Ignored) : null);

    private static ReportLineDto Line(ReportMessage m) => new(m.Severity.ToString().ToLowerInvariant(), m.Code, m.Text, m.Location);

    private static string StatusName(ActionStatus status) => status switch
    {
        ActionStatus.Converted => "converted",
        ActionStatus.ConvertedWithWarning => "convertedWithWarning",
        ActionStatus.Unsupported => "unsupported",
        _ => "ignored",
    };
}
