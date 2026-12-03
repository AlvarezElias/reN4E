using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using ReN4.Core.Json;
using ReN4.Core.Model;
using ReN4.Core.Storage;
using ReN4.Core.Validation;

namespace ReN4.Interchange;

public sealed record ExportResult(
    bool Success,
    int ProfileCount,
    int SensitiveActionCount,
    IReadOnlyList<ReportMessage> Messages)
{
    public string ToText() => ReportText.Render(Messages);
}

/// <summary>
/// Writes a <c>.ren4</c> package: <c>manifest.json</c> plus <c>profiles/&lt;id&gt;/profile.json</c> and the
/// icons each profile references. Nothing else leaves the machine: no approvals, no history.
/// </summary>
public static class Ren4Exporter
{
    public const int FormatVersion = 1;
    public const string ManifestName = "manifest.json";

    public static async Task<ExportResult> ExportAsync(
        IProfileFileStore store,
        IReadOnlyCollection<string> profileIds,
        Stream output,
        string appVersion,
        DateTimeOffset? createdAt = null,
        CancellationToken cancellationToken = default)
    {
        var messages = new List<ReportMessage>();
        var now = createdAt ?? DateTimeOffset.UtcNow;
        var sensitive = 0;
        var manifestProfiles = new JsonArray();
        using var buffer = new MemoryStream();

        if (profileIds.Count == 0)
        {
            messages.Add(new(MessageSeverity.Error, "export.empty", "No se eligió ningún perfil para exportar."));
            return new ExportResult(false, 0, 0, messages);
        }

        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var id in profileIds.Distinct(StringComparer.Ordinal))
            {
                if (!ProfileValidator.IsValidId(id))
                {
                    messages.Add(new(MessageSeverity.Error, IssueCodes.IdInvalid, $"El id de perfil \"{id}\" no es válido."));
                    continue;
                }

                var bytes = await store.ReadAsync(id, ProfileSchema.FileName, cancellationToken).ConfigureAwait(false);
                if (bytes is null)
                {
                    messages.Add(new(MessageSeverity.Error, IssueCodes.FileNotFound, $"No se encontró el perfil \"{id}\"."));
                    continue;
                }

                if (!ProfileJson.TryParseNode(bytes, out var node, out var parseIssue)
                    || !ProfileJson.TryDeserialize(node!, out var profile, out parseIssue))
                {
                    messages.Add(new(MessageSeverity.Error, parseIssue!.Code, $"El perfil \"{id}\" no se puede leer: {parseIssue.Message}"));
                    continue;
                }

                if (profile!.Id != id)
                {
                    messages.Add(new(MessageSeverity.Error, IssueCodes.IdMismatch,
                        $"El id del perfil (\"{profile.Id}\") no coincide con su carpeta (\"{id}\")."));
                    continue;
                }

                var count = ProfileActions.CountSensitive(profile);
                sensitive += count;
                if (count > 0)
                {
                    messages.Add(new(MessageSeverity.Warning, "export.sensitive",
                        $"El perfil \"{profile.Name}\" exporta {count} acción(es) sensible(s); quien lo importe tendrá que aprobarlas.", id));
                }

                Add(zip, $"profiles/{id}/{ProfileSchema.FileName}", bytes, now);
                foreach (var file in ProfileActions.IconFiles(profile))
                {
                    if (!ProfileValidator.IsSafeRelativePath(file))
                    {
                        messages.Add(new(MessageSeverity.Warning, IssueCodes.PathNotRelative,
                            $"El icono \"{file}\" tiene una ruta no permitida y no se exporta.", id));
                        continue;
                    }

                    var normalized = file.Replace('\\', '/');
                    var asset = await store.ReadAsync(id, normalized, cancellationToken).ConfigureAwait(false);
                    if (asset is null)
                    {
                        messages.Add(new(MessageSeverity.Warning, IssueCodes.AssetMissing,
                            $"No se encontró el icono \"{file}\"; el perfil se exporta sin él.", id));
                        continue;
                    }

                    Add(zip, $"profiles/{id}/{normalized}", asset, now);
                }

                manifestProfiles.Add(new JsonObject { ["id"] = id, ["name"] = profile.Name });
            }

            if (messages.Any(m => m.Severity == MessageSeverity.Error))
            {
                return new ExportResult(false, 0, 0, messages);
            }

            var manifest = new JsonObject
            {
                ["format"] = FormatVersion,
                ["createdAt"] = now.ToString("O"),
                ["app"] = "reN4",
                ["appVersion"] = appVersion,
                ["profiles"] = manifestProfiles,
            };
            Add(zip, ManifestName, Encoding.UTF8.GetBytes(manifest.ToJsonString(new JsonSerializerOptions { WriteIndented = true }) + "\n"), now);
        }

        buffer.Position = 0;
        await buffer.CopyToAsync(output, cancellationToken).ConfigureAwait(false);
        messages.Add(new(MessageSeverity.Info, "export.done", $"Se exportaron {manifestProfiles.Count} perfil(es) con {sensitive} acción(es) sensible(s)."));
        return new ExportResult(true, manifestProfiles.Count, sensitive, messages);
    }

    private static void Add(ZipArchive zip, string name, byte[] content, DateTimeOffset time)
    {
        var entry = zip.CreateEntry(name, CompressionLevel.Optimal);
        entry.LastWriteTime = time;
        using var stream = entry.Open();
        stream.Write(content);
    }
}
