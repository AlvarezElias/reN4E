using System.Text;

namespace ReN4.Platform.MacOS;

public enum TextSegmentKind
{
    /// <summary>Characters typed through a Unicode keyboard event.</summary>
    Text,

    /// <summary>A real press of the Return key.</summary>
    Return,

    /// <summary>A real press of the Tab key.</summary>
    Tab,
}

public readonly record struct TextSegment(TextSegmentKind Kind, string Text = "");

/// <summary>
/// Splits text for typing. <c>CGEventKeyboardSetUnicodeString</c> takes at most 20 UTF-16 units per event, and many
/// apps ignore a newline or tab inside that string, so those are sent as the keys they are.
/// </summary>
public static class TextChunker
{
    public const int MaxUnitsPerEvent = 20;

    public static IReadOnlyList<TextSegment> Split(string text, int maxUnits = MaxUnitsPerEvent)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxUnits, 2);

        var segments = new List<TextSegment>();
        var pending = new StringBuilder();

        void Flush()
        {
            if (pending.Length > 0)
            {
                segments.Add(new TextSegment(TextSegmentKind.Text, pending.ToString()));
                pending.Clear();
            }
        }

        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (c is '\r' or '\n' or '\t')
            {
                Flush();
                if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n')
                    i++;
                segments.Add(new TextSegment(c == '\t' ? TextSegmentKind.Tab : TextSegmentKind.Return));
                continue;
            }

            // A surrogate pair is one character: never cut it between two events.
            var width = char.IsHighSurrogate(c) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]) ? 2 : 1;
            if (pending.Length + width > maxUnits)
                Flush();
            pending.Append(text, i, width);
            i += width - 1;
        }

        Flush();
        return segments;
    }
}
