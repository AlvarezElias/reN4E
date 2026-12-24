using SkiaSharp;

namespace ReN4.Rendering;

/// <summary>Turns the icon of an app into the image of a key, with room below for the title.</summary>
public static class AppIconImage
{
    /// <summary>Twice the size of a key.</summary>
    private const int Size = 224;

    private const int MaxSourceSide = 2048;

    // macOS icons already have a margin of their own, so this one starts at the top edge.
    private static readonly SKRect Place = SKRect.Create(26, 0, 172, 172);

    /// <summary>A square PNG, or null when the source cannot be read.</summary>
    public static byte[]? Compose(byte[] png)
    {
        using var data = SKData.CreateCopy(png);
        using var codec = SKCodec.Create(data);
        if (codec is null || codec.Info.Width is < 1 or > MaxSourceSide || codec.Info.Height is < 1 or > MaxSourceSide) return null;
        using var source = SKBitmap.Decode(codec);
        if (source is null) return null;

        using var surface = SKSurface.Create(new SKImageInfo(Size, Size, SKColorType.Rgba8888, SKAlphaType.Premul));
        using var image = SKImage.FromBitmap(source);
        surface.Canvas.Clear(SKColors.Transparent);
        surface.Canvas.DrawImage(image, Place, new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
        using var result = surface.Snapshot();
        using var encoded = result.Encode(SKEncodedImageFormat.Png, 100);
        return encoded.ToArray();
    }
}
