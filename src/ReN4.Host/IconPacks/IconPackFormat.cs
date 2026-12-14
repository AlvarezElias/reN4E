using System.Globalization;
using System.Text;
using System.Text.Json;
using ReN4.Host.Profiles;

namespace ReN4.Host.IconPacks;

public sealed record PackManifest(
    string Name, string? Version, string? Description, string? Author, string? Url, string? Icon, string? License, string ImagesDirectory);

/// <param name="Path">Relative to the images folder, with <c>/</c> separators.</param>
public sealed record PackIcon(string Path, string Name, IReadOnlyList<string> Tags);

/// <summary>A pack entry that was left out, and why. <see cref="Item"/> is null when it is about the whole pack.</summary>
public sealed record PackNote(string? Item, string Reason);

public sealed record PackContents(PackManifest? Manifest, IReadOnlyList<PackIcon> Icons, bool HasIconsFile, string? Error, IReadOnlyList<PackNote> Notes);

/// <summary>Reads the <c>.sdIconPack</c> format (docs/formato-streamdock.md): <c>manifest.json</c>, <c>icons.json</c> and the images folder.</summary>
public static class IconPackFormat
{
    public const string ManifestFile = "manifest.json";
    public const string IconsFile = "icons.json";
    public const string DefaultImagesDirectory = "icons";
    public const int MaxManifestBytes = 1024 * 1024;
    public const int MaxIconsFileBytes = 16 * 1024 * 1024;
    public const int MaxLicenseBytes = 1024 * 1024;
    public const int MaxNameLength = 120;
    public const int MaxTagLength = 60;
    public const int MaxTags = 50;

    private static readonly HashSet<string> ImageExtensions = new(StringComparer.Ordinal) { ".png", ".jpg", ".jpeg", ".gif", ".webp" };

    private static readonly char[] ForbiddenChars = ['\\', ':', '*', '?', '"', '<', '>', '|', '%'];

    /// <summary>Pack id from a folder name: no extension, lower case, only <c>a-z 0-9 . -</c>. Null when nothing is left.</summary>
    public static string? IdFromFolderName(string folderName)
    {
        var name = folderName.EndsWith(".sdIconPack", StringComparison.OrdinalIgnoreCase) ? folderName[..^".sdIconPack".Length] : folderName;
        var builder = new StringBuilder();
        foreach (var c in Normalize(name))
        {
            var ok = c is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '.';
            if (ok) builder.Append(c);
            else if (builder.Length > 0 && builder[^1] != '-') builder.Append('-');
        }

        var id = builder.ToString();
        while (id.Contains("..", StringComparison.Ordinal))
        {
            id = id.Replace("..", ".", StringComparison.Ordinal);
        }

        id = id.Replace(".-", "-", StringComparison.Ordinal).Replace("-.", "-", StringComparison.Ordinal).Trim('-', '.');
        if (id.Length > 64) id = id[..64].Trim('-', '.');
        return id.Length == 0 ? null : id;
    }

    public static bool IsValidId(string? id) =>
        !string.IsNullOrEmpty(id) && id.Length <= 64 && id[0] is not ('.' or '-') && id.All(c => c is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '.' or '-')
        && !id.Contains("..", StringComparison.Ordinal);

    public static bool IsImagePath(string path) => ImageExtensions.Contains(System.IO.Path.GetExtension(path).ToLowerInvariant());

    /// <summary>A plain relative path: no <c>..</c>, no empty or hidden segments, no odd characters. Anything else is rejected, not repaired.</summary>
    public static bool IsSafeRelativePath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || path.Length > AssetRules.MaxPathLength)
        {
            return false;
        }

        if (path.Any(char.IsControl) || path.IndexOfAny(ForbiddenChars) >= 0 || path[0] is '/' or '~')
        {
            return false;
        }

        return path.Split('/').All(s => s.Length > 0 && s[0] != '.' && s == s.TrimEnd());
    }

    // The app runs with invariant globalization, where string normalization does not decompose accents: fold them by table.
    private static readonly Dictionary<char, string> Folds = BuildFolds();

    private static Dictionary<char, string> BuildFolds()
    {
        var folds = new Dictionary<char, string>();
        string[] groups =
        [
            "aàáâãäåāăą", "cçćĉċč", "dďđ", "eèéêëēĕėęě", "gĝğġģ", "hĥħ", "iìíîïĩīĭįı", "jĵ", "kķ", "lĺļľŀł",
            "nñńņňŉ", "oòóôõöøōŏő", "rŕŗř", "sśŝşš", "tţťŧ", "uùúûüũūŭůűų", "wŵ", "yýÿŷ", "zźżž",
        ];
        foreach (var group in groups)
        {
            foreach (var c in group[1..])
            {
                folds[c] = group[0].ToString();
            }
        }

        folds['ß'] = "ss";
        folds['æ'] = "ae";
        folds['œ'] = "oe";
        return folds;
    }

    /// <summary>Lower case without accents: what the search compares.</summary>
    public static string Normalize(string text)
    {
        var builder = new StringBuilder(text.Length);
        foreach (var c in text)
        {
            var lower = char.ToLowerInvariant(c);
            if (Folds.TryGetValue(lower, out var folded))
            {
                builder.Append(folded);
            }
            else if (CharUnicodeInfo.GetUnicodeCategory(lower) != UnicodeCategory.NonSpacingMark)
            {
                // A combining accent (text typed as letter + mark) is dropped; the letter stays.
                builder.Append(lower);
            }
        }

        return builder.ToString();
    }

    /// <summary>
    /// Reads a pack folder (the original or an installed copy). It only parses: whether the files exist and are safe
    /// is checked by whoever copies them. Without <c>icons.json</c> the images folder is listed.
    /// </summary>
    public static PackContents Read(string packRoot)
    {
        var notes = new List<PackNote>();
        var (manifest, error) = ReadManifest(packRoot, notes);
        if (manifest is null)
        {
            return new PackContents(null, [], false, error, notes);
        }

        var iconsPath = System.IO.Path.Combine(packRoot, IconsFile);
        var hasIconsFile = File.Exists(iconsPath);
        List<PackIcon> icons;
        try
        {
            icons = hasIconsFile
                ? ReadIconsFile(iconsPath, notes)
                : ListImages(System.IO.Path.Combine(packRoot, manifest.ImagesDirectory.Replace('/', System.IO.Path.DirectorySeparatorChar)));
        }
        catch (JsonException)
        {
            return new PackContents(manifest, [], hasIconsFile, "icons.json no es un JSON válido.", notes);
        }
        catch (IOException e)
        {
            return new PackContents(manifest, [], hasIconsFile, "No se pudo leer la lista de iconos: " + e.Message, notes);
        }

        return new PackContents(manifest, icons, hasIconsFile, null, notes);
    }

    /// <summary>Only <c>manifest.json</c>. What the file endpoint needs: it must not parse a list of thousands of icons per image.</summary>
    public static PackManifest? ReadManifest(string packRoot) => ReadManifest(packRoot, []).Manifest;

    private static (PackManifest? Manifest, string? Error) ReadManifest(string packRoot, List<PackNote> notes)
    {
        var manifestPath = System.IO.Path.Combine(packRoot, ManifestFile);
        if (!File.Exists(manifestPath))
        {
            return (null, "Falta manifest.json.");
        }

        PackManifest manifest;
        try
        {
            using var document = JsonDocument.Parse(ReadRegularFile(manifestPath, MaxManifestBytes), new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                return (null, "manifest.json no es un objeto JSON.");
            }

            var root = document.RootElement;
            var images = Text(root, "Images", 4096) ?? DefaultImagesDirectory;
            if (!IsSafeRelativePath(images))
            {
                return (null, "La carpeta de imágenes del manifiesto no es válida.");
            }

            var icon = Text(root, "Icon", 4096);
            if (icon is not null && (!IsSafeRelativePath(icon) || !IsImagePath(icon)))
            {
                notes.Add(new PackNote(icon, "El icono del pack no es una ruta o un formato permitido."));
                icon = null;
            }

            var license = Text(root, "License", 4096);
            if (license is not null && (!IsSafeRelativePath(license) || IsImagePath(license)))
            {
                notes.Add(new PackNote(license, "La licencia no es una ruta permitida (debe ser un archivo de texto)."));
                license = null;
            }

            var url = Text(root, "URL", 500);
            manifest = new PackManifest(
                Text(root, "Name", MaxNameLength) ?? "",
                Text(root, "Version", 60),
                Text(root, "Description", 1000),
                Text(root, "Author", MaxNameLength),
                // Shown as a link in the editor: only web addresses, never javascript: or similar.
                url is not null && (url.StartsWith("https://", StringComparison.OrdinalIgnoreCase) || url.StartsWith("http://", StringComparison.OrdinalIgnoreCase)) ? url : null,
                icon,
                license,
                images);
        }
        catch (JsonException)
        {
            return (null, "manifest.json no es un JSON válido.");
        }
        catch (IOException e)
        {
            return (null, "No se pudo leer manifest.json: " + e.Message);
        }

        return (manifest, null);
    }

    /// <summary>
    /// Reads a small file only if it is a regular, non-empty one within the limit. A FIFO or device reports length 0 and
    /// opening it could block forever, so it is refused before it is opened.
    /// </summary>
    private static byte[] ReadRegularFile(string path, int maxBytes)
    {
        var info = new FileInfo(path);
        if (!info.Exists || info.Length == 0)
        {
            throw new IOException($"{info.Name} está vacío o no es un archivo normal.");
        }

        if (info.Length > maxBytes)
        {
            throw new IOException($"{info.Name} es demasiado grande.");
        }

        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        var data = new byte[(int)Math.Min(stream.Length, maxBytes)];
        stream.ReadExactly(data);
        return data;
    }

    private static List<PackIcon> ReadIconsFile(string path, List<PackNote> notes)
    {
        using var document = JsonDocument.Parse(ReadRegularFile(path, MaxIconsFileBytes), new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
        if (document.RootElement.ValueKind != JsonValueKind.Array)
        {
            throw new JsonException("icons.json debe ser una lista.");
        }

        var icons = new List<PackIcon>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var index = 0;
        foreach (var entry in document.RootElement.EnumerateArray())
        {
            index++;
            var iconPath = entry.ValueKind == JsonValueKind.Object ? Text(entry, "path", 4096) : null;
            if (iconPath is null || !IsSafeRelativePath(iconPath) || !IsImagePath(iconPath))
            {
                notes.Add(new PackNote(iconPath ?? $"#{index}", "La ruta del icono no es válida o su formato no está permitido (PNG, JPG, GIF o WebP)."));
                continue;
            }

            if (!seen.Add(iconPath))
            {
                continue;
            }

            var name = Text(entry, "name", MaxNameLength) ?? System.IO.Path.GetFileNameWithoutExtension(iconPath);
            icons.Add(new PackIcon(iconPath, name, Tags(entry)));
        }

        return icons;
    }

    private static List<PackIcon> ListImages(string imagesDirectory)
    {
        if (!Directory.Exists(imagesDirectory))
        {
            return [];
        }

        var icons = new List<PackIcon>();
        foreach (var file in Directory.EnumerateFiles(imagesDirectory).Select(System.IO.Path.GetFileName).Order(StringComparer.Ordinal))
        {
            if (file is not null && IsSafeRelativePath(file) && IsImagePath(file))
            {
                icons.Add(new PackIcon(file, System.IO.Path.GetFileNameWithoutExtension(file), []));
            }
        }

        return icons;
    }

    private static List<string> Tags(JsonElement entry)
    {
        var tags = new List<string>();
        if (TryGet(entry, "tags", out var element) && element.ValueKind == JsonValueKind.Array)
        {
            foreach (var tag in element.EnumerateArray())
            {
                if (tag.ValueKind == JsonValueKind.String && tag.GetString()?.Trim() is { Length: > 0 } text && tags.Count < MaxTags)
                {
                    tags.Add(text.Length > MaxTagLength ? text[..MaxTagLength] : text);
                }
            }
        }

        return tags;
    }

    /// <summary>A trimmed, length-limited string property (case-insensitive name), or null.</summary>
    private static string? Text(JsonElement element, string name, int maxLength)
    {
        if (!TryGet(element, name, out var value) || value.ValueKind != JsonValueKind.String)
        {
            return null;
        }

        var text = value.GetString()?.Trim();
        if (string.IsNullOrEmpty(text))
        {
            return null;
        }

        return text.Length > maxLength ? text[..maxLength] : text;
    }

    private static bool TryGet(JsonElement element, string name, out JsonElement value)
    {
        foreach (var property in element.EnumerateObject())
        {
            if (string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                value = property.Value;
                return true;
            }
        }

        value = default;
        return false;
    }
}
