namespace ReN4.Probe.Imaging;

public readonly record struct Rgb(byte R, byte G, byte B)
{
    public static readonly Rgb Black = new(0, 0, 0);
    public static readonly Rgb White = new(255, 255, 255);
    public static readonly Rgb Red = new(230, 40, 40);
    public static readonly Rgb Green = new(40, 200, 70);
    public static readonly Rgb Blue = new(50, 110, 255);
    public static readonly Rgb Yellow = new(250, 210, 30);

    public static Rgb FromHue(double hue, double saturation = 0.75, double value = 0.85)
    {
        var h = (hue % 360 + 360) % 360 / 60;
        var c = value * saturation;
        var x = c * (1 - Math.Abs(h % 2 - 1));
        var m = value - c;
        var (r, g, b) = (int)h switch
        {
            0 => (c, x, 0d),
            1 => (x, c, 0d),
            2 => (0d, c, x),
            3 => (0d, x, c),
            4 => (x, 0d, c),
            _ => (c, 0d, x),
        };
        return new((byte)((r + m) * 255), (byte)((g + m) * 255), (byte)((b + m) * 255));
    }
}

/// <summary>A tiny RGBX canvas: enough to draw numbered, bordered test patterns without an image library.</summary>
public sealed class Canvas(int width, int height)
{
    public int Width { get; } = width;
    public int Height { get; } = height;

    /// <summary>Pixels as R, G, B, X: the layout CoreGraphics calls "alpha none, skip last".</summary>
    public byte[] Pixels { get; } = new byte[width * height * 4];

    public void Fill(Rgb color) => FillRect(0, 0, Width, Height, color);

    public void FillRect(int x, int y, int w, int h, Rgb color)
    {
        var x0 = Math.Max(0, x);
        var y0 = Math.Max(0, y);
        var x1 = Math.Min(Width, x + w);
        var y1 = Math.Min(Height, y + h);
        for (var row = y0; row < y1; row++)
        {
            for (var col = x0; col < x1; col++)
            {
                var i = (row * Width + col) * 4;
                Pixels[i] = color.R;
                Pixels[i + 1] = color.G;
                Pixels[i + 2] = color.B;
                Pixels[i + 3] = 255;
            }
        }
    }

    /// <summary>Top red, right yellow, bottom blue, left green: shows cropping and orientation at a glance.</summary>
    public void Border(int thickness)
    {
        FillRect(0, 0, Width, thickness, Rgb.Red);
        FillRect(Width - thickness, 0, thickness, Height, Rgb.Yellow);
        FillRect(0, Height - thickness, Width, thickness, Rgb.Blue);
        FillRect(0, 0, thickness, Height, Rgb.Green);
    }

    // Segments a..g of a seven-segment digit.
    private static readonly byte[] Segments = [0x3F, 0x06, 0x5B, 0x4F, 0x66, 0x6D, 0x7D, 0x07, 0x7F, 0x6F];

    public void DrawNumber(int value, int centerX, int centerY, int digitHeight, Rgb color)
    {
        var text = value.ToString(System.Globalization.CultureInfo.InvariantCulture);
        var digitWidth = digitHeight / 2;
        var gap = Math.Max(2, digitHeight / 8);
        var totalWidth = text.Length * digitWidth + (text.Length - 1) * gap;
        var x = centerX - totalWidth / 2;
        foreach (var ch in text)
        {
            DrawDigit(ch - '0', x, centerY - digitHeight / 2, digitWidth, digitHeight, color);
            x += digitWidth + gap;
        }
    }

    private void DrawDigit(int digit, int x, int y, int w, int h, Rgb color)
    {
        var t = Math.Max(2, h / 9);
        var half = h / 2;
        var mask = Segments[digit];
        if ((mask & 0x01) != 0) FillRect(x, y, w, t, color);
        if ((mask & 0x02) != 0) FillRect(x + w - t, y, t, half, color);
        if ((mask & 0x04) != 0) FillRect(x + w - t, y + half, t, h - half, color);
        if ((mask & 0x08) != 0) FillRect(x, y + h - t, w, t, color);
        if ((mask & 0x10) != 0) FillRect(x, y + half, t, h - half, color);
        if ((mask & 0x20) != 0) FillRect(x, y, t, half, color);
        if ((mask & 0x40) != 0) FillRect(x, y + half - t / 2, w, t, color);
    }

    /// <summary>Returns a copy rotated clockwise by a multiple of 180 degrees.</summary>
    public Canvas Rotated(int degrees)
    {
        var copy = new Canvas(Width, Height);
        if (((degrees % 360) + 360) % 360 == 180)
        {
            var count = Width * Height;
            for (var i = 0; i < count; i++)
                Buffer.BlockCopy(Pixels, i * 4, copy.Pixels, (count - 1 - i) * 4, 4);
        }
        else if (degrees % 360 == 0)
        {
            Pixels.CopyTo(copy.Pixels, 0);
        }
        else
        {
            throw new NotSupportedException("Only 0 and 180 degree rotations are needed by the N4 family.");
        }
        return copy;
    }
}
