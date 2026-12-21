using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using ReN4.Host.IconPacks;
using ReN4.Storage;

namespace ReN4.Host.OnlineIcons;

public sealed record SavedOnlineIcon(string PackId, string Path);

/// <summary>
/// Saves icons drawn from an online collection into the local pack <c>iconify-&lt;prefix&gt;</c> (the same <c>.sdIconPack</c> format
/// as an imported pack, with the collection's licence next to the images). Same limits and the same all-or-nothing writes as
/// <see cref="IconPackImporter"/>, and the same gate, so an import or a delete never overlaps with a save.
/// </summary>
public static partial class OnlineIconPackWriter
{
    public const string PackPrefix = "iconify-";
    public const string DefaultColor = "#ffffff";
    private const string ImagesDirectory = "icons";
    private const string LicenseFile = "license.txt";

    [GeneratedRegex("^#?([0-9a-fA-F]{3}|[0-9a-fA-F]{6})$")]
    private static partial Regex ColorPattern();

    /// <summary>Normalises <c>f00</c>, <c>#F00</c> or <c>#ff0000</c> to <c>#ff0000</c>. Null when it is not a colour.</summary>
    public static string? NormalizeColor(string? color)
    {
        if (color is null)
        {
            return DefaultColor;
        }

        var match = ColorPattern().Match(color.Trim());
        if (!match.Success)
        {
            return null;
        }

        var hex = match.Groups[1].Value.ToLowerInvariant();
        return "#" + (hex.Length == 3 ? string.Concat(hex.Select(c => new string(c, 2))) : hex);
    }

    public static string PackId(string prefix) => PackPrefix + prefix;

    public static string FileName(string name, string color) => $"{name}-{color.TrimStart('#')}.png";

    public static async Task<OnlineResult<SavedOnlineIcon>> SaveAsync(
        string packsDirectory, RemoteCollection collection, string name, string color, byte[] imageData, TimeProvider clock, CancellationToken ct)
    {
        await IconPackImporter.Gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            return await Task.Run(() => Save(packsDirectory, collection, name, color, imageData, clock), ct).ConfigureAwait(false);
        }
        finally
        {
            IconPackImporter.Gate.Release();
        }
    }

    private static OnlineResult<SavedOnlineIcon> Save(
        string packsDirectory, RemoteCollection collection, string name, string color, byte[] imageData, TimeProvider clock)
    {
        var id = PackId(collection.Prefix);
        if (!IconPackFormat.IsValidId(id))
        {
            return OnlineResult<SavedOnlineIcon>.Fail(OnlineFailure.Invalid, "El nombre de la colección no es válido.");
        }

        var file = FileName(name, color);
        if (imageData.AsSpan().StartsWith("RIFF"u8)) file = Path.ChangeExtension(file, ".webp");
        var relative = ImagesDirectory + "/" + file;
        var root = Path.Combine(packsDirectory, id);
        try
        {
            Directory.CreateDirectory(packsDirectory);
            var icon = new PackIcon(file, name, [collection.Prefix, color]);
            return Directory.Exists(root) ? Append(root, collection.Prefix, icon, imageData, relative, id) : Create(packsDirectory, root, collection, icon, imageData, clock, id, relative);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // The exception message carries absolute paths of the user's folders: it stays out of the answer.
            return OnlineResult<SavedOnlineIcon>.Fail(OnlineFailure.Storage, "No se pudo guardar el icono en el disco.");
        }
    }

    private static OnlineResult<SavedOnlineIcon> Create(
        string packsDirectory, string root, RemoteCollection collection, PackIcon icon, byte[] imageData, TimeProvider clock, string id, string relative)
    {
        var temporary = Path.Combine(packsDirectory, ".tmp-" + Guid.NewGuid().ToString("N"));
        DataPaths.CreateOwnerOnlyDirectory(temporary);
        try
        {
            DataPaths.CreateOwnerOnlyDirectory(Path.Combine(temporary, ImagesDirectory));
            WriteBytes(Path.Combine(temporary, ImagesDirectory, icon.Path), imageData);
            WriteText(Path.Combine(temporary, IconPackFormat.ManifestFile), Manifest(collection));
            WriteText(Path.Combine(temporary, LicenseFile), License(collection, clock.GetUtcNow()));
            IconPackImporter.WriteIconsFile(Path.Combine(temporary, IconPackFormat.IconsFile), [icon]);
            Directory.Move(temporary, root);
            return OnlineResult<SavedOnlineIcon>.Ok(new SavedOnlineIcon(id, relative));
        }
        finally
        {
            IconPackImporter.TryDelete(temporary);
        }
    }

    private static OnlineResult<SavedOnlineIcon> Append(string root, string prefix, PackIcon icon, byte[] imageData, string relative, string id)
    {
        // Only a pack this feature made (its manifest points at the collection page) is extended: an imported pack that
        // happens to have the same id keeps its own files and licence.
        var contents = IconPackFormat.Read(root);
        if (contents.Error is not null || contents.Manifest is not { } manifest
            || manifest.Url != CollectionUrl(prefix) || manifest.ImagesDirectory != ImagesDirectory)
        {
            return OnlineResult<SavedOnlineIcon>.Fail(OnlineFailure.Conflict, $"Ya hay un pack {id} que no viene de Iconify.");
        }

        var icons = contents.Icons.ToList();
        var known = icons.FindIndex(i => i.Path == icon.Path);
        var limits = IconPackLimits.Default;
        if (known < 0 && icons.Count >= limits.MaxIcons)
        {
            return OnlineResult<SavedOnlineIcon>.Fail(OnlineFailure.Invalid, $"El pack ya tiene el máximo de {limits.MaxIcons} iconos.");
        }

        var imagesPath = Path.Combine(root, ImagesDirectory);
        var used = Directory.Exists(imagesPath) ? new DirectoryInfo(imagesPath).EnumerateFiles().Sum(f => f.Length) : 0;
        if (used + imageData.Length > limits.MaxPackBytes)
        {
            return OnlineResult<SavedOnlineIcon>.Fail(OnlineFailure.Invalid, "El pack superaría el tamaño máximo permitido.");
        }

        Directory.CreateDirectory(imagesPath);
        var target = Path.Combine(imagesPath, icon.Path);
        var temporaryImage = Path.Combine(root, ".tmp-" + Guid.NewGuid().ToString("N") + Path.GetExtension(icon.Path));
        var temporaryList = Path.Combine(root, ".tmp-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            WriteBytes(temporaryImage, imageData);
            if (known < 0)
            {
                icons.Add(icon);
            }

            IconPackImporter.WriteIconsFile(temporaryList, icons);
            // The image goes first: the list never names a file that is not there.
            File.Move(temporaryImage, target, overwrite: true);
            File.Move(temporaryList, Path.Combine(root, IconPackFormat.IconsFile), overwrite: true);
            return OnlineResult<SavedOnlineIcon>.Ok(new SavedOnlineIcon(id, relative));
        }
        finally
        {
            File.Delete(temporaryImage);
            File.Delete(temporaryList);
        }
    }

    private static string Manifest(RemoteCollection collection)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
        {
            writer.WriteStartObject();
            writer.WriteString("Name", $"{collection.Name} (Iconify)");
            if (collection.AuthorName is not null)
            {
                writer.WriteString("Author", collection.AuthorName);
            }

            writer.WriteString("Description", $"Iconos de la colección {collection.Name}, descargados de Iconify.");
            writer.WriteString("URL", CollectionUrl(collection.Prefix));
            writer.WriteString("License", LicenseFile);
            writer.WriteString("Images", ImagesDirectory);
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    public static string CollectionUrl(string prefix) => $"https://icon-sets.iconify.design/{prefix}/";

    private static string License(RemoteCollection collection, DateTimeOffset now)
    {
        var text = new StringBuilder();
        text.AppendLine($"Colección: {collection.Name} ({collection.Prefix})");
        text.AppendLine($"Autor: {collection.AuthorName ?? "no indicado"}");
        if (collection.AuthorUrl is not null)
        {
            text.AppendLine($"Sitio del autor: {collection.AuthorUrl}");
        }

        text.AppendLine($"Licencia: {collection.LicenseTitle ?? collection.LicenseSpdx} ({collection.LicenseSpdx})");
        if (collection.LicenseUrl is not null)
        {
            text.AppendLine($"Texto de la licencia: {collection.LicenseUrl}");
        }

        text.AppendLine($"Origen: {CollectionUrl(collection.Prefix)}");
        text.AppendLine($"Descargado de Iconify (https://iconify.design) el {now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}.");
        text.AppendLine("Los iconos se dibujan con el color elegido; el diseño sigue siendo de su autor y rige la licencia de arriba.");
        return text.ToString();
    }

    private static void WriteBytes(string path, byte[] data)
    {
        File.WriteAllBytes(path, data);
        DataPaths.RestrictFilePath(path);
    }

    private static void WriteText(string path, string text)
    {
        File.WriteAllText(path, text, new UTF8Encoding(false));
        DataPaths.RestrictFilePath(path);
    }
}
