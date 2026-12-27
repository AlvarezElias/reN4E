using SkiaSharp;

namespace ReN4.Rendering;

/// <summary>The still thumbnail of an image: what the editor shows until the user points at an animation.</summary>
public static class StillImage
{
    public const int MaxSide = 128;

    /// <summary>Bytes that <see cref="IsAnimated"/> needs from the start of a file.</summary>
    public const int HeaderBytes = 21;

    /// <summary>
    /// Every GIF counts as animated. A WebP does when its extended header says so: reading the flag is enough and no frame
    /// is decoded.
    /// </summary>
    public static bool IsAnimated(string fileName, ReadOnlySpan<byte> header) => Path.GetExtension(fileName).ToLowerInvariant() switch
    {
        ".gif" => true,
        ".webp" => header.Length >= HeaderBytes && header[..4].SequenceEqual("RIFF"u8) && header[8..16].SequenceEqual("WEBPVP8X"u8)
            && (header[20] & 0x02) != 0,
        _ => false,
    };

    /// <summary>The first frame as a PNG no larger than <see cref="MaxSide"/>. Sizes are checked before pixels are allocated.</summary>
    public static RenderResult<byte[]> Png(byte[] data, ImageLimits? limits = null)
    {
        try
        {
            var decoded = ImageLoader.Decode(data, limits);
            if (!decoded.IsSuccess) return RenderResult<byte[]>.Fail(decoded.Error!);
            using var source = decoded.Value!;

            var scale = Math.Min(1f, (float)MaxSide / Math.Max(source.Width, source.Height));
            var (width, height) = (Math.Max(1, (int)MathF.Round(source.Width * scale)), Math.Max(1, (int)MathF.Round(source.Height * scale)));
            using var surface = SKSurface.Create(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Premul));
            using var image = SKImage.FromBitmap(source);
            surface.Canvas.Clear(SKColors.Transparent);
            surface.Canvas.DrawImage(image, SKRect.Create(width, height), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
            using var result = surface.Snapshot();
            using var encoded = result.Encode(SKEncodedImageFormat.Png, 100);
            return RenderResult<byte[]>.Ok(encoded.ToArray());
        }
        catch (Exception)
        {
            // Packs and profiles can bring hostile files: whatever the decoder throws, the answer is a message.
            return RenderResult<byte[]>.Fail("No se pudo leer la imagen: archivo dañado.");
        }
    }
}
