using ReN4.Core.Model;

namespace ReN4.Web.Editing;

/// <summary>A title line and the baseline it is drawn on.</summary>
public sealed record TitleLine(string Text, double Y);

/// <summary>
/// What a key or strip zone looks like, in the device's own pixels, ready to draw as SVG. It follows what the
/// device renderer does (black default, vertical gradient, icon filling the key, title over it) without being identical:
/// text is measured with an average glyph width instead of a font.
/// </summary>
public sealed record KeyPreview(
    int Width,
    int Height,
    string BackgroundFrom,
    string? BackgroundTo,
    string? IconFile,
    bool IconCover,
    IReadOnlyList<TitleLine> Title,
    double TitleSize,
    string TitleColor)
{
    public ZoneSymbol? Symbol { get; init; }

    public const int KeySize = 112;
    public const int ZoneWidth = 176;
    public const string DefaultBackground = "#000000";
    public const string DefaultTitleColor = "#FFFFFF";
    private const double GlyphWidth = 0.56;
    private const double Padding = 5;
    private const double MinSize = 9;
    private const int MaxLines = 2;

    public static KeyPreview ForKey(KeySpec? key) =>
        Build(key?.Title, key?.Icon, key?.Style, KeySize, KeySize);

    /// <summary>A zone shows the title and icon of the knob below it; the knob has no style of its own.</summary>
    public static KeyPreview ForZone(KnobSpec? knob, KeyStyle? style = null) =>
        Build(knob?.Title, knob?.Icon, style, ZoneWidth, KeySize) with { Symbol = ZoneSymbol.For(knob) };

    public static KeyPreview Build(string? title, IconSpec? icon, KeyStyle? style, int width, int height)
    {
        var background = style?.Background;
        string from = DefaultBackground;
        string? to = null;
        if (background is not null)
        {
            if (!background.IsGradient && IsColor(background.Color)) from = Normalize(background.Color!);
            else if (background.IsGradient && IsColor(background.From) && IsColor(background.To))
            {
                from = Normalize(background.From!);
                to = Normalize(background.To!);
            }
        }

        var lines = new List<TitleLine>();
        double size = 0;
        if (!string.IsNullOrWhiteSpace(title) && style?.ShowTitle != false)
        {
            size = Math.Clamp(style?.TitleSize ?? 18, 6, 72);
            var wrapped = Wrap(title, size, width - 2 * Padding, out size);
            var lineHeight = size * 1.15;
            var block = wrapped.Count * lineHeight;
            var top = style?.TitlePosition switch
            {
                "top" => Padding,
                "middle" => (height - block) / 2,
                _ => height - Padding - block,
            };
            for (var i = 0; i < wrapped.Count; i++)
            {
                lines.Add(new TitleLine(wrapped[i], Math.Round(top + i * lineHeight + size * 0.85, 1)));
            }
        }

        return new KeyPreview(
            width,
            height,
            from,
            to,
            icon?.File,
            icon?.Fit == "cover",
            lines,
            size,
            IsColor(style?.TitleColor) ? Normalize(style!.TitleColor!) : DefaultTitleColor);
    }

    /// <summary>
    /// Wraps into at most two lines, shrinking the font down to 9 before giving up and cutting with an ellipsis,
    /// which is the same strategy the device uses.
    /// </summary>
    public static IReadOnlyList<string> Wrap(string text, double preferredSize, double maxWidth, out double usedSize)
    {
        text = text.Replace("\r", "").Trim();
        for (var size = preferredSize; size >= MinSize; size -= 1)
        {
            if (TryWrap(text, size, maxWidth, out var lines))
            {
                usedSize = size;
                return lines;
            }
        }

        usedSize = Math.Min(preferredSize, MinSize);
        return WrapWithEllipsis(text, usedSize, maxWidth);
    }

    private static double Measure(string text, double size) => text.Length * size * GlyphWidth;

    private static bool TryWrap(string text, double size, double maxWidth, out IReadOnlyList<string> lines)
    {
        var result = new List<string>();
        foreach (var paragraph in text.Split('\n'))
        {
            var current = "";
            foreach (var word in paragraph.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                if (Measure(word, size) > maxWidth)
                {
                    lines = [];
                    return false;
                }

                var candidate = current.Length == 0 ? word : current + " " + word;
                if (Measure(candidate, size) <= maxWidth)
                {
                    current = candidate;
                }
                else
                {
                    result.Add(current);
                    current = word;
                }
            }

            result.Add(current);
        }

        lines = result;
        return result.Count <= MaxLines;
    }

    private static IReadOnlyList<string> WrapWithEllipsis(string text, double size, double maxWidth)
    {
        var maxChars = Math.Max(1, (int)(maxWidth / (size * GlyphWidth)));
        var flat = string.Join(' ', text.Replace('\n', ' ').Split(' ', StringSplitOptions.RemoveEmptyEntries));
        var lines = new List<string>();
        var rest = flat;
        for (var line = 0; line < MaxLines && rest.Length > 0; line++)
        {
            if (rest.Length <= maxChars)
            {
                lines.Add(rest);
                rest = "";
                break;
            }

            var cut = line == MaxLines - 1 ? maxChars - 1 : rest.LastIndexOf(' ', maxChars) is var space and > 0 ? space : maxChars;
            lines.Add(rest[..cut].TrimEnd() + (line == MaxLines - 1 ? "…" : ""));
            rest = rest[cut..].TrimStart();
        }

        return lines;
    }

    public static bool IsColor(string? color) =>
        color is { Length: 7 } && color[0] == '#' && color.Skip(1).All(char.IsAsciiHexDigit);

    public static string Normalize(string color) => color.ToUpperInvariant();
}
