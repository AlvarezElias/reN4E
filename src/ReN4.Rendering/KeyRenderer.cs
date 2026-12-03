using SkiaSharp;

namespace ReN4.Rendering;

/// <summary>Draws keys and strip zones and encodes them as JPEG within the device's size limit.</summary>
public static class KeyRenderer
{
    private static readonly int[] Qualities = [90, 80, 70, 60, 50, 40];
    // Fraction of the original resolution kept when quality alone is not enough.
    private static readonly float[] DetailScales = [0.75f, 0.55f, 0.4f, 0.28f];

    public static RenderResult<RenderedImage> Render(KeyRenderRequest request)
    {
        if (request.Icon is null) return RenderBitmap(request, null);
        var decoded = ImageLoader.Decode(request.Icon.Data);
        if (!decoded.IsSuccess) return RenderResult<RenderedImage>.Fail(decoded.Error!);
        using var bitmap = decoded.Value!;
        return RenderBitmap(request, bitmap);
    }

    internal static RenderResult<RenderedImage> RenderBitmap(KeyRenderRequest request, SKBitmap? icon)
    {
        if (request.Width is < 1 or > 1024 || request.Height is < 1 or > 1024)
            return RenderResult<RenderedImage>.Fail("El tamaño de la tecla no es válido.");
        if (request.Rotation is not (0 or 180))
            return RenderResult<RenderedImage>.Fail("La rotación debe ser 0 o 180 grados.");

        using var surface = DrawSurface(request, icon);
        using var image = surface.Snapshot();

        foreach (var q in Qualities)
        {
            var bytes = Encode(image, q);
            if (bytes.Length <= PanelSurface.MaxJpegBytes)
                return RenderResult<RenderedImage>.Ok(new(bytes, request.Width, request.Height, q, 1f));
        }

        // Reduce detail: downscale and scale back up so the JPEG keeps its final size but has less to encode.
        var quality = Qualities[^1];
        foreach (var scale in DetailScales)
        {
            var w = Math.Max(1, (int)(request.Width * scale));
            var h = Math.Max(1, (int)(request.Height * scale));
            using var small = new SKBitmap(new SKImageInfo(w, h, SKColorType.Rgba8888, SKAlphaType.Premul));
            using (var canvas = new SKCanvas(small))
            using (var paint = new SKPaint { IsAntialias = true })
            {
                canvas.DrawImage(image, new SKRect(0, 0, w, h), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear), paint);
            }
            using var restored = new SKBitmap(new SKImageInfo(request.Width, request.Height, SKColorType.Rgba8888, SKAlphaType.Premul));
            using (var canvas = new SKCanvas(restored))
            using (var paint = new SKPaint { IsAntialias = true })
            {
                using var smallImage = SKImage.FromBitmap(small);
                canvas.DrawImage(smallImage, new SKRect(0, 0, request.Width, request.Height), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.None), paint);
            }
            using var restoredImage = SKImage.FromBitmap(restored);
            var bytes = Encode(restoredImage, quality);
            if (bytes.Length <= PanelSurface.MaxJpegBytes)
                return RenderResult<RenderedImage>.Ok(new(bytes, request.Width, request.Height, quality, scale));
        }

        return RenderResult<RenderedImage>.Fail("No se pudo reducir la imagen por debajo de 10 KB.");
    }

    private static byte[] Encode(SKImage image, int quality)
    {
        using var data = image.Encode(SKEncodedImageFormat.Jpeg, quality)
            ?? throw new InvalidOperationException("Skia no pudo codificar el JPEG.");
        return data.ToArray();
    }

    private static SKSurface DrawSurface(KeyRenderRequest request, SKBitmap? icon)
    {
        var info = new SKImageInfo(request.Width, request.Height, SKColorType.Rgba8888, SKAlphaType.Premul);
        var surface = SKSurface.Create(info);
        var canvas = surface.Canvas;
        if (request.Rotation == 180)
        {
            canvas.Translate(request.Width, request.Height);
            canvas.RotateDegrees(180);
        }

        DrawBackground(canvas, request);
        if (icon is not null && request.Icon is { } spec) DrawIcon(canvas, request, spec, icon);
        if (request.Title is { Visible: true, Text.Length: > 0 } title) TitleLayout.Draw(canvas, request, title);
        return surface;
    }

    private static void DrawBackground(SKCanvas canvas, KeyRenderRequest request)
    {
        using var paint = new SKPaint();
        var from = ToSk(request.Background.From);
        if (request.Background.To is { } to)
        {
            paint.Shader = SKShader.CreateLinearGradient(
                new SKPoint(0, 0), new SKPoint(0, request.Height),
                [from, ToSk(to)], SKShaderTileMode.Clamp);
        }
        else
        {
            paint.Color = from;
        }
        canvas.DrawRect(0, 0, request.Width, request.Height, paint);
    }

    private static void DrawIcon(SKCanvas canvas, KeyRenderRequest request, IconSpec spec, SKBitmap icon)
    {
        var margin = Math.Clamp(spec.Margin, 0, Math.Min(request.Width, request.Height) / 2 - 1);
        var box = new SKRect(margin, margin, request.Width - margin, request.Height - margin);
        var scale = spec.Fit == IconFit.Cover
            ? Math.Max(box.Width / icon.Width, box.Height / icon.Height)
            : Math.Min(box.Width / icon.Width, box.Height / icon.Height);
        var w = icon.Width * scale;
        var h = icon.Height * scale;
        var dest = SKRect.Create(box.MidX - w / 2, box.MidY - h / 2, w, h);

        using var image = SKImage.FromBitmap(icon);
        using var paint = new SKPaint { IsAntialias = true };
        canvas.Save();
        canvas.ClipRect(box);
        canvas.DrawImage(image, dest, new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear), paint);
        canvas.Restore();
    }

    internal static SKColor ToSk(RgbColor c) => new(c.R, c.G, c.B);
}
