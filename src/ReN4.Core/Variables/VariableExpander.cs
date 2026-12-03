namespace ReN4.Core.Variables;

/// <summary>Expansion of <c>${name}</c> variables and of a leading <c>~</c> in paths.</summary>
public static class VariableExpander
{
    public static bool IsValidName(string name)
    {
        if (name.Length == 0 || !(char.IsAsciiLetter(name[0]) || name[0] == '_')) return false;
        foreach (var c in name)
        {
            if (!(char.IsAsciiLetterOrDigit(c) || c == '_')) return false;
        }

        return true;
    }

    /// <summary>Names referenced as <c>${name}</c>, in order of appearance.</summary>
    public static IReadOnlyList<string> FindReferences(string? text)
    {
        var names = new List<string>();
        Scan(text, (name, _, _) => names.Add(name));
        return names;
    }

    /// <summary>Replaces defined variables once (no recursion); undefined ones stay as written.</summary>
    public static string Expand(string text, IReadOnlyDictionary<string, string>? variables)
    {
        if (variables is null or { Count: 0 } || !text.Contains("${", StringComparison.Ordinal)) return text;

        var result = new System.Text.StringBuilder();
        var last = 0;
        Scan(text, (name, start, end) =>
        {
            if (!variables.TryGetValue(name, out var value)) return;
            result.Append(text, last, start - last).Append(value);
            last = end;
        });
        return result.Append(text, last, text.Length - last).ToString();
    }

    /// <summary>
    /// Expands variables and then a leading "~" (alone or followed by "/"). Variables go first
    /// because a variable value may itself start with "~".
    /// </summary>
    public static string ExpandPath(string text, IReadOnlyDictionary<string, string>? variables, string homeDirectory)
    {
        var expanded = Expand(text, variables);
        if (expanded == "~") return homeDirectory;
        if (expanded.StartsWith("~/", StringComparison.Ordinal))
        {
            return homeDirectory.TrimEnd('/') + expanded[1..];
        }

        return expanded;
    }

    private static void Scan(string? text, Action<string, int, int> onReference)
    {
        if (text is null) return;
        var i = 0;
        while ((i = text.IndexOf("${", i, StringComparison.Ordinal)) >= 0)
        {
            var close = text.IndexOf('}', i + 2);
            if (close < 0) return;
            var name = text.AsSpan(i + 2, close - i - 2).ToString();
            if (IsValidName(name))
            {
                onReference(name, i, close + 1);
                i = close + 1;
            }
            else
            {
                i += 2;
            }
        }
    }
}
