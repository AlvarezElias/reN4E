namespace ReN4.Web.Editing;

public enum ImageFilter
{
    All,
    Icons,
    Gifs,
}

/// <summary>How the image picker reads what was typed, and what it says when nothing comes up.</summary>
public static class ImageText
{
    /// <summary>
    /// The same search in English, or with its mistake corrected, when the editor knows it, so «musica» also finds
    /// «music». Null when it adds nothing.
    /// </summary>
    public static string? Alternative(string query)
    {
        var plan = IconQuery.Understand(query);
        if (!plan.Interpreted) return null;
        var term = plan.Term.Replace('-', ' ');
        return string.Equals(term, SearchText.Normalize(query), StringComparison.Ordinal) ? null : term;
    }

    /// <summary>The rule of the host's search: all the words typed, or all the words of the translation.</summary>
    public static bool Matches(string text, string query) => Matcher(query)(text);

    /// <summary><see cref="Matches"/> for many texts: what was typed is read once.</summary>
    public static Func<string, bool> Matcher(string query)
    {
        var words = SearchText.Words(query);
        if (words.Length == 0) return _ => true;
        var other = SearchText.Words(Alternative(query));
        return text =>
        {
            var haystack = SearchText.Normalize(text);
            return ContainsAll(haystack, words) || ContainsAll(haystack, other);
        };

        static bool ContainsAll(string haystack, string[] words) =>
            words.Length > 0 && words.All(word => haystack.Contains(word, StringComparison.Ordinal));
    }

    public static string Nothing(string query, ImageFilter filter, string? packId)
    {
        if (!string.IsNullOrWhiteSpace(query)) return $"No hay nada en tu Mac para “{query.Trim()}”. Podés buscarlo en internet.";
        if (packId is not null) return "Este pack no tiene imágenes de este tipo.";
        var (what, one) = filter switch
        {
            ImageFilter.Gifs => ("GIF guardados", "uno"),
            ImageFilter.Icons => ("iconos guardados", "uno"),
            _ => ("imágenes guardadas", "una"),
        };
        return $"Todavía no tenés {what}. Buscá {one} en internet, arrastrá un archivo o importá un pack.";
    }
}
