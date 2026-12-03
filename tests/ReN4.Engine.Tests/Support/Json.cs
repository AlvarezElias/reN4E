using SkiaSharp;

namespace ReN4.Engine.Tests;

/// <summary>Small builders for profile JSON, so each test shows only what it is about.</summary>
internal static class J
{
    public static string Profile(string id, string pages, string extra = "") =>
        $$"""
        { "schemaVersion": 1, "id": "{{id}}", "name": "{{id}}" {{extra}}, "pages": [ {{pages}} ] }
        """;

    /// <summary>A page. Each part is the inside of its object: <c>"1,1": {...}</c> lines for keys, and so on.</summary>
    public static string Page(string id = "main", string? keys = null, string? knobs = null, string? strip = null)
    {
        var parts = new List<string> { $"\"id\": \"{id}\"" };
        if (keys is not null) parts.Add($"\"keys\": {{ {keys} }}");
        if (knobs is not null) parts.Add($"\"knobs\": {{ {knobs} }}");
        if (strip is not null) parts.Add($"\"strip\": {{ {strip} }}");
        return "{ " + string.Join(", ", parts) + " }";
    }

    /// <summary>One key. <paramref name="body"/> is the inside of the key object.</summary>
    public static string Key(string coordinate, string body) => $"\"{coordinate}\": {{ {body} }}";

    public static string Knob(int id, string body) => $"\"{id}\": {{ {body} }}";

    public static string OnPress(string action) => $"\"onPress\": {action}";

    public static string Act(string type, string rest = "") => $"{{ \"type\": \"{type}\"{(rest.Length > 0 ? ", " + rest : "")} }}";

    public static string Media(string command = "next") => Act("media", $"\"command\": \"{command}\"");

    public static string Volume(int step) => Act("audio.volume", $"\"step\": {step}");

    public static string Delay(int milliseconds) => Act("delay", $"\"milliseconds\": {milliseconds}");

    public static string Hotkey(string keys) => Act("hotkey", $"\"keys\": \"{keys}\"");

    public static string Process(string executable, string args = "", string rest = "") =>
        Act("process.run", $"\"executable\": \"{executable}\"" + (args.Length > 0 ? $", \"args\": [{args}]" : "") + (rest.Length > 0 ? ", " + rest : ""));

    public static string Sequence(string steps, string rest = "") =>
        Act("sequence", $"\"steps\": [ {steps} ]" + (rest.Length > 0 ? ", " + rest : ""));

    /// <summary>The one-page profile most tests need.</summary>
    public static string Simple(string id, string keys, string? knobs = null, string? strip = null, string extra = "") =>
        Profile(id, Page(keys: keys, knobs: knobs, strip: strip), extra);
}

internal static class TestImages
{
    /// <summary>Hand-written GIF89a: 4-color palette (red, blue, green, white), one solid frame per entry.</summary>
    public static byte[] Gif(int width, int height, params (int ColorIndex, int DelayCs)[] frames) =>
        Gif(width, height, loopForever: true, frames);

    public static byte[] Gif(int width, int height, bool loopForever, params (int ColorIndex, int DelayCs)[] frames)
    {
        using var ms = new MemoryStream();
        void W(params byte[] b) => ms.Write(b);
        void U16(int v) => W((byte)(v & 0xFF), (byte)(v >> 8));

        W("GIF89a"u8.ToArray());
        U16(width);
        U16(height);
        W(0b1000_0001, 0, 0);
        W(255, 0, 0, 0, 0, 255, 0, 255, 0, 255, 255, 255);
        if (loopForever)
        {
            W(0x21, 0xFF, 0x0B);
            W("NETSCAPE2.0"u8.ToArray());
            W(0x03, 0x01, 0x00, 0x00, 0x00);
        }

        foreach (var (color, delay) in frames)
        {
            W(0x21, 0xF9, 0x04, 0x00);
            U16(delay);
            W(0x00, 0x00);
            W(0x2C);
            U16(0);
            U16(0);
            U16(width);
            U16(height);
            W(0x00);
            W(0x02);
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
        void Code(int v)
        {
            for (var i = 0; i < 3; i++) bits.Add((v >> i & 1) == 1);
        }

        for (var i = 0; i < pixels; i += 2)
        {
            Code(4);
            Code(color);
            if (i + 1 < pixels) Code(color);
        }

        Code(5);
        var bytes = new byte[(bits.Count + 7) / 8];
        for (var i = 0; i < bits.Count; i++)
        {
            if (bits[i]) bytes[i / 8] |= (byte)(1 << (i % 8));
        }

        return bytes;
    }

    public static byte[] Png(int width, int height, SKColor color)
    {
        using var bitmap = new SKBitmap(width, height);
        bitmap.Erase(color);
        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    /// <summary>Color of one pixel of a JPEG the deck received (rotated 180 degrees, as sent).</summary>
    public static SKColor Pixel(byte[] jpeg, int x, int y)
    {
        using var bitmap = SKBitmap.Decode(jpeg) ?? throw new InvalidOperationException("JPEG inválido.");
        return bitmap.GetPixel(x, y);
    }

    public static (int Width, int Height) SizeOf(byte[] jpeg)
    {
        using var bitmap = SKBitmap.Decode(jpeg) ?? throw new InvalidOperationException("JPEG inválido.");
        return (bitmap.Width, bitmap.Height);
    }

    /// <summary>Close enough to a color to survive JPEG compression.</summary>
    public static bool IsNear(SKColor actual, byte r, byte g, byte b, int tolerance = 40) =>
        Math.Abs(actual.Red - r) <= tolerance && Math.Abs(actual.Green - g) <= tolerance && Math.Abs(actual.Blue - b) <= tolerance;
}
