using SkiaSharp;

namespace ReN4.Rendering;

/// <summary>Decodes still images with size checks done before pixels are allocated.</summary>
public static class ImageLoader
{
    public const string SvgNotSupported = "SVG todavía no está soportado.";

    internal static bool LooksLikeSvg(ReadOnlySpan<byte> data)
    {
        var head = data[..Math.Min(data.Length, 1024)];
        var text = System.Text.Encoding.UTF8.GetString(head).TrimStart('﻿', ' ', '\t', '\r', '\n');
        if (text.StartsWith("<svg", StringComparison.OrdinalIgnoreCase)) return true;
        return text.StartsWith("<?xml", StringComparison.OrdinalIgnoreCase)
            && text.Contains("<svg", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Decodes the first frame of any supported image into a premultiplied bitmap.</summary>
    public static RenderResult<SKBitmap> Decode(byte[] data, ImageLimits? limits = null)
    {
        limits ??= ImageLimits.Default;
        if (data is not { Length: > 0 }) return RenderResult<SKBitmap>.Fail("La imagen está vacía.");
        if (data.Length > limits.MaxInputBytes) return RenderResult<SKBitmap>.Fail("La imagen es demasiado grande.");
        if (LooksLikeSvg(data)) return RenderResult<SKBitmap>.Fail(SvgNotSupported);

        using var codec = SKCodec.Create(new SKMemoryStream(data));
        if (codec is null) return RenderResult<SKBitmap>.Fail("No se pudo leer la imagen: formato no soportado o archivo dañado.");

        var size = codec.Info;
        if (size.Width <= 0 || size.Height <= 0
            || size.Width > limits.MaxFrameWidth || size.Height > limits.MaxFrameHeight)
            return RenderResult<SKBitmap>.Fail($"La imagen supera el máximo de {limits.MaxFrameWidth}×{limits.MaxFrameHeight} píxeles.");
        if ((long)size.Width * size.Height * 4 > limits.MaxDecodedBytes)
            return RenderResult<SKBitmap>.Fail("La imagen supera el máximo de memoria permitido.");

        var info = new SKImageInfo(size.Width, size.Height, SKColorType.Rgba8888, SKAlphaType.Premul);
        var bitmap = new SKBitmap(info);
        var code = codec.GetPixels(info, bitmap.GetPixels());
        if (code is not (SKCodecResult.Success or SKCodecResult.IncompleteInput))
        {
            bitmap.Dispose();
            return RenderResult<SKBitmap>.Fail("No se pudo decodificar la imagen: archivo dañado.");
        }
        return RenderResult<SKBitmap>.Ok(bitmap);
    }
}
