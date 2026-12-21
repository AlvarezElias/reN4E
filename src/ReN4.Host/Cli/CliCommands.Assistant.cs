using System.Text.Json;
using System.Text.Json.Serialization;
using ReN4.Core.Assistant;
using ReN4.Host.Api;
using ReN4.Host.Runtime;
using ReN4.Storage;

namespace ReN4.Host.Cli;

internal sealed record CliIssue(string Path, string Code, string Severity, string Message);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull, UseStringEnumConverter = true)]
[JsonSerializable(typeof(List<CliIssue>))]
[JsonSerializable(typeof(IReadOnlyList<ActionInfo>))]
internal sealed partial class CliJson : JsonSerializerContext;

internal static partial class CliCommands
{
    public static Task<int> GuideAsync(ParsedArgs args, CliContext context)
    {
        if (args.Positionals.Count != 0) return Task.FromResult(Usage(context, "Uso: ren4 guide"));
        context.Out.Write(AssistantGuide.Build());
        return Task.FromResult(CliApp.Ok);
    }

    public static Task<int> ActionsAsync(ParsedArgs args, CliContext context)
    {
        if (args.Positionals.Count != 0) return Task.FromResult(Usage(context, "Uso: ren4 actions [--json]"));
        if (args.Flag("json"))
        {
            context.Out.WriteLine(JsonSerializer.Serialize(ActionCatalog.All, CliJson.Default.IReadOnlyListActionInfo));
        }
        else
        {
            foreach (var action in ActionCatalog.All)
            {
                context.Out.WriteLine($"{action.Type} · {action.Label}. {action.Help}");
                foreach (var parameter in action.Parameters)
                {
                    context.Out.WriteLine($"  {parameter.Name} ({parameter.KindText}{(parameter.Required ? ", obligatorio" : "")}): {parameter.Description}");
                }
                context.Out.WriteLine($"  {action.Example}");
            }
        }
        return Task.FromResult(CliApp.Ok);
    }

    private static async Task<int?> TryRemoteJsonAsync(DataPaths paths, ParsedArgs args, CliContext context, JsonImportRequest request)
    {
        if (RunFile.Read(paths) is not { } info || !RunFile.IsProcessAlive(info.Pid)) return null;
        var (connected, error) = await HostClient.ConnectAsync(info, RunFile.FilePath(paths), context.Shutdown).ConfigureAwait(false);
        if (connected is null)
        {
            context.Error.WriteLine(error);
            return CliApp.ProblemsFound;
        }

        await using var client = connected;
        if (args.Value("user") is { } wanted && wanted != client.UserId) return null;
        var body = JsonSerializer.SerializeToUtf8Bytes(request, HostJsonContext.Default.JsonImportRequest);
        var result = await client.PostAsync("/api/import/json", body, HostJsonContext.Default.JsonImportResponse, context.Shutdown).ConfigureAwait(false);
        return result.IsOk ? ReportJson(result.Value!, request.DryRun, context) : Problem(context, result);
    }

    private static int ReportJson(JsonImportResponse response, bool dryRun, CliContext context)
    {
        context.Out.WriteLine(dryRun ? "Vista previa, sin guardar:" : response.Success ? "Perfiles guardados:" : "Problemas de importación:");
        foreach (var item in response.Profiles)
        {
            context.Out.WriteLine($"{item.Id} ({item.Name}) · {(item.Exists ? "existente" : "nuevo")}: {item.Keys} teclas, {item.Knobs} perillas, {item.Zones} zonas.");
            foreach (var issue in item.Issues) context.Out.WriteLine("  " + FormatIssue(issue));
            foreach (var pending in item.Pending) context.Out.WriteLine($"  Pendiente de aprobación {pending.Path}: {pending.Summary}");
        }
        if (response.Error is not null) context.Error.WriteLine(response.Error);
        if (response.Backup is not null) context.Out.WriteLine($"Respaldo: {response.Backup}");
        return response.Success ? CliApp.Ok : CliApp.ProblemsFound;
    }
}
