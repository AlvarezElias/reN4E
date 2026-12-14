using ReN4.Core.Storage;
using ReN4.Interchange;

namespace ReN4.Host.Profiles;

/// <summary>Saves the profiles an import is about to replace, as a <c>.ren4</c> package that can be imported back.</summary>
internal static class ImportBackup
{
    private const string Prefix = "importacion-";

    /// <summary>
    /// Writes <c>backups/importacion-&lt;date and time&gt;.ren4</c> (mode 0600) and returns its path relative to the data
    /// folder, or an error text. Nothing in the profile store is changed.
    /// </summary>
    public static async Task<(string? Path, string? Error)> WriteAsync(
        IProfileFileStore store,
        IReadOnlyCollection<string> profileIds,
        string backupsDirectory,
        string appVersion,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        try
        {
            using var package = new MemoryStream();
            var exported = await Ren4Exporter.ExportAsync(store, profileIds, package, appVersion, now, cancellationToken).ConfigureAwait(false);
            if (!exported.Success)
            {
                var reason = exported.Messages.FirstOrDefault(m => m.Severity == MessageSeverity.Error)?.Text ?? "el paquete no se pudo armar";
                return (null, $"No se pudo guardar el respaldo de los perfiles que se van a reemplazar: {reason} No se importó nada.");
            }

            Directory.CreateDirectory(backupsDirectory);
            var stamp = now.ToLocalTime().ToString("yyyy-MM-dd-HHmmss", System.Globalization.CultureInfo.InvariantCulture);
            var name = $"{Prefix}{stamp}.ren4";
            for (var n = 2; File.Exists(Path.Combine(backupsDirectory, name)); n++)
            {
                name = $"{Prefix}{stamp}-{n}.ren4";
            }

            var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write };
            if (!OperatingSystem.IsWindows())
            {
                options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
            }

            var target = Path.Combine(backupsDirectory, name);
            // CreateNew fails if the file exists, before there is anything of ours to delete.
            await using var file = new FileStream(target, options);
            try
            {
                package.Position = 0;
                await package.CopyToAsync(file, cancellationToken).ConfigureAwait(false);
            }
            catch
            {
                // A half-written package would look like a good backup: remove it whatever went wrong.
                TryDelete(target);
                throw;
            }

            return ($"backups/{name}", null);
        }
        catch (OperationCanceledException)
        {
            return (null, "Se canceló el respaldo de los perfiles que se van a reemplazar. No se importó nada.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return (null, $"No se pudo guardar el respaldo de los perfiles que se van a reemplazar: {ex.Message} No se importó nada.");
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Nothing else can be done; the original error is the one to report.
        }
    }
}
