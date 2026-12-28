using ReN4.Web.Api;

namespace ReN4.Web.Editing;

public enum IconStyle
{
    Fill,
    Line,
}

/// <summary>What an icon is once the suffix of its variant is taken off its name.</summary>
/// <param name="Rank">How far it is from the plain drawing of its style; the smallest one stands for the others.</param>
public sealed record IconVariant(string Family, string Name, IconStyle Style, int Rank);

/// <summary>
/// The collections of Iconify the editor knows: which ones are searched first and how each one names the variants of a
/// drawing. It is the only place to change when a collection is added.
/// </summary>
public static class IconCollections
{
    /// <summary>
    /// Searched first: large, consistent and with an accepted licence. The host drops any that is not offered, so a
    /// collection that goes away does not break the search.
    /// </summary>
    public static IReadOnlyList<string> Preferred { get; } =
        ["material-symbols", "tabler", "mdi", "ph", "lucide", "mingcute", "bi"];

    /// <summary>Searched for a word as typed: the good ones and the logos of brands, which the guess may have missed.</summary>
    public static IReadOnlyList<string> Written { get; } = [.. Preferred, "simple-icons"];

    /// <summary>Searched with «Solo animados».</summary>
    public static IReadOnlyList<string> Animated { get; } = ["svg-spinners", "line-md"];

    /// <param name="Plain">The style of a name without suffix.</param>
    /// <param name="Suffixes">The words that only say which variant it is, the plainest first.</param>
    private sealed record Naming(IconStyle Plain, string[] Suffixes);

    private static readonly Dictionary<string, Naming> Families = new(StringComparer.Ordinal)
    {
        ["material-symbols"] = new(IconStyle.Fill, ["outline", "rounded", "sharp"]),
        ["mdi"] = new(IconStyle.Fill, ["outline"]),
        ["tabler"] = new(IconStyle.Line, ["filled"]),
        ["ph"] = new(IconStyle.Line, ["fill", "duotone", "bold", "light", "thin"]),
        ["lucide"] = new(IconStyle.Line, []),
        ["mingcute"] = new(IconStyle.Fill, ["line", "fill"]),
        ["bi"] = new(IconStyle.Line, ["fill"]),
        ["solar"] = new(IconStyle.Line, ["linear", "bold", "outline", "broken", "duotone"]),
        ["fluent"] = new(IconStyle.Line, ["regular", "filled", "light"]),
        ["ri"] = new(IconStyle.Line, ["line", "fill"]),
    };

    // Used for the rest when searching every collection. «-light» or «-line» are left alone: there they are part of the name.
    private static readonly string[] Common = ["outline", "rounded", "sharp", "filled", "fill", "solid", "regular", "linear", "duotone", "twotone"];

    private static readonly HashSet<string> FilledSets = new(StringComparer.Ordinal) { "ic", "ion", "game-icons", "simple-icons", "el" };

    public static IconVariant Variant(string prefix, string name)
    {
        var family = prefix switch
        {
            "material-symbols-light" => "material-symbols",
            "fa-solid" or "fa-regular" => "fa",
            "fa6-solid" or "fa6-regular" => "fa6",
            "heroicons-solid" or "heroicons-outline" => "heroicons",
            _ => prefix,
        };
        if (prefix == "ic") return Google(name);

        var naming = Families.GetValueOrDefault(family) ?? new Naming(
            FilledSets.Contains(family) || prefix.Contains("solid", StringComparison.Ordinal) || prefix.Contains("fill", StringComparison.Ordinal)
                ? IconStyle.Fill : IconStyle.Line,
            Common);
        var parts = name.Split('-').ToList();
        List<string> removed = [];
        while (parts.Count > 1 && naming.Suffixes.Contains(parts[^1]))
        {
            removed.Add(parts[^1]);
            parts.RemoveAt(parts.Count - 1);
            // Fluent writes the size before the style: «play-24-filled».
            if (family == "fluent" && parts.Count > 1 && int.TryParse(parts[^1], out _)) parts.RemoveAt(parts.Count - 1);
        }

        var line = removed.Any(s => s is "outline" or "line" or "linear" or "regular" or "light" or "thin" or "broken");
        var fill = removed.Any(s => s is "fill" or "filled" or "solid" or "bold" or "duotone");
        // «bold» of Phosphor is a thicker line, and «line-duotone» of Solar is a line.
        if (family == "ph" && removed.Contains("bold")) (line, fill) = (true, false);
        if (family == "solar" && removed.Contains("duotone") && name.Contains("line-duotone", StringComparison.Ordinal))
        {
            (line, fill) = (true, false);
            if (parts.Count > 1 && parts[^1] == "line") parts.RemoveAt(parts.Count - 1);
        }

        var style = line ? IconStyle.Line : fill ? IconStyle.Fill : naming.Plain;
        var rank = removed.Sum(s => Array.IndexOf(naming.Suffixes, s) + 1) + (prefix == family ? 0 : 10);
        return new IconVariant(family, string.Join('-', parts), style, rank);
    }

    private static readonly (string, string)[] Opposites = [("left", "right"), ("up", "down"), ("in", "out")];

    /// <summary>The names an icon of exactly <paramref name="word"/> goes by, brands and logos included.</summary>
    public static IReadOnlyList<string> Spellings(string word) => [word, "brand-" + word, word + "-logo"];

    public static bool IsNamed(string prefix, string name, string word) => Spellings(word).Contains(Variant(prefix, name).Name);

    /// <summary>
    /// The icons found for one idea as they are shown: one filled and one outlined drawing per family and name, the exact
    /// name first, then those that start with it, and among those alike a different collection each time. Drawings that
    /// point against the first name asked are left out.
    /// </summary>
    /// <param name="terms">The names that were asked.</param>
    public static IReadOnlyList<OnlineIconRef> Arrange(IEnumerable<OnlineIconRef> found, IReadOnlyList<string> terms)
    {
        var drawings = new Dictionary<(string Family, string Name, IconStyle Style), (OnlineIconRef Icon, IconVariant Variant, int Order)>();
        var order = 0;
        // Only the first name orients the idea: «rotate» also asks «rotate-right», and both sides are wanted.
        var asked = SearchText.Words(terms.Count > 0 ? terms[0] : null).ToHashSet(StringComparer.Ordinal);
        var unwanted = Opposites.SelectMany(pair => new[] { pair, (pair.Item2, pair.Item1) })
            .Where(pair => asked.Contains(pair.Item1) && !asked.Contains(pair.Item2))
            .Select(pair => pair.Item2).ToList();
        foreach (var icon in found.Where(i => !i.Name.Split('-').Any(unwanted.Contains)))
        {
            var variant = Variant(icon.Prefix, icon.Name);
            var key = (variant.Family, variant.Name, variant.Style);
            if (!drawings.TryGetValue(key, out var best)) drawings[key] = (icon, variant, order++);
            else if (variant.Rank < best.Variant.Rank) drawings[key] = (icon, variant, best.Order);
        }

        var slugs = terms.Select(t => string.Join('-', SearchText.Words(t))).ToList();
        List<OnlineIconRef> arranged = [];
        foreach (var tier in drawings.Values.OrderBy(d => d.Order).GroupBy(d => Closeness(d.Variant.Name, slugs)).OrderBy(g => g.Key))
        {
            var queues = tier.GroupBy(d => d.Variant.Family).Select(g => new Queue<OnlineIconRef>(g.Select(d => d.Icon))).ToList();
            while (queues.Count > 0)
            {
                arranged.AddRange(queues.Select(q => q.Dequeue()));
                queues.RemoveAll(q => q.Count == 0);
            }
        }

        return arranged;
    }

    private static int Closeness(string name, List<string> terms)
    {
        if (terms.Contains(name)) return 0;
        var wrapped = $"-{name}-";
        if (terms.Any(t => wrapped.StartsWith($"-{t}-", StringComparison.Ordinal))) return 1;
        return terms.Any(t => wrapped.Contains($"-{t}-", StringComparison.Ordinal)) ? 2 : 3;
    }

    // Material Icons of Google writes the variant first: «outline-home».
    private static IconVariant Google(string name)
    {
        string[] prefixes = ["baseline", "outline", "round", "sharp", "twotone"];
        var at = Array.FindIndex(prefixes, p => name.StartsWith(p + "-", StringComparison.Ordinal));
        return at < 0
            ? new IconVariant("ic", name, IconStyle.Fill, 0)
            : new IconVariant("ic", name[(prefixes[at].Length + 1)..], prefixes[at] == "outline" ? IconStyle.Line : IconStyle.Fill, at);
    }
}
