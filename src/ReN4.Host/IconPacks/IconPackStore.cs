namespace ReN4.Host.IconPacks;

public sealed record InstalledPack(
    string Id, string Name, string? Author, string? Version, string? Url, string? Description, int IconCount, string? IconFile, bool HasLicense);

public sealed record PackProblem(string Id, string Message);

public sealed record GifEntry(string PackId, string PackName, string Path, string Name);

public sealed record GifPage(int Total, IReadOnlyList<GifEntry> Items);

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

    /// <summary>Search all installed packs without opening image files or collecting unbounded results.</summary>
    public GifPage SearchGifs(string query, int offset, int limit, CancellationToken ct)
    {
        var items = new List<GifEntry>();
        if (!Directory.Exists(packsDirectory)) return new GifPage(0, items);
        var words = IconPackFormat.Normalize(query).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var count = 0;
        foreach (var directory in Directory.EnumerateDirectories(packsDirectory).Order(StringComparer.Ordinal))
        {
            ct.ThrowIfCancellationRequested();
            var id = Path.GetFileName(directory);
            if (!IconPackFormat.IsValidId(id) || new DirectoryInfo(directory).LinkTarget is not null) continue;
            var contents = IconPackFormat.Read(directory);
            if (contents.Manifest is not { } manifest || contents.Error is not null) continue;
            foreach (var icon in contents.Icons)
            {
                if (!icon.Path.EndsWith(".gif", StringComparison.OrdinalIgnoreCase)) continue;
                var text = IconPackFormat.Normalize($"{manifest.Name} {icon.Name} {icon.Path} {string.Join(' ', icon.Tags)}");
                if (!words.All(word => text.Contains(word, StringComparison.Ordinal))) continue;
                if (count++ < offset || items.Count >= limit) continue;
                items.Add(new GifEntry(id, manifest.Name, manifest.ImagesDirectory + "/" + icon.Path, icon.Name));
            }
        }
        return new GifPage(count, items);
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
