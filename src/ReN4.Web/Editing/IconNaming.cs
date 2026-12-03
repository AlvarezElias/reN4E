using System.Security.Cryptography;

namespace ReN4.Web.Editing;

/// <summary>Where an uploaded image goes inside the profile folder.</summary>
public static class IconNaming
{
    public static readonly string[] Extensions = [".png", ".jpg", ".jpeg", ".gif", ".webp", ".bmp"];

    public const string Accept = ".png,.jpg,.jpeg,.gif,.webp,.bmp,image/png,image/jpeg,image/gif,image/webp,image/bmp";

    /// <summary>
    /// <c>assets/&lt;name&gt;-&lt;hash&gt;.&lt;ext&gt;</c>. The hash comes from the content, so uploading the same picture twice
    /// reuses the file and a different picture never overwrites an icon another key is using.
    /// Returns null for an extension the host would refuse.
    /// </summary>
    public static string? PathFor(string fileName, ReadOnlySpan<byte> data)
    {
        var extension = Path.GetExtension(fileName).ToLowerInvariant();
        if (!Extensions.Contains(extension)) return null;
        var stem = IdGenerator.Slug(Path.GetFileNameWithoutExtension(fileName), "icono");
        if (stem.Length > 32) stem = stem[..32].Trim('-');
        var hash = Convert.ToHexString(SHA256.HashData(data))[..8].ToLowerInvariant();
        return $"assets/{stem}-{hash}{extension}";
    }

    public static bool IsGif(string? path) => path?.EndsWith(".gif", StringComparison.OrdinalIgnoreCase) == true;

    public static bool IsAnimatable(string? path) =>
        IsGif(path) || path?.EndsWith(".webp", StringComparison.OrdinalIgnoreCase) == true;
}
