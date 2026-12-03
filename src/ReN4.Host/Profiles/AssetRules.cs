namespace ReN4.Host.Profiles;

/// <summary>What the API accepts as an image path inside a profile folder, and what an image must look like.</summary>
public static class AssetRules
{
    public const int MaxPathLength = 200;

    private static readonly HashSet<string> Extensions = new(StringComparer.Ordinal)
    {
        ".png", ".jpg", ".jpeg", ".gif", ".webp", ".bmp",
    };

    // '%' is rejected too: an encoded separator that slipped through would otherwise become a literal file name.
    private static readonly char[] ForbiddenChars = ['\\', ':', '*', '?', '"', '<', '>', '|', '%'];

    /// <summary>Accepts only plain relative paths with an image extension; anything odd is rejected, not repaired.</summary>
    public static bool TryValidatePath(string? path, out string? error)
    {
        error = null;
        if (string.IsNullOrWhiteSpace(path))
        {
            error = "Falta la ruta de la imagen.";
        }
        else if (path.Length > MaxPathLength)
        {
            error = "La ruta de la imagen es demasiado larga.";
        }
        else if (path.Any(char.IsControl) || path.IndexOfAny(ForbiddenChars) >= 0)
        {
            error = "La ruta de la imagen tiene caracteres no permitidos.";
        }
        else if (path[0] is '/' or '~' || path.Split('/').Any(s => s.Length == 0 || s[0] == '.'))
        {
            error = "La ruta debe ser relativa, sin \"..\", sin segmentos vacíos ni archivos ocultos.";
        }
        else if (!Extensions.Contains(Path.GetExtension(path).ToLowerInvariant()))
        {
            error = "Solo se permiten imágenes png, jpg, jpeg, gif, webp y bmp.";
        }

        return error is null;
    }

    public static string ContentType(string path) => Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".png" => "image/png",
        ".jpg" or ".jpeg" => "image/jpeg",
        ".gif" => "image/gif",
        ".webp" => "image/webp",
        ".bmp" => "image/bmp",
        _ => "application/octet-stream",
    };

    /// <summary>Checks the magic bytes, so a file called .png cannot be anything else.</summary>
    public static bool HasValidSignature(string path, ReadOnlySpan<byte> data) => Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".png" => data.StartsWith<byte>([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]),
        ".jpg" or ".jpeg" => data.StartsWith<byte>([0xFF, 0xD8, 0xFF]),
        ".gif" => data.StartsWith("GIF87a"u8) || data.StartsWith("GIF89a"u8),
        ".webp" => data.Length >= 12 && data[..4].SequenceEqual("RIFF"u8) && data[8..12].SequenceEqual("WEBP"u8),
        ".bmp" => data.StartsWith("BM"u8),
        _ => false,
    };
}
