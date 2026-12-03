using SkiaSharp;

namespace ReN4.Rendering.Tests;

internal static class TestImages
{
    /// <summary>Hand-written GIF89a: 4-color palette (red, blue, green, white), one solid frame per entry.</summary>
    public static byte[] BuildGif(int width, int height, params (int ColorIndex, int DelayCs)[] frames)
    {
        using var ms = new MemoryStream();
        void W(params byte[] b) => ms.Write(b);
        void U16(int v) { W((byte)(v & 0xFF), (byte)(v >> 8)); }

        W("GIF89a"u8.ToArray());
        U16(width); U16(height);
        W(0b1000_0001, 0, 0); // global table, 2 bits per entry (4 colors)
        W(255, 0, 0, 0, 0, 255, 0, 255, 0, 255, 255, 255);
        W(0x21, 0xFF, 0x0B); W("NETSCAPE2.0"u8.ToArray()); W(0x03, 0x01, 0x00, 0x00, 0x00); // loop forever

        foreach (var (color, delay) in frames)
        {
            W(0x21, 0xF9, 0x04, 0x00); U16(delay); W(0x00, 0x00); // graphic control: no transparency
            W(0x2C); U16(0); U16(0); U16(width); U16(height); W(0x00);
            W(0x02); // LZW minimum code size
            var lzw = Lzw(color, width * height);
            for (var offset = 0; offset < lzw.Length; offset += 255)
            {
                var n = Math.Min(255, lzw.Length - offset);
                W((byte)n);
                ms.Write(lzw, offset, n);
            }
            W(0x00);
        }
        W(0x3B);
        return ms.ToArray();
    }

    // Emits CLEAR every 2 pixels so the code size stays at 3 bits and never needs to grow.
    private static byte[] Lzw(int color, int pixels)
    {
        var bits = new List<bool>();
        void Code(int v) { for (var i = 0; i < 3; i++) bits.Add((v >> i & 1) == 1); }
        for (var i = 0; i < pixels; i += 2)
        {
            Code(4);
            Code(color);
            if (i + 1 < pixels) Code(color);
        }
        Code(5);
        var bytes = new byte[(bits.Count + 7) / 8];
        for (var i = 0; i < bits.Count; i++)
            if (bits[i]) bytes[i / 8] |= (byte)(1 << (i % 8));
        return bytes;
    }

    public static byte[] Png(int width, int height, Func<int, int, SKColor> pixel)
    {
        using var bitmap = new SKBitmap(width, height);
        for (var y = 0; y < height; y++)
            for (var x = 0; x < width; x++)
                bitmap.SetPixel(x, y, pixel(x, y));
        return Encode(bitmap, SKEncodedImageFormat.Png);
    }

    public static byte[] Encode(SKBitmap bitmap, SKEncodedImageFormat format, int quality = 90)
    {
        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(format, quality);
        return data.ToArray();
    }

    /// <summary>Solid-color 24-bit BMP written by hand (Skia cannot encode BMP).</summary>
    public static byte[] Bmp24(int width, int height, byte r, byte g, byte b)
    {
        var stride = (width * 3 + 3) / 4 * 4;
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write((byte)'B'); w.Write((byte)'M');
        w.Write(54 + stride * height); w.Write(0); w.Write(54);
        w.Write(40); w.Write(width); w.Write(height); w.Write((short)1); w.Write((short)24);
        w.Write(0); w.Write(stride * height); w.Write(2835); w.Write(2835); w.Write(0); w.Write(0);
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++) { w.Write(b); w.Write(g); w.Write(r); }
            for (var pad = width * 3; pad < stride; pad++) w.Write((byte)0);
        }
        return ms.ToArray();
    }

    public static byte[] Noise(int size, int seed = 7)
    {
        var rng = new Random(seed);
        return Png(size, size, (_, _) => new SKColor((byte)rng.Next(256), (byte)rng.Next(256), (byte)rng.Next(256)));
    }

    public static SKBitmap DecodeJpeg(byte[] jpeg) =>
        SKBitmap.Decode(jpeg) ?? throw new InvalidOperationException("JPEG inválido.");
}
