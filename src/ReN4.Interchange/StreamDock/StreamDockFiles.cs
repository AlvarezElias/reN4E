using System.Text.Json.Nodes;
using ReN4.Core.Json;

namespace ReN4.Interchange.StreamDock;

/// <summary>Reading helpers shared by the analysis and the import. Everything here only reads.</summary>
internal static class StreamDockFiles
{
    public const string ProfileExtension = ".sdProfile";
    public const string ManifestFile = "manifest.json";
    public const long MaxImageBytes = 32L * 1024 * 1024;
    public const long MaxManifestBytes = 8L * 1024 * 1024;

    /// <summary>A single <c>.sdProfile</c>, or a folder holding several (possibly the <c>profiles</c> folder).</summary>
    public static List<string> Discover(string sourcePath, List<ReportMessage> messages)
    {
        var root = Path.GetFullPath(sourcePath);
        if (!Directory.Exists(root)) return [];
        if (File.Exists(Path.Combine(root, ManifestFile))) return [root];

        var found = Directory.EnumerateDirectories(root, "*" + ProfileExtension)
            .Where(d => File.Exists(Path.Combine(d, ManifestFile)) && !IsLink(d))
            .Order(StringComparer.Ordinal)
            .ToList();
        var skipped = Directory.EnumerateDirectories(root, "*" + ProfileExtension).Count() - found.Count;
        if (skipped > 0)
        {
            messages.Add(new(MessageSeverity.Warning, "streamdock.skipped-folder", $"{skipped} carpeta(s) .sdProfile sin manifest.json (o enlaces) se ignoraron."));
        }

        return found;
    }

    /// <summary>The bytes of a regular file, or a reason in Spanish.</summary>
    public readonly record struct FileRead(byte[]? Data, string? Problem);

    /// <summary>
    /// Reads a small file only if it is a regular, non-empty one within the limit. A FIFO or a device reports length 0 and
    /// opening it could block forever, so it is refused before it is opened; a link is refused too. A single stream is
    /// opened and at most <paramref name="maxBytes"/> are read from it, whatever the file turns into meanwhile.
    /// </summary>
    public static FileRead ReadRegular(string path, long maxBytes)
    {
        var name = Path.GetFileName(path);
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists || (info.Attributes & FileAttributes.Directory) != 0) return new(null, $"{name} no existe.");
            if (info.LinkTarget is not null) return new(null, $"{name} es un enlace y no se sigue.");
            if (info.Length == 0) return new(null, $"{name} está vacío o no es un archivo normal.");
            if (info.Length > maxBytes) return new(null, $"{name} es demasiado grande.");

            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            using var buffer = new MemoryStream();
            var chunk = new byte[81920];
            int read;
            while (buffer.Length <= maxBytes && (read = stream.Read(chunk, 0, (int)Math.Min(chunk.Length, maxBytes + 1 - buffer.Length))) > 0)
            {
                buffer.Write(chunk, 0, read);
            }

            if (buffer.Length == 0) return new(null, $"{name} está vacío o no es un archivo normal.");
            return buffer.Length > maxBytes ? new(null, $"{name} es demasiado grande.") : new(buffer.ToArray(), null);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new(null, $"No se pudo leer {name}: {ex.Message}");
        }
    }

    public static string? ReadManifest(string dir, out JsonObject? manifest)
    {
        manifest = null;
        var read = ReadRegular(Path.Combine(dir, ManifestFile), MaxManifestBytes);
        if (read.Data is null) return read.Problem is { } p && p.StartsWith(ManifestFile, StringComparison.Ordinal) ? "El " + p : read.Problem;

        if (!ProfileJson.TryParseNode(read.Data, out var node, out var issue) || node is not JsonObject root)
        {
            return $"El manifest.json no se puede leer: {issue?.Message ?? "no es un objeto JSON."}";
        }

        manifest = root;
        return null;
    }

    public static string SourceId(string dir)
    {
        var name = Path.GetFileName(dir.TrimEnd(Path.DirectorySeparatorChar));
        return name.EndsWith(ProfileExtension, StringComparison.OrdinalIgnoreCase) ? name[..^ProfileExtension.Length] : name;
    }

    public static bool IsLink(string path) => new FileInfo(path).LinkTarget is not null;

    /// <summary>
    /// StreamDock's data folder: the explicit option, else the parent of the <c>profiles</c> folder being imported
    /// (or of the one that holds the single profile). Null when it cannot be told.
    /// </summary>
    public static string? ResolveDataPath(string sourcePath, StreamDockImportOptions options)
    {
        if (!string.IsNullOrWhiteSpace(options.DataPath)) return Path.GetFullPath(options.DataPath);

        var root = Path.GetFullPath(sourcePath).TrimEnd(Path.DirectorySeparatorChar);
        var folder = File.Exists(Path.Combine(root, ManifestFile)) ? Path.GetDirectoryName(root) : root;
        if (folder is null || !string.Equals(Path.GetFileName(folder), "profiles", StringComparison.OrdinalIgnoreCase)) return null;
        return Path.GetDirectoryName(folder);
    }

    /// <summary>True when <paramref name="path"/> is <paramref name="baseDir"/> or sits below it, after normalizing both.</summary>
    public static bool IsInside(string baseDir, string path)
    {
        var root = Path.GetFullPath(baseDir).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var full = Path.GetFullPath(path);
        return full.StartsWith(root, StringComparison.Ordinal);
    }

    /// <summary>
    /// Finds <paramref name="relative"/> under <paramref name="baseDir"/> matching each segment ignoring case, as the
    /// macOS file system does. Returns the real path of a file, or null.
    /// </summary>
    public static string? FindFile(string baseDir, string relative)
    {
        try
        {
            var current = baseDir;
            foreach (var segment in relative.Split('/', StringSplitOptions.RemoveEmptyEntries))
            {
                if (segment == ".") continue;
                var exact = Path.Combine(current, segment);
                if (File.Exists(exact) || Directory.Exists(exact))
                {
                    current = exact;
                    continue;
                }

                if (!Directory.Exists(current)) return null;
                var match = Directory.EnumerateFileSystemEntries(current)
                    .FirstOrDefault(e => string.Equals(Path.GetFileName(e), segment, StringComparison.OrdinalIgnoreCase));
                if (match is null) return null;
                current = match;
            }

            return File.Exists(current) ? current : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return null;
        }
    }

    /// <summary>
    /// True when the file or any folder between it and <paramref name="linkRoot"/> (which is not checked) is a symbolic link,
    /// or when the file is not below <paramref name="linkRoot"/> at all. To catch a link in the base folder itself, pass
    /// the folder that holds it.
    /// </summary>
    public static bool HasLinkBelow(string linkRoot, string file)
    {
        var root = Path.GetFullPath(linkRoot).TrimEnd(Path.DirectorySeparatorChar);
        if (!IsInside(root, file)) return true;
        if (new FileInfo(file).LinkTarget is not null) return true;

        var dir = Path.GetDirectoryName(Path.GetFullPath(file));
        while (dir is not null && dir.Length > root.Length && dir.StartsWith(root, StringComparison.Ordinal))
        {
            if (new DirectoryInfo(dir).LinkTarget is not null) return true;
            dir = Path.GetDirectoryName(dir);
        }

        return false;
    }
}
