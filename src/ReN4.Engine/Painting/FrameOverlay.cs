using ReN4.Rendering;
using SkiaSharp;

namespace ReN4.Engine.Painting;

/// <summary>Draws a colored frame over a finished key image, for feedback such as "blocked" or "failed".</summary>
internal static class FrameOverlay
{
    private const int Thickness = 6;
    private static readonly int[] Qualities = [85, 70, 55, 40];

    /// <summary>Returns the framed JPEG, or null when it cannot be made to fit the device's size limit.</summary>
    public static byte[]? Draw(byte[] jpeg, RgbColor color)
    {
        using var bitmap = SKBitmap.Decode(jpeg);
        if (bitmap is null)
        {
            return null;
        }

        using (var canvas = new SKCanvas(bitmap))
        using (var paint = new SKPaint { Color = new SKColor(color.R, color.G, color.B), Style = SKPaintStyle.Stroke, StrokeWidth = Thickness })
        {
            // The stroke is centered on the rectangle, so inset by half of it to keep the whole frame visible.
            var inset = Thickness / 2f;
            canvas.DrawRect(inset, inset, bitmap.Width - Thickness, bitmap.Height - Thickness, paint);
        }

        using var image = SKImage.FromBitmap(bitmap);
        foreach (var quality in Qualities)
        {
            using var data = image.Encode(SKEncodedImageFormat.Jpeg, quality);
            if (data.Size <= PanelSurface.MaxJpegBytes)
            {
                return data.ToArray();
            }
        }

        return null;
    }
}
