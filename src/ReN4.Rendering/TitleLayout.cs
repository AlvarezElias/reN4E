using SkiaSharp;

namespace ReN4.Rendering;

/// <summary>Wraps a title into at most two lines, shrinking the font and adding an ellipsis when needed.</summary>
internal static class TitleLayout
{
    private const float MinSize = 9;
    private const float Padding = 4;
    private const int MaxLines = 2;
    private const string Ellipsis = "…";

    // macOS system UI font; falls back to Skia's default when the name is unknown.
    private static readonly Lazy<SKTypeface> Typeface = new(() =>
        SKTypeface.FromFamilyName(".AppleSystemUIFont", SKFontStyle.Bold) ?? SKTypeface.Default);

    internal sealed record Layout(string[] Lines, float Size);

    internal static Layout Compute(string text, float preferredSize, float maxWidth)
    {
        text = text.Replace("\r", "").Trim();
        using var font = new SKFont(Typeface.Value, preferredSize);
        for (var size = preferredSize; size >= MinSize; size -= 1)
        {
            font.Size = size;
            if (TryWrap(text, font, maxWidth, out var lines)) return new Layout(lines, size);
        }
        font.Size = Math.Min(preferredSize, MinSize);
        return new Layout(WrapWithEllipsis(text, font, maxWidth), font.Size);
    }

    private static bool TryWrap(string text, SKFont font, float maxWidth, out string[] lines)
    {
        var result = new List<string>();
        foreach (var paragraph in text.Split('\n'))
        {
            var current = "";
            foreach (var word in paragraph.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                if (font.MeasureText(word) > maxWidth) { lines = []; return false; }
                var candidate = current.Length == 0 ? word : current + " " + word;
                if (font.MeasureText(candidate) <= maxWidth) current = candidate;
                else { result.Add(current); current = word; }
            }
            result.Add(current);
        }
        lines = [.. result];
        return lines.Length <= MaxLines;
    }

    private static string[] WrapWithEllipsis(string text, SKFont font, float maxWidth)
    {
        var words = text.Replace('\n', ' ').Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var lines = new List<string>();
        var index = 0;
        for (var line = 0; line < MaxLines && index < words.Length; line++)
        {
            var isLast = line == MaxLines - 1;
            var current = "";
            while (index < words.Length)
            {
                var candidate = current.Length == 0 ? words[index] : current + " " + words[index];
                if (font.MeasureText(candidate) <= maxWidth) { current = candidate; index++; continue; }
                if (current.Length == 0)
                {
                    // A single word wider than the line: cut it by characters.
                    var word = words[index];
                    var fit = CharsThatFit(word, font, maxWidth - (isLast ? font.MeasureText(Ellipsis) : 0));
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
            while (last.Length > 0 && font.MeasureText(last + Ellipsis) > maxWidth) last = last[..^1];
            lines[^1] = last.TrimEnd() + Ellipsis;
        }
        return [.. lines];
    }

    private static int CharsThatFit(string word, SKFont font, float maxWidth)
    {
        var n = 1;
        while (n < word.Length && font.MeasureText(word[..(n + 1)]) <= maxWidth) n++;
        return n;
    }

    internal static void Draw(SKCanvas canvas, KeyRenderRequest request, TitleSpec title)
    {
        var maxWidth = request.Width - 2 * Padding;
        var layout = Compute(title.Text, Math.Max(MinSize, title.Size), maxWidth);
        using var font = new SKFont(Typeface.Value, layout.Size);
        var metrics = font.Metrics;
        var lineHeight = -metrics.Ascent + metrics.Descent + metrics.Leading;
        var blockHeight = lineHeight * layout.Lines.Length;
        var top = title.Position switch
        {
            TitlePosition.Top => Padding,
            TitlePosition.Middle => (request.Height - blockHeight) / 2,
            _ => request.Height - Padding - blockHeight,
        };

        using var fill = new SKPaint { IsAntialias = true, Color = KeyRenderer.ToSk(title.Color) };
        // Dark outline keeps text readable over any icon or background.
        using var outline = new SKPaint
        {
            IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 2.5f, StrokeJoin = SKStrokeJoin.Round,
            Color = new SKColor(0, 0, 0, 160),
        };
        for (var i = 0; i < layout.Lines.Length; i++)
        {
            var line = layout.Lines[i];
            var x = (request.Width - font.MeasureText(line)) / 2;
            var y = top + i * lineHeight - metrics.Ascent;
            using var path = font.GetTextPath(line, new SKPoint(x, y));
            canvas.DrawPath(path, outline);
            canvas.DrawText(line, x, y, SKTextAlign.Left, font, fill);
        }
    }
}
