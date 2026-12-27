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

    /// <summary>
    /// A frame as a PNG no larger than <see cref="MaxSide"/>: the first one, or, when an animation starts blank, one with its
    /// drawing. Sizes are checked before pixels are allocated.
    /// </summary>
    public static RenderResult<byte[]> Png(byte[] data, ImageLimits? limits = null)
    {
        try
        {
            var decoded = ImageLoader.Decode(data, limits);
            if (!decoded.IsSuccess) return RenderResult<byte[]>.Fail(decoded.Error!);
            using var first = decoded.Value!;
            using var drawn = Drawn(first, data, limits);
            var source = drawn ?? first;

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

    // Icons that draw themselves (Line MD) start empty, so the first frame would leave an empty thumbnail. Null keeps it.
    private static SKBitmap? Drawn(SKBitmap first, byte[] data, ImageLimits? limits)
    {
        // A frame that already covers a good part of the image is a drawing: the rest of the frames are not even decoded.
        if (Ink(first) >= first.Width * first.Height / 4) return null;
        // With a single frame there is nothing else to choose.
        if (AnimationFrames.Count(data, (limits ?? ImageLimits.Default).MaxFrames) is not > 1) return null;
        var decoded = AnimatedImage.Decode(data, limits);
        // Too large or too long to decode whole: the first frame is still better than no thumbnail.
        if (!decoded.IsSuccess) return null;
        using var animation = decoded.Value!;
        var ink = animation.Frames.Select(Ink).ToArray();
        var most = ink.Max();
        if (ink[0] * 2 >= most) return null;
        return animation.Frames[Array.FindIndex(ink, n => n * 10 >= most * 9)].Copy();
    }

    // Pixels that are seen and, on an opaque background, differ from it (taken from the top left corner).
    private static int Ink(SKBitmap bitmap)
    {
        const int Visible = 32;
        const int Different = 48;
        var pixels = bitmap.GetPixelSpan();
        var opaque = pixels[3] >= Visible;
        var count = 0;
        for (var i = 0; i < pixels.Length; i += 4)
        {
            if (pixels[i + 3] < Visible) continue;
            if (opaque && Math.Abs(pixels[i] - pixels[0]) + Math.Abs(pixels[i + 1] - pixels[1]) + Math.Abs(pixels[i + 2] - pixels[2]) < Different) continue;
            count++;
        }

        return count;
    }
}
