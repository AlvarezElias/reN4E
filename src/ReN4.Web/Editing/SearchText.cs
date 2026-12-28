using System.Text;

namespace ReN4.Web.Editing;

/// <summary>Text as a person types it: without accents, case or punctuation. Done by hand because the editor runs without ICU.</summary>
public static class SearchText
{
    public static string Normalize(string? text)
    {
        var builder = new StringBuilder();
        foreach (var c in text ?? "")
        {
            var plain = IdGenerator.Unaccent(c);
            if (char.IsLetterOrDigit(plain)) builder.Append(char.ToLowerInvariant(plain));
            else if (builder.Length > 0 && builder[^1] != ' ') builder.Append(' ');
        }

        return builder.ToString().TrimEnd();
    }

    public static string[] Words(string? text) => Normalize(text).Split(' ', StringSplitOptions.RemoveEmptyEntries);

    /// <summary>How well a typed word matches a known one, from 0 (not at all) to 4 (the same).</summary>
    public static int Match(string typed, string word)
    {
        if (typed == word) return 4;
        if (typed.Length >= 2 && word.StartsWith(typed, StringComparison.Ordinal)) return 3;
        if (word.Length >= 4 && typed.StartsWith(word, StringComparison.Ordinal)) return 2;
        return typed.Length >= 5 && word.Length >= 5 && OneTypoApart(typed, word) ? 2 : 0;
    }

    /// <summary>One letter changed, missing, extra or swapped with the next one.</summary>
    internal static bool OneTypoApart(string a, string b)
    {
        if (Math.Abs(a.Length - b.Length) > 1) return false;
        var start = 0;
        while (start < a.Length && start < b.Length && a[start] == b[start]) start++;
        var (restA, restB) = (a[start..], b[start..]);
        if (restA.Length > restB.Length) return restA[1..] == restB;
        if (restB.Length > restA.Length) return restB[1..] == restA;
        if (restA.Length == 0 || restA[1..] == restB[1..]) return true;
        return restA[0] == restB[1] && restA[1] == restB[0] && restA[2..] == restB[2..];
    }
}
