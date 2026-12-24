using ReN4.Core.Model;

namespace ReN4.Web.Editing;

/// <summary>A title line and the baseline it is drawn on.</summary>
public sealed record TitleLine(string Text, double Y);

/// <param name="Fill">How much of the room it takes, from 0 to 1.</param>
/// <param name="Shrunk">It only fits with smaller letters.</param>
/// <param name="Cut">It does not fit even with the smallest letters.</param>
public sealed record TitleFit(double Fill, bool Shrunk, bool Cut, double Size);

/// <summary>
/// What a key or strip zone looks like, in the device's own pixels, ready to draw as SVG. It follows what the
/// device renderer does (black default, vertical gradient, icon filling the key, title over it). Text wraps
/// and shrinks like there, with the widths of <see cref="DeviceFont"/>.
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
    private const double Padding = 4;
    private const double MinSize = 9;
    private const double DefaultSize = 18;
    private const int MaxLines = 2;
    private const string Ellipsis = "…";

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
            var wrapped = Wrap(title, PreferredSize(style), width - 2 * Padding, out size);
            var lineHeight = size * DeviceFont.LineHeight;
            var block = wrapped.Count * lineHeight;
            var top = style?.TitlePosition switch
            {
                "top" => Padding,
                "middle" => (height - block) / 2,
                _ => height - Padding - block,
            };
            for (var i = 0; i < wrapped.Count; i++)
            {
                lines.Add(new TitleLine(wrapped[i], Math.Round(top + i * lineHeight + size * DeviceFont.Ascent, 1)));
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

    private static double PreferredSize(KeyStyle? style) => Math.Clamp(style?.TitleSize ?? DefaultSize, MinSize, 72);

    /// <summary>How the title of a control fits its screen.</summary>
    public static TitleFit Fit(string? title, KeyStyle? style, int width)
    {
        if (string.IsNullOrWhiteSpace(title)) return new TitleFit(0, false, false, PreferredSize(style));
        var room = width - 2 * Padding;
        var preferred = PreferredSize(style);
        var lines = Wrap(title, preferred, room, out var size);
        var used = title.Split('\n').Sum(line => DeviceFont.Measure(line.Trim(), preferred)) / (MaxLines * room);
        var cut = !TryWrap(title.Replace("\r", "").Trim(), size, room, out _);
        var shrunk = !cut && size < preferred;
        return new TitleFit(cut || shrunk ? 1 : Math.Clamp(used, 0.05, 0.95), shrunk, cut, size);
    }

    /// <summary>
    /// Wraps into at most two lines, shrinking the font down to 9 before giving up and cutting with an ellipsis: the same
    /// steps as TitleLayout in the device renderer.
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

    private static bool TryWrap(string text, double size, double maxWidth, out IReadOnlyList<string> lines)
    {
        var result = new List<string>();
        foreach (var paragraph in text.Split('\n'))
        {
            var current = "";
            foreach (var word in paragraph.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                if (DeviceFont.Measure(word, size) > maxWidth)
                {
                    lines = [];
                    return false;
                }

                var candidate = current.Length == 0 ? word : current + " " + word;
                if (DeviceFont.Measure(candidate, size) <= maxWidth)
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

    private static List<string> WrapWithEllipsis(string text, double size, double maxWidth)
    {
        var words = text.Replace('\n', ' ').Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var lines = new List<string>();
        var index = 0;
        for (var line = 0; line < MaxLines && index < words.Length; line++)
        {
            var current = "";
            while (index < words.Length)
            {
                var candidate = current.Length == 0 ? words[index] : current + " " + words[index];
                if (DeviceFont.Measure(candidate, size) <= maxWidth)
                {
                    current = candidate;
                    index++;
                    continue;
                }

                if (current.Length == 0)
                {
                    // A single word wider than the line: cut it by characters.
                    var word = words[index];
                    var room = maxWidth - (line == MaxLines - 1 ? DeviceFont.Measure(Ellipsis, size) : 0);
                    var fit = 1;
                    while (fit < word.Length && DeviceFont.Measure(word[..(fit + 1)], size) <= room) fit++;
                    current = word[..fit];
                    words[index] = word[fit..];
                    if (words[index].Length == 0) index++;
                }

                break;
            }

            lines.Add(current);
        }

        if (index < words.Length && lines.Count > 0)
        {
            var last = lines[^1];
            while (last.Length > 0 && DeviceFont.Measure(last + Ellipsis, size) > maxWidth) last = last[..^1];
            lines[^1] = last.TrimEnd() + Ellipsis;
        }

        return lines;
    }

    public static bool IsColor(string? color) =>
        color is { Length: 7 } && color[0] == '#' && color.Skip(1).All(char.IsAsciiHexDigit);

    public static string Normalize(string color) => color.ToUpperInvariant();
}
