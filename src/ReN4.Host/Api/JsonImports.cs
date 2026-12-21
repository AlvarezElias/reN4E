using System.Text;
using System.Text.Json;
using ReN4.Core.Json;
using ReN4.Core.Model;
using ReN4.Core.Storage;
using ReN4.Core.Validation;
using ReN4.Host.Profiles;
using ReN4.Interchange;
using ReN4.Storage;

namespace ReN4.Host.Api;

public sealed record JsonImportRequest(string? Text, bool Replace = false, bool DryRun = false);
public sealed record JsonImportResponse(bool Success, IReadOnlyList<JsonPreview> Profiles, string? Error, string? Backup);
public sealed record JsonPreview(
    string Id, string Name, bool Exists, JsonElement? Profile, IReadOnlyList<ValidationIssue> Issues,
    IReadOnlyList<ApprovedAction> Pending, int Keys, int Knobs, int Zones);

internal static class JsonImports
{
    // JSON string escaping can turn one byte into six. Limit the decoded text separately.
    internal static int BodyLimit(HostOptions options) => (int)Math.Min(int.MaxValue, 6L * options.MaxProfileBytes + 1024);

    internal static async Task HandleAsync(HttpContext context, HostServices services)
    {
        var request = await ApiHelpers.ReadJsonAsync(context, HostJsonContext.Default.JsonImportRequest, BodyLimit(services.Options));
        if (request is null) return;
        if (Encoding.UTF8.GetByteCount(request.Text ?? "") > services.Options.MaxProfileBytes)
        {
            await ApiHelpers.ErrorAsync(context, 413, $"El texto supera el límite de {services.Options.MaxProfileBytes} bytes.");
            return;
        }

        var workspace = services.Workspace.Current;
        var result = await RunAsync(request, workspace.Files, services.Database, workspace.UserId,
            services.Clock.GetUtcNow(), context.RequestAborted,
            id => services.Runtime.ReloadProfileAsync(id, CancellationToken.None));
        await ApiHelpers.WriteJsonAsync(context, 200, result, HostJsonContext.Default.JsonImportResponse);
    }

    internal static async Task<JsonImportResponse> RunAsync(
        JsonImportRequest request, IProfileFileStore store, Ren4Database? db, string userId,
        DateTimeOffset now, CancellationToken cancellationToken, Func<string, Task>? reload = null)
    {
        JsonImportPlan plan;
        try
        {
            plan = await JsonProfileImporter.PlanAsync(request.Text, store, request.Replace, true, cancellationToken);
        }
        catch (Exception ex) when (ex is JsonException or ArgumentException or InvalidOperationException)
        {
            return new(false, [], "Revisa el formato del JSON y comprueba que no haya campos repetidos.", null);
        }

        var previews = plan.Items.Select(item => new JsonPreview(
            item.Id, item.Name, item.Exists,
            item.Profile is null ? null : JsonElement.Parse(ProfileJson.Serialize(item.Profile)),
            item.Issues, item.HasErrors ? [] : SensitiveActions.Collect(item.Profile!)
                .Where(a => db?.Approvals.IsApproved(userId, a.Key) != true)
                .Select(a => new ApprovedAction(a.Path, a.Summary)).ToList(),
            item.Keys, item.Knobs, item.Zones)).ToList();
        if (!plan.CanWrite || request.DryRun) return new(plan.CanWrite, previews, plan.ExtractError, null);

        ArgumentNullException.ThrowIfNull(db);
        string? backup = null;
        if (plan.ReplacedIds is { Count: > 0 } ids)
        {
            var saved = await ImportBackup.WriteAsync(store, ids, db.Paths.BackupsDirectory,
                AuthEndpoints.Version, now, cancellationToken);
            if (saved.Error is not null) return new(false, previews, saved.Error, null);
            backup = saved.Path;
        }

        var written = new List<string>();
        foreach (var item in plan.Items)
        {
            try
            {
                var current = await store.ReadAsync(item.Id, ProfileSchema.FileName, cancellationToken);
                if (current is null != (item.Previous is null) || !current.AsSpan().SequenceEqual(item.Previous))
                {
                    return Failed($"El perfil «{item.Id}» cambió durante la importación. Vuelve a revisarlo.");
                }

                await store.WriteAtomicAsync(item.Id, ProfileSchema.FileName, ProfileJson.ToFileBytes(item.Profile!), cancellationToken);
                written.Add(item.Id);
                if (current is not null)
                {
                    db.History.Add(userId, item.Id, ProfileStore.ComputeRevision(current), Encoding.UTF8.GetString(current), HistorySource.File);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return Failed($"No se pudo guardar el perfil «{item.Id}». {ex.Message}");
            }

            if (reload is not null) await reload(item.Id);
        }

        return new(true, previews, null, backup);

        JsonImportResponse Failed(string message) => new(false, previews,
            written.Count == 0 ? message : $"{message} Ya se guardaron {string.Join(", ", written)}.", backup);
    }
}
