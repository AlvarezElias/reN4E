using System.Text.Json;
using ReN4.Host.Profiles;
using ReN4.Storage;

namespace ReN4.Host.IconPacks;

public sealed record ImportedPack(string Id, string Name, int Icons);

/// <param name="Pack">The pack folder, or null when it is about the whole import.</param>
public sealed record OmittedItem(string? Pack, string? Item, string Reason);

public sealed record IconPackImportResult(IReadOnlyList<ImportedPack> Imported, IReadOnlyList<OmittedItem> Omitted)
{
    public bool Success => Imported.Count > 0;

    public string ToText()
    {
        var icons = Imported.Sum(p => p.Icons);
        var head = Imported.Count == 0
            ? "No se importó ningún pack."
            : $"Se importaron {Imported.Count} {(Imported.Count == 1 ? "pack" : "packs")} con {icons} iconos.";
        return Omitted.Count == 0 ? head : $"{head} Se omitieron {Omitted.Count} {(Omitted.Count == 1 ? "elemento" : "elementos")}.";
    }
}

public sealed record IconPackLimits(int MaxIcons, long MaxPackBytes, long MaxImageBytes)
{
    public static IconPackLimits Default { get; } = new(10_000, 300L * 1024 * 1024, 32L * 1024 * 1024);
}

/// <summary>
/// Copies <c>.sdIconPack</c> folders into <c>users/&lt;id&gt;/iconpacks/&lt;pack&gt;</c>. Only the manifest, the icon list, the licence,
/// the pack icon and the images are copied; nothing that is a symbolic link, escapes the pack or is not a real image.
/// Each pack is built in a temporary folder and moved into place at the end, so a failure never leaves half a pack.
/// </summary>
public static class IconPackImporter
{
    private const string PackSuffix = ".sdIconPack";

    // One import at a time: two of them replacing the same pack would trip over each other's temporary folders.
    internal static readonly SemaphoreSlim Gate = new(1, 1);

    public static async Task<IconPackImportResult> ImportAsync(string source, string packsDirectory, IconPackLimits limits, CancellationToken ct)
    {
        await Gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            return await Task.Run(() => Import(source, packsDirectory, limits, ct), ct).ConfigureAwait(false);
        }
        finally
        {
            Gate.Release();
        }
    }

    private static IconPackImportResult Import(string source, string packsDirectory, IconPackLimits limits, CancellationToken ct)
    {
        RemoveLeftovers(packsDirectory);
        var imported = new List<ImportedPack>();
        var omitted = new List<OmittedItem>();
        var folders = FindPacks(source, omitted);
        var seenIds = new HashSet<string>(StringComparer.Ordinal);

        foreach (var folder in folders)
        {
            ct.ThrowIfCancellationRequested();
            var folderName = System.IO.Path.GetFileName(folder.TrimEnd(System.IO.Path.DirectorySeparatorChar));
            var id = IconPackFormat.IdFromFolderName(folderName);
            if (id is null)
            {
                omitted.Add(new OmittedItem(folderName, null, "El nombre de la carpeta no deja un id válido (a-z, 0-9, punto y guion)."));
                continue;
            }

            if (!seenIds.Add(id))
            {
                omitted.Add(new OmittedItem(folderName, null, $"Otro pack de la misma carpeta ya usa el id \"{id}\"."));
                continue;
            }

            try
            {
                if (ImportOne(folder, folderName, id, packsDirectory, limits, omitted, ct) is { } pack)
                {
                    imported.Add(pack);
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                omitted.Add(new OmittedItem(folderName, null, "No se pudo copiar el pack: " + e.Message));
            }
        }

        return new IconPackImportResult(imported, omitted);
    }

    /// <summary>The pack itself, or the <c>.sdIconPack</c> folders inside a container.</summary>
    private static List<string> FindPacks(string source, List<OmittedItem> omitted)
    {
        var folders = new List<string>();
        var name = System.IO.Path.GetFileName(source.TrimEnd(System.IO.Path.DirectorySeparatorChar));
        if (name.EndsWith(PackSuffix, StringComparison.OrdinalIgnoreCase))
        {
            if (new DirectoryInfo(source).LinkTarget is not null)
            {
                omitted.Add(new OmittedItem(name, null, "La carpeta del pack es un enlace simbólico."));
            }
            else
            {
                folders.Add(source);
            }

            return folders;
        }

        foreach (var directory in Directory.EnumerateDirectories(source).Order(StringComparer.Ordinal))
        {
            var directoryName = System.IO.Path.GetFileName(directory);
            if (!directoryName.EndsWith(PackSuffix, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (new DirectoryInfo(directory).LinkTarget is not null)
            {
                omitted.Add(new OmittedItem(directoryName, null, "La carpeta del pack es un enlace simbólico."));
            }
            else
            {
                folders.Add(directory);
            }
        }

        if (folders.Count == 0 && omitted.Count == 0)
        {
            omitted.Add(new OmittedItem(null, null, "No hay carpetas .sdIconPack en esa ruta."));
        }

        return folders;
    }

    private static ImportedPack? ImportOne(
        string folder, string folderName, string id, string packsDirectory, IconPackLimits limits, List<OmittedItem> omitted, CancellationToken ct)
    {
        foreach (var name in new[] { IconPackFormat.ManifestFile, IconPackFormat.IconsFile })
        {
            if (new FileInfo(System.IO.Path.Combine(folder, name)).LinkTarget is not null)
            {
                omitted.Add(new OmittedItem(folderName, name, "Es un enlace simbólico."));
                return null;
            }
        }

        var contents = IconPackFormat.Read(folder);
        foreach (var note in contents.Notes)
        {
            omitted.Add(new OmittedItem(folderName, note.Item, note.Reason));
        }

        if (contents.Error is not null || contents.Manifest is not { } manifest)
        {
            omitted.Add(new OmittedItem(folderName, null, contents.Error ?? "El pack no se pudo leer."));
            return null;
        }

        var temporary = System.IO.Path.Combine(packsDirectory, ".tmp-" + Guid.NewGuid().ToString("N"));
        DataPaths.CreateOwnerOnlyDirectory(temporary);
        try
        {
            long totalBytes = 0;
            var accepted = new List<PackIcon>();
            var overLimit = 0;
            foreach (var icon in contents.Icons)
            {
                ct.ThrowIfCancellationRequested();
                if (accepted.Count >= limits.MaxIcons)
                {
                    overLimit++;
                    continue;
                }

                var relative = manifest.ImagesDirectory + "/" + icon.Path;
                var problem = CopyChecked(folder, relative, temporary, limits.MaxImageBytes, limits.MaxPackBytes - totalBytes, image: true, out var size, out var packFull);
                if (packFull)
                {
                    overLimit++;
                    continue;
                }

                if (problem is not null)
                {
                    omitted.Add(new OmittedItem(folderName, icon.Path, problem));
                    continue;
                }

                totalBytes += size;
                accepted.Add(icon);
            }

            if (overLimit > 0)
            {
                omitted.Add(new OmittedItem(folderName, null,
                    $"Se omitieron {overLimit} iconos por superar el límite de {limits.MaxIcons} iconos o {limits.MaxPackBytes / (1024 * 1024)} MB por pack."));
            }

            if (accepted.Count == 0)
            {
                omitted.Add(new OmittedItem(folderName, null, "El pack no tiene iconos válidos."));
                return null;
            }

            if (CopyChecked(folder, IconPackFormat.ManifestFile, temporary, IconPackFormat.MaxManifestBytes, long.MaxValue, image: false, out _, out _) is { } manifestProblem)
            {
                omitted.Add(new OmittedItem(folderName, IconPackFormat.ManifestFile, manifestProblem));
                return null;
            }

            CopyOptional(folder, manifest.Icon, temporary, omitted, folderName, "El icono del pack", isImage: true, limits.MaxImageBytes);
            CopyOptional(folder, manifest.License, temporary, omitted, folderName, "La licencia", isImage: false, IconPackFormat.MaxLicenseBytes);
            WriteIconsFile(System.IO.Path.Combine(temporary, IconPackFormat.IconsFile), accepted);

            Replace(System.IO.Path.Combine(packsDirectory, id), temporary);
            return new ImportedPack(id, manifest.Name.Length > 0 ? manifest.Name : id, accepted.Count);
        }
        finally
        {
            TryDelete(temporary);
        }
    }

    /// <summary>
    /// Opens the file once and, on that same stream, checks it is a regular non-empty file within the limits (and, for
    /// images, has the right signature) and copies it into <paramref name="destinationRoot"/>. Returns the reason to leave it
    /// out, or null. A FIFO or device reports length 0, so it is refused before anything blocks on it.
    /// </summary>
    private static string? CopyChecked(
        string root, string relative, string destinationRoot, long maxBytes, long remainingPackBytes, bool image, out long size, out bool packFull)
    {
        size = 0;
        packFull = false;
        var info = ResolveFile(root, relative);
        if (info is null)
        {
            return "No existe, o es un enlace simbólico.";
        }

        if (info.Length == 0)
        {
            return "Está vacío o no es un archivo normal.";
        }

        if (info.Length > maxBytes)
        {
            return $"Supera los {FormatLimit(maxBytes)}.";
        }

        if (info.Length > remainingPackBytes)
        {
            packFull = true;
            return null;
        }

        var target = System.IO.Path.Combine(destinationRoot, relative.Replace('/', System.IO.Path.DirectorySeparatorChar));
        EnsureDirectories(destinationRoot, System.IO.Path.GetDirectoryName(target)!);
        using var input = new FileStream(info.FullName, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, FileOptions.SequentialScan);
        size = input.Length;
        if (image)
        {
            Span<byte> header = stackalloc byte[12];
            var read = input.ReadAtLeast(header, header.Length, throwOnEndOfStream: false);
            if (!AssetRules.HasValidSignature(relative, header[..read]))
            {
                return "No es una imagen válida de ese formato.";
            }

            input.Position = 0;
        }

        long copied = 0;
        using (var output = new FileStream(target, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            var buffer = new byte[64 * 1024];
            int count;
            // The cap is enforced on what is actually read, so a file that grows after the check cannot exceed the limit.
            while ((count = input.Read(buffer, 0, (int)Math.Min(buffer.Length, maxBytes + 1 - copied))) > 0)
            {
                copied += count;
                if (copied > maxBytes)
                {
                    break;
                }

                output.Write(buffer, 0, count);
            }
        }

        if (copied > maxBytes)
        {
            File.Delete(target);
            size = 0;
            return $"Supera los {FormatLimit(maxBytes)}.";
        }

        size = copied;
        DataPaths.RestrictFilePath(target);
        return null;
    }

    private static string FormatLimit(long bytes) => bytes >= 1024 * 1024 ? $"{bytes / (1024 * 1024)} MB" : $"{bytes} bytes";

    /// <summary>
    /// The file at <paramref name="relative"/> inside <paramref name="root"/>, or null if it does not exist or any part of the
    /// path (a folder or the file) is a symbolic link. The path was already checked for <c>..</c> and absolute forms.
    /// </summary>
    internal static FileInfo? ResolveFile(string root, string relative)
    {
        var current = new DirectoryInfo(root);
        var segments = relative.Split('/');
        for (var i = 0; i < segments.Length - 1; i++)
        {
            current = new DirectoryInfo(System.IO.Path.Combine(current.FullName, segments[i]));
            if (!current.Exists || current.LinkTarget is not null)
            {
                return null;
            }
        }

        var file = new FileInfo(System.IO.Path.Combine(current.FullName, segments[^1]));
        return file.Exists && file.LinkTarget is null && !file.Attributes.HasFlag(FileAttributes.Directory) ? file : null;
    }

    private static void CopyOptional(
        string root, string? relative, string destinationRoot, List<OmittedItem> omitted, string folderName, string what, bool isImage, long maxBytes)
    {
        if (relative is null)
        {
            return;
        }

        var problem = CopyChecked(root, relative, destinationRoot, maxBytes, long.MaxValue, isImage, out _, out _);
        if (problem is not null)
        {
            omitted.Add(new OmittedItem(folderName, relative, $"{what} se omitió: {problem}"));
        }
    }

    /// <summary>Folders left by an import that was cut short.</summary>
    private static void RemoveLeftovers(string packsDirectory)
    {
        if (!Directory.Exists(packsDirectory))
        {
            return;
        }

        foreach (var directory in Directory.EnumerateDirectories(packsDirectory))
        {
            var name = System.IO.Path.GetFileName(directory);
            if (name.StartsWith(".tmp-", StringComparison.Ordinal) || name.StartsWith(".old-", StringComparison.Ordinal))
            {
                TryDelete(directory);
            }
        }
    }

    private static void EnsureDirectories(string root, string directory)
    {
        var missing = new Stack<string>();
        for (var current = directory; current.Length > root.Length && !Directory.Exists(current); current = System.IO.Path.GetDirectoryName(current)!)
        {
            missing.Push(current);
        }

        while (missing.Count > 0)
        {
            DataPaths.CreateOwnerOnlyDirectory(missing.Pop());
        }
    }

    /// <summary>Writes the list of icons that were actually copied, so the installed pack never points at a missing file.</summary>
    internal static void WriteIconsFile(string path, IReadOnlyList<PackIcon> icons)
    {
        using (var stream = File.Create(path))
        using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
        {
            writer.WriteStartArray();
            foreach (var icon in icons)
            {
                writer.WriteStartObject();
                writer.WriteString("path", icon.Path);
                writer.WriteString("name", icon.Name);
                writer.WriteStartArray("tags");
                foreach (var tag in icon.Tags)
                {
                    writer.WriteStringValue(tag);
                }

                writer.WriteEndArray();
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
        }

        DataPaths.RestrictFilePath(path);
    }

    /// <summary>Moves the finished pack into place, replacing an older copy.</summary>
    private static void Replace(string target, string finished)
    {
        string? old = null;
        if (Directory.Exists(target))
        {
            old = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(target)!, ".old-" + Guid.NewGuid().ToString("N"));
            Directory.Move(target, old);
        }

        try
        {
            Directory.Move(finished, target);
        }
        catch
        {
            if (old is not null)
            {
                Directory.Move(old, target);
            }

            throw;
        }

        if (old is not null)
        {
            TryDelete(old);
        }
    }

    internal static void TryDelete(string directory)
    {
        try
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }
    }
}
