using ReN4.Rendering;

namespace ReN4.Host.IconPacks;

public sealed record InstalledPack(
    string Id, string Name, string? Author, string? Version, string? Url, string? Description, int IconCount, string? IconFile, bool HasLicense);

public sealed record PackProblem(string Id, string Message);

public enum IconSearchType
{
    All,

    /// <summary>Still images.</summary>
    Icons,

    /// <summary>Animated images: GIF and animated WebP.</summary>
    Gifs,
}

public sealed record FoundIcon(string PackId, string PackName, string Path, string Name, bool Animated);

public sealed record IconSearchPage(int Total, int Offset, IReadOnlyList<FoundIcon> Items);

public sealed record IconPage(int Total, int Offset, IReadOnlyList<PackIcon> Icons);

/// <summary>Reads the packs installed for one user (<c>users/&lt;id&gt;/iconpacks</c>).</summary>
public sealed class IconPackStore(string packsDirectory)
{
    public const int MaxPageSize = 500;
    public const int DefaultPageSize = 100;

    /// <summary>Installed packs; one with errors goes to the problems list and does not stop the others.</summary>
    public (IReadOnlyList<InstalledPack> Packs, IReadOnlyList<PackProblem> Problems) List()
    {
        var packs = new List<InstalledPack>();
        var problems = new List<PackProblem>();
        if (!Directory.Exists(packsDirectory))
        {
            return (packs, problems);
        }

        foreach (var directory in Directory.EnumerateDirectories(packsDirectory).Order(StringComparer.Ordinal))
        {
            var id = Path.GetFileName(directory);
            if (!IconPackFormat.IsValidId(id))
            {
                continue;
            }

            var pack = Describe(id);
            if (pack.Error is not null)
            {
                problems.Add(new PackProblem(id, pack.Error));
            }
            else
            {
                packs.Add(pack.Value!);
            }
        }

        return (packs.OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ToList(), problems);
    }

    /// <summary>
    /// Images of every installed pack, or of <paramref name="pack"/>, that have all the words of <paramref name="query"/> or
    /// all those of <paramref name="alternative"/> (the same search in another language) in their name, tags, path or pack
    /// name. No case, no accents. Only the header of a WebP is read, to know whether it moves.
    /// </summary>
    public IconSearchPage SearchAll(
        string query, string alternative, IconSearchType type, string? pack, int offset, int limit, CancellationToken ct)
    {
        var items = new List<FoundIcon>();
        var total = 0;
        if (!Directory.Exists(packsDirectory)) return new IconSearchPage(total, offset, items);
        string[][] wanted = [.. new[] { query, alternative }.Select(Words).Where(words => words.Length > 0)];

        foreach (var directory in Directory.EnumerateDirectories(packsDirectory).Order(StringComparer.Ordinal))
        {
            var id = Path.GetFileName(directory);
            if (!IconPackFormat.IsValidId(id) || !string.IsNullOrEmpty(pack) && id != pack
                || new DirectoryInfo(directory).LinkTarget is not null) continue;

            PackContents contents;
            try
            {
                contents = IconPackFormat.Read(directory);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                continue;
            }

            if (contents.Manifest is not { } manifest || contents.Error is not null) continue;
            var packName = manifest.Name.Length > 0 ? manifest.Name : id;
            foreach (var icon in contents.Icons)
            {
                ct.ThrowIfCancellationRequested();
                if (wanted.Length > 0)
                {
                    var text = IconPackFormat.Normalize($"{packName} {icon.Name} {icon.Path} {string.Join(' ', icon.Tags)}");
                    if (!wanted.Any(words => words.All(word => text.Contains(word, StringComparison.Ordinal)))) continue;
                }

                var path = manifest.ImagesDirectory + "/" + icon.Path;
                bool? animated = type == IconSearchType.All ? null : IsAnimated(directory, path);
                if (animated is { } moves && moves != (type == IconSearchType.Gifs)) continue;
                if (total++ < offset || items.Count >= limit) continue;
                items.Add(new FoundIcon(id, packName, path, icon.Name, animated ?? IsAnimated(directory, path)));
            }
        }

        return new IconSearchPage(total, offset, items);

        static string[] Words(string text) => IconPackFormat.Normalize(text).Split(' ', StringSplitOptions.RemoveEmptyEntries);
    }

    private static bool IsAnimated(string packRoot, string relative)
    {
        if (!relative.EndsWith(".webp", StringComparison.OrdinalIgnoreCase)) return StillImage.IsAnimated(relative, []);
        try
        {
            if (IconPackImporter.ResolveFile(packRoot, relative) is not { Length: >= StillImage.HeaderBytes } file) return false;
            Span<byte> header = stackalloc byte[StillImage.HeaderBytes];
            using var stream = file.OpenRead();
            stream.ReadExactly(header);
            return StillImage.IsAnimated(relative, header);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    public bool Exists(string id) => IconPackFormat.IsValidId(id) && Directory.Exists(PackRoot(id));

    public (InstalledPack? Value, string? Error) Describe(string id)
    {
        var contents = IconPackFormat.Read(PackRoot(id));
        if (contents.Error is not null || contents.Manifest is not { } manifest)
        {
            return (null, contents.Error ?? "El pack no se pudo leer.");
        }

        var icon = manifest.Icon is not null && IconPackImporter.ResolveFile(PackRoot(id), manifest.Icon) is not null ? manifest.Icon : null;
        var license = manifest.License is not null && IconPackImporter.ResolveFile(PackRoot(id), manifest.License) is not null;
        return (new InstalledPack(
            id, manifest.Name.Length > 0 ? manifest.Name : id, manifest.Author, manifest.Version, manifest.Url, manifest.Description,
            contents.Icons.Count, icon, license), null);
    }

    /// <summary>
    /// Icons of a pack whose name or tags contain every word of <paramref name="query"/> (no case, no accents).
    /// Paths come back relative to the pack folder, ready for the <c>files</c> endpoint.
    /// </summary>
    public IconPage? Search(string id, string? query, int offset, int limit)
    {
        if (!Exists(id))
        {
            return null;
        }

        var contents = IconPackFormat.Read(PackRoot(id));
        if (contents.Manifest is not { } manifest)
        {
            return null;
        }

        var words = IconPackFormat.Normalize(query ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        IEnumerable<PackIcon> matches = contents.Icons;
        if (words.Length > 0)
        {
            matches = matches.Where(icon =>
            {
                var haystack = IconPackFormat.Normalize(icon.Name + " " + string.Join(' ', icon.Tags));
                return words.All(word => haystack.Contains(word, StringComparison.Ordinal));
            });
        }

        var all = matches.ToList();
        var page = all.Skip(Math.Max(offset, 0)).Take(Math.Clamp(limit, 1, MaxPageSize))
            .Select(icon => icon with { Path = manifest.ImagesDirectory + "/" + icon.Path })
            .ToList();
        return new IconPage(all.Count, Math.Max(offset, 0), page);
    }

    /// <summary>
    /// The file for the <c>files</c> endpoint: an image in the pack's images folder, or the pack icon. Anything else
    /// (the manifest, the licence, a path outside those) is not served.
    /// </summary>
    public FileInfo? FindImage(string id, string relative)
    {
        if (!Exists(id) || !IconPackFormat.IsSafeRelativePath(relative) || !IconPackFormat.IsImagePath(relative))
        {
            return null;
        }

        if (IconPackFormat.ReadManifest(PackRoot(id)) is not { } manifest)
        {
            return null;
        }

        var declared = relative.StartsWith(manifest.ImagesDirectory + "/", StringComparison.Ordinal)
            || string.Equals(relative, manifest.Icon, StringComparison.Ordinal);
        return declared ? IconPackImporter.ResolveFile(PackRoot(id), relative) : null;
    }

    public FileInfo? FindLicense(string id)
    {
        if (!Exists(id))
        {
            return null;
        }

        return IconPackFormat.ReadManifest(PackRoot(id))?.License is { } license ? IconPackImporter.ResolveFile(PackRoot(id), license) : null;
    }

    /// <summary>Found and deleted, not found, or a Spanish message when the folder could not be removed.</summary>
    public (bool Found, string? Error) Delete(string id)
    {
        if (!Exists(id))
        {
            return (false, null);
        }

        try
        {
            Directory.Delete(PackRoot(id), recursive: true);
            return (true, null);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return (true, "No se pudo borrar el pack: " + e.Message);
        }
    }

    private string PackRoot(string id) => Path.Combine(packsDirectory, id);
}
