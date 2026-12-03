namespace ReN4.Rendering;

/// <summary>Opaque color in #RRGGBB form.</summary>
public readonly record struct RgbColor(byte R, byte G, byte B)
{
    public static readonly RgbColor Black = new(0, 0, 0);
    public static readonly RgbColor White = new(255, 255, 255);

    public static bool TryParse(string? text, out RgbColor color)
    {
        color = default;
        if (text is not { Length: 7 } || text[0] != '#') return false;
        if (!uint.TryParse(text.AsSpan(1), System.Globalization.NumberStyles.AllowHexSpecifier,
                System.Globalization.CultureInfo.InvariantCulture, out var value))
            return false;
        color = new RgbColor((byte)(value >> 16), (byte)(value >> 8), (byte)value);
        return true;
    }

    public override string ToString() => $"#{R:X2}{G:X2}{B:X2}";
}

/// <summary>Key background: solid when <see cref="To"/> is null, otherwise a top-to-bottom gradient.</summary>
public sealed record BackgroundSpec(RgbColor From, RgbColor? To = null)
{
    public static BackgroundSpec Solid(RgbColor color) => new(color);
    public static BackgroundSpec Gradient(RgbColor from, RgbColor to) => new(from, to);
}

public enum IconFit { Contain, Cover }

public enum TitlePosition { Top, Middle, Bottom }

/// <summary>Icon bytes in any supported image format (PNG, JPEG, WebP, BMP, GIF).</summary>
public sealed record IconSpec
{
    public required byte[] Data { get; init; }
    public IconFit Fit { get; init; } = IconFit.Contain;
    /// <summary>Empty border around the icon, in pixels.</summary>
    public int Margin { get; init; } = 8;
}

public sealed record TitleSpec
{
    public required string Text { get; init; }
    public RgbColor Color { get; init; } = RgbColor.White;
    /// <summary>Preferred font size in pixels; shrinks automatically when the text does not fit.</summary>
    public float Size { get; init; } = 18;
    public TitlePosition Position { get; init; } = TitlePosition.Bottom;
    public bool Visible { get; init; } = true;
}

/// <summary>Everything needed to draw one key or strip zone.</summary>
public sealed record KeyRenderRequest
{
    public int Width { get; init; } = PanelSurface.KeyWidth;
    public int Height { get; init; } = PanelSurface.KeyHeight;
    /// <summary>0 or 180. The N4E expects 180.</summary>
    public int Rotation { get; init; } = 180;
    public BackgroundSpec Background { get; init; } = BackgroundSpec.Solid(RgbColor.Black);
    public IconSpec? Icon { get; init; }
    public TitleSpec? Title { get; init; }

    public static KeyRenderRequest Key() => new();

    public static KeyRenderRequest Zone() => new()
    {
        Width = PanelSurface.ZoneWidth,
        Height = PanelSurface.ZoneHeight,
    };
}

public static class PanelSurface
{
    public const int KeyWidth = 112;
    public const int KeyHeight = 112;
    public const int ZoneWidth = 176;
    public const int ZoneHeight = 112;
    public const int MaxJpegBytes = 10_240;
}

/// <summary>A JPEG ready to send to the device.</summary>
public sealed record RenderedImage(byte[] Jpeg, int Width, int Height, int Quality, float DetailScale);

public sealed record KeyFrame(byte[] Jpeg, int DurationMs, int Quality);

/// <summary>Expected failure with a Spanish message; no exceptions for bad user input.</summary>
public readonly record struct RenderResult<T>(T? Value, string? Error)
{
    public bool IsSuccess => Error is null;
    public static RenderResult<T> Ok(T value) => new(value, null);
    public static RenderResult<T> Fail(string error) => new(default, error);
}
