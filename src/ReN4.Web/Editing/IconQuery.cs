namespace ReN4.Web.Editing;

/// <summary>One idea of a search: what heads its results and the names asked for it.</summary>
/// <param name="Title">Null when the text is not in the dictionary.</param>
public sealed record PlannedGroup(string? Title, string? Symbol, IReadOnlyList<string> Terms);

/// <summary>How a text is read: which names are asked, in which order, and what to tell the person about it.</summary>
/// <param name="Idea">The Spanish name of the idea that was recognised.</param>
/// <param name="Corrected">Words as typed that were taken for another one.</param>
/// <param name="Literal">The person asked for the text exactly as written.</param>
public sealed record IconPlan(
    string Typed, IReadOnlyList<PlannedGroup> Groups, string? Idea, IReadOnlyList<string> Corrected, bool Literal = false)
{
    /// <summary>The first name asked.</summary>
    public string Term => Groups[0].Terms[0];

    /// <summary>What is searched is not just what was typed.</summary>
    public bool Interpreted => !Literal && (Idea is not null || Corrected.Count > 0);

    /// <summary>What the editor says it understood, or null when it searched the text as it came.</summary>
    public string? Explanation
    {
        get
        {
            if (Literal) return "Busqué lo que escribiste, tal cual.";
            if (!Interpreted) return null;
            var idea = Idea is null ? "" : $" ({Idea.ToLowerInvariant()})";
            var understood = $"Entendí «{Term.Replace('-', ' ')}»{idea}.";
            return Corrected.Count == 0 ? understood : $"{understood} Corregí {string.Join(" y ", Corrected.Select(w => $"«{w}»"))}.";
        }
    }

    public static IconPlan AsTyped(string query, bool literal = false) =>
        new(query.Trim(), [new PlannedGroup(null, null, [query.Trim()])], null, [], literal);
}

/// <summary>
/// Reads what was typed, without going online: an idea of <see cref="IconDictionary"/> said in Spanish or English, with a
/// typing mistake or not. Anything else, like the name of an app, is searched as it is.
/// </summary>
public static class IconQuery
{
    public const int MaxGroups = 3;
    public const int MaxTerms = 6;
    private const int MainTerms = 3;
    private const int RelatedTerms = 2;

    /// <summary>Shorter words have too many neighbours to guess which one was meant.</summary>
    private const int MinCorrected = 5;

    // Words that change nothing in a phrase: «silenciar el micrófono» is «silenciar micrófono».
    private static readonly HashSet<string> Filler = new(StringComparer.Ordinal)
    {
        "el", "la", "los", "las", "lo", "un", "una", "unos", "unas", "de", "del", "al", "mi", "mis", "para",
        "the", "a", "an", "to", "of", "my", "icono", "iconos", "icon", "boton", "button",
    };

    private static readonly Dictionary<string, IconIdea> ById = IconDictionary.Ideas.ToDictionary(i => i.Id, StringComparer.Ordinal);
    private static readonly Dictionary<string, IconIdea> Phrases = BuildPhrases();

    /// <summary>Every word spelled right, in the order in which a correction prefers them.</summary>
    private static readonly List<string> Vocabulary =
        [.. Phrases.Keys.SelectMany(p => p.Split(' ')).Concat(IconDictionary.OtherWords).Concat(Filler).Distinct(StringComparer.Ordinal)];

    private static readonly HashSet<string> Known = new(Vocabulary, StringComparer.Ordinal);

    /// <summary>The first name asked for a text.</summary>
    public static string Translate(string query) => Understand(query).Term;

    public static IconPlan Understand(string query)
    {
        var typed = query.Trim();
        var words = SearchText.Words(typed);
        if (words.Length == 0) return IconPlan.AsTyped(typed);
        if (Find(words) is { } idea) return Plan(typed, idea, []);

        var corrected = (string[])words.Clone();
        List<string> mistakes = [];
        for (var i = 0; i < words.Length; i++)
        {
            if (Correct(corrected, i) is not { } word) continue;
            corrected[i] = word;
            mistakes.Add(words[i]);
        }

        if (mistakes.Count == 0) return IconPlan.AsTyped(typed);
        return Find(corrected) is { } found
            ? Plan(typed, found, mistakes)
            : new IconPlan(typed, [new PlannedGroup(null, null, [string.Join(' ', corrected)])], null, mistakes);
    }

    private static IconPlan Plan(string typed, IconIdea idea, IReadOnlyList<string> mistakes)
    {
        IconIdea[] ideas = [idea, .. idea.Related.Take(MaxGroups - 1).Select(id => ById[id])];
        List<PlannedGroup> groups = [];
        var used = new HashSet<string>(StringComparer.Ordinal);
        var left = MaxTerms;
        for (var i = 0; i < ideas.Length; i++)
        {
            // Every idea still to come keeps room for at least one name.
            var room = Math.Min(i == 0 ? MainTerms : RelatedTerms, left - (ideas.Length - i - 1));
            var terms = ideas[i].Names.Where(n => !used.Contains(n)).Take(room).ToList();
            if (terms.Count == 0) continue;
            used.UnionWith(terms);
            left -= terms.Count;
            groups.Add(new PlannedGroup(ideas[i].Title, ideas[i].Symbol, terms));
        }

        return new IconPlan(typed, groups, idea.Title, mistakes);
    }

    private static IconIdea? Find(string[] words)
    {
        if (Phrases.TryGetValue(string.Join(' ', words), out var exact)) return exact;
        var meaningful = words.Where(w => !Filler.Contains(w)).ToArray();
        if (meaningful.Length == 0) return null;
        if (Phrases.TryGetValue(string.Join(' ', meaningful), out var short_)) return short_;
        return Phrases.GetValueOrDefault(string.Join(' ', meaningful.Select(Singular)));
    }

    // Only a word nobody knows is taken for the plural of a known one: «teams» stays the app.
    private static string Singular(string word)
    {
        if (Known.Contains(word) || word.Length < 4 || word[^1] != 's') return word;
        if (Known.Contains(word[..^1])) return word[..^1];
        return word[^2] == 'e' && Known.Contains(word[..^2]) ? word[..^2] : word;
    }

    /// <summary>The word meant by the one at <paramref name="at"/>, or null when it must stay as it is.</summary>
    private static string? Correct(string[] words, int at)
    {
        var typed = words[at];
        if (typed.Length < MinCorrected || Known.Contains(typed) || Singular(typed) != typed || !typed.All(char.IsLetter)) return null;

        var near = Vocabulary.Where(w => w.Length >= MinCorrected - 1 && SearchText.OneTypoApart(typed, w)).ToList();
        // First the one that makes the whole text an idea, then the one that starts the same.
        return near.FirstOrDefault(word =>
        {
            var tried = (string[])words.Clone();
            tried[at] = word;
            return Find(tried) is not null;
        }) ?? near.OrderByDescending(w => w[0] == typed[0]).FirstOrDefault();
    }

    private static Dictionary<string, IconIdea> BuildPhrases()
    {
        var phrases = new Dictionary<string, IconIdea>(StringComparer.Ordinal);
        foreach (var idea in IconDictionary.Ideas)
        {
            foreach (var text in idea.Words.Prepend(idea.Title))
            {
                phrases.TryAdd(SearchText.Normalize(text), idea);
            }
        }

        // The names of the icon sets ask for their idea too, when nobody said otherwise.
        foreach (var idea in IconDictionary.Ideas)
        {
            foreach (var name in idea.Names)
            {
                phrases.TryAdd(SearchText.Normalize(name), idea);
            }
        }

        return phrases;
    }
}
