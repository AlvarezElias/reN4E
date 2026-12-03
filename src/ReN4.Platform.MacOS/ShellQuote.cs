using System.Text;

namespace ReN4.Platform.MacOS;

/// <summary>Quoting for POSIX shells (sh, bash, zsh). Everything goes inside single quotes.</summary>
public static class ShellQuote
{
    /// <summary>
    /// Returns <paramref name="value"/> as one shell word. Inside single quotes nothing is special except the quote
    /// itself, which is closed, escaped and reopened: <c>it's</c> becomes <c>'it'\''s'</c>.
    /// </summary>
    public static string Quote(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (value.Contains('\0'))
            throw new ArgumentException("A shell word cannot contain a NUL character.", nameof(value));

        return "'" + value.Replace("'", "'\\''", StringComparison.Ordinal) + "'";
    }

    /// <summary>Quotes each word and joins them with spaces.</summary>
    public static string Join(IEnumerable<string> words)
    {
        ArgumentNullException.ThrowIfNull(words);
        var builder = new StringBuilder();
        foreach (var word in words)
        {
            if (builder.Length > 0)
                builder.Append(' ');
            builder.Append(Quote(word));
        }

        return builder.ToString();
    }
}
