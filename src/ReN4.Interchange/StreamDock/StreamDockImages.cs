namespace ReN4.Interchange.StreamDock;

internal sealed record ImageProblem(string Code, string Text);

/// <summary>An image file that passed every check (inside its base folder, no links, not too big).</summary>
/// <param name="Suggested">File name to give the copy in the profile's <c>assets</c>.</param>
internal sealed record LocatedImage(string File, string Suggested);

/// <summary>Neither set: the image does not exist anywhere that was searched.</summary>
internal sealed record LocateResult(LocatedImage? Image, ImageProblem? Problem);

internal sealed record LoadedImage(string FileName, byte[] Bytes);

/// <summary>
/// Finds the image an action refers to. Profile images live in <c>Images/</c> of the page and of the root;
/// everything else is relative to the folder of the plugin that implements the action, or absolute inside
/// StreamDock's data folder. Every path is normalized and must stay inside its base folder.
/// </summary>
internal sealed class StreamDockImages(string? dataPath, StreamDockPlugins plugins)
{
    private static readonly string[] ImageExtensions = [".png", ".jpg", ".jpeg", ".gif"];

    /// <summary>True once a lookup reached for plugins that are not installed here.</summary>
    public bool PluginsMissing { get; private set; }

    public IReadOnlyList<PluginAction> PluginActions(string uuid)
    {
        var declared = plugins.Find(uuid);
        if (declared.Count == 0 && !plugins.HasAny) PluginsMissing = true;
        return declared;
    }

    public LocateResult Locate(string reference, IReadOnlyList<string> profileImageDirs, string? uuid)
    {
        var name = reference.Trim().Replace('\\', '/');
        if (name.Length == 0) return new(null, null);

        var ext = Path.GetExtension(name).ToLowerInvariant();
        if (ext == ".svg")
        {
            return Problem("streamdock.image-svg", $"La imagen \"{name}\" es SVG, un formato que reN4 no soporta, y se omitió.");
        }

        var absolute = name[0] is '/' or '~' || (name.Length >= 2 && name[1] == ':');
        if (name.Contains('\0') || name.Split('/').Any(s => s == "..") || (absolute && name[0] == '~'))
        {
            return Problem("streamdock.image-path", $"La imagen \"{name}\" tiene una ruta no permitida y se omitió.");
        }

        if (absolute)
        {
            string full;
            try
            {
                full = Path.GetFullPath(name);
            }
            catch (ArgumentException)
            {
                return Problem("streamdock.image-path", $"La imagen \"{name}\" tiene una ruta no permitida y se omitió.");
            }

            if (dataPath is null) return Outside(name);

            if (!StreamDockFiles.IsInside(dataPath, full))
            {
                // A copy or backup of the folder keeps the absolute paths of the machine it came from: what follows
                // ".../HotSpot/StreamDock/" is looked up in this data folder instead.
                var marker = full.IndexOf(CopyMarker, StringComparison.Ordinal);
                if (marker < 0) return Outside(name);

                var rest = full[(marker + CopyMarker.Length)..];
                var remapped = Path.GetFullPath(Path.Combine(dataPath, rest));
                if (rest.Length == 0 || !StreamDockFiles.IsInside(dataPath, remapped)) return Outside(name);
                full = remapped;
            }

            var relative = Path.GetRelativePath(dataPath, full).Replace('\\', '/');
            return Search(dataPath, dataPath, relative, ext, Path.GetFileName(full)) ?? new(null, null);
        }

        var inImages = name.StartsWith("Images/", StringComparison.OrdinalIgnoreCase) ? name["Images/".Length..] : name;
        foreach (var dir in profileImageDirs)
        {
            // The folder that holds Images is the link root, so an Images folder that is itself a link is caught.
            if (Search(dir, Path.GetDirectoryName(dir) ?? dir, inImages, ext, Path.GetFileName(inImages)) is { } hit) return hit;
        }

        if (uuid is not null)
        {
            foreach (var plugin in PluginActions(uuid))
            {
                if (Search(plugin.PluginDir, PluginRoot(plugin), name, ext, name.Replace('/', '-')) is { } hit) return hit;
            }
        }

        return new(null, null);
    }

    /// <summary>Same lookup for a plugin's own default image: relative to that plugin only.</summary>
    public LocateResult LocateInPlugin(PluginAction plugin, string reference)
    {
        var name = reference.Trim().Replace('\\', '/');
        if (name.Length == 0 || name[0] is '/' or '~' || name.Split('/').Any(s => s == ".." || s.Contains('\0')))
        {
            return new(null, null);
        }

        var ext = Path.GetExtension(name).ToLowerInvariant();
        return ext == ".svg" ? new(null, null) : Search(plugin.PluginDir, PluginRoot(plugin), name, ext, name.Replace('/', '-')) ?? new(null, null);
    }

    private const string CopyMarker = "/HotSpot/StreamDock/";

    private static LocateResult Outside(string name) =>
        Problem("streamdock.image-path", $"La imagen \"{name}\" está fuera de la carpeta de datos de StreamDock y se omitió.");

    private static LocateResult Problem(string code, string text) => new(null, new ImageProblem(code, text));

    private static string PluginRoot(PluginAction plugin) => Path.GetDirectoryName(plugin.PluginDir) ?? plugin.PluginDir;

    private static LocateResult? Search(string baseDir, string linkRoot, string relative, string ext, string suggested)
    {
        var known = ext is ".mbg" || ImageExtensions.Contains(ext);
        var tries = known ? [relative] : new[] { relative }.Concat(ImageExtensions.Select(e => relative + e)).ToArray();
        foreach (var attempt in tries)
        {
            var file = StreamDockFiles.FindFile(baseDir, attempt);
            if (file is null) continue;

            var shown = Path.GetFileName(file);
            if (!StreamDockFiles.IsInside(baseDir, file) || StreamDockFiles.HasLinkBelow(linkRoot, file))
            {
                return Problem("streamdock.image-rejected", $"La imagen \"{shown}\" es un enlace o queda fuera de su carpeta y se omitió.");
            }

            // A FIFO or a device also reports length 0: it is never opened.
            var length = new FileInfo(file).Length;
            if (length == 0)
            {
                return Problem("streamdock.image-rejected", $"La imagen \"{shown}\" está vacía o no es un archivo normal y se omitió.");
            }

            if (length > StreamDockFiles.MaxImageBytes)
            {
                return Problem("streamdock.image-rejected", $"La imagen \"{shown}\" es demasiado grande (más de 32 MB) y se omitió.");
            }

            var extension = Path.GetExtension(file);
            var name = known ? suggested : suggested + extension;
            return new LocateResult(new LocatedImage(file, name), null);
        }

        return null;
    }

    public (LoadedImage? Image, ImageProblem? Problem) Load(LocatedImage located)
    {
        var read = StreamDockFiles.ReadRegular(located.File, StreamDockFiles.MaxImageBytes);
        if (read.Data is not { } bytes)
        {
            return (null, new ImageProblem("streamdock.image-rejected", $"La imagen \"{Path.GetFileName(located.File)}\" no se importó: {read.Problem}"));
        }

        if (!string.Equals(Path.GetExtension(located.File), ".mbg", StringComparison.OrdinalIgnoreCase))
        {
            return (new LoadedImage(located.Suggested, bytes), null);
        }

        var gif = MbgDecoder.Decode(bytes);
        var stem = Path.GetFileNameWithoutExtension(located.Suggested);
        return gif is null
            ? (null, new ImageProblem("streamdock.mbg",
                $"La imagen \"{Path.GetFileName(located.File)}\" (formato .mbg de StreamDock) no se pudo decodificar como un GIF completo; la tecla quedó sin icono."))
            : (new LoadedImage(stem + ".gif", gif), null);
    }
}
