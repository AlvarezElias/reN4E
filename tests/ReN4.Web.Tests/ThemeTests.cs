using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using ReN4.Web.Services;

namespace ReN4.Web.Tests;

/// <summary>Reads the real stylesheet, so a colour that stops being readable fails here.</summary>
public partial class ThemeTests
{
    private static string Css(string file, [CallerFilePath] string here = "") =>
        File.ReadAllText(Path.Combine(Path.GetDirectoryName(here)!, "../../src/ReN4.Web/wwwroot/css", file));

    [GeneratedRegex(@"^(?<selector>[^\n{]*\[data-theme=""(?<id>\w+)""\]) \{(?<body>.*?)^\}", RegexOptions.Singleline | RegexOptions.Multiline)]
    private static partial Regex Blocks();

    [GeneratedRegex(@"--(?<name>[\w-]+): (?:light-dark\((?<light>#\w{6}), (?<dark>#\w{6})\)|(?<both>#\w{6}));")]
    private static partial Regex Tokens();

    [GeneratedRegex(@"var\(--(?<name>[\w-]+)")]
    private static partial Regex Uses();

    private static Dictionary<string, string> Colors(string theme, bool dark)
    {
        var body = Blocks().Matches(Css("themes.css")).Single(m => m.Groups["id"].Value == theme).Groups["body"].Value;
        return Tokens().Matches(body).ToDictionary(
            m => m.Groups["name"].Value,
            m => m.Groups["both"].Success ? m.Groups["both"].Value : m.Groups[dark ? "dark" : "light"].Value);
    }

    private static double Luminance(string color)
    {
        double Channel(int at)
        {
            var value = int.Parse(color.AsSpan(at, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture) / 255.0;
            return value <= 0.04045 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
        }

        return 0.2126 * Channel(1) + 0.7152 * Channel(3) + 0.0722 * Channel(5);
    }

    private static double Contrast(string a, string b)
    {
        var (x, y) = (Luminance(a), Luminance(b));
        return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
    }

    public static TheoryData<string, bool> Modes()
    {
        var data = new TheoryData<string, bool>();
        foreach (var theme in Theme.All)
        {
            data.Add(theme.Id, true);
            data.Add(theme.Id, false);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void Every_theme_meets_the_contrast_of_wcag_aa(string theme, bool dark)
    {
        var colors = Colors(theme, dark);
        (string Front, string Back, double Minimum)[] pairs =
        [
            .. from back in new[] { "bg", "surface", "surface-2", "surface-3", "field" }
               from front in new[] { "text", "muted" }
               select (front, back, 4.5),
            ("link", "bg", 4.5), ("link", "surface", 4.5), ("link", "surface-2", 4.5),
            ("action-text", "action", 4.5), ("select-text", "select-bg", 4.5), ("muted", "select-bg", 4.5),
            ("on-warn", "warn", 4.5), ("warn", "warn-bg", 4.5), ("text", "warn-bg", 4.5), ("warn", "surface", 4.5),
            ("permit", "permit-bg", 4.5), ("ok", "ok-bg", 4.5), ("text", "ok-bg", 4.5),
            ("error", "error-bg", 4.5), ("text", "error-bg", 4.5), ("link", "error-bg", 4.5),
            ("error", "surface", 4.5), ("error", "surface-2", 4.5),
            ("action", "bg", 3), ("action", "surface", 3), ("select", "surface", 3), ("select", "bg", 3), ("select", "select-bg", 3),
            ("control-line", "surface", 3), ("control-line", "field", 3), ("focus", "bg", 3), ("focus", "surface", 3), ("off", "bg", 3),
            ("deck-selected", "deck", 3), ("deck-ok", "deck", 3), ("deck-warn", "deck", 3), ("deck-permit", "deck", 3), ("deck-error", "deck", 3),
        ];

        var low = pairs.Where(p => Contrast(colors[p.Front], colors[p.Back]) < p.Minimum)
            .Select(p => $"{p.Front}/{p.Back}: {Contrast(colors[p.Front], colors[p.Back]):0.00} < {p.Minimum}");
        Assert.Empty(low);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void Selection_unsaved_permission_error_and_in_use_never_share_a_colour(string theme, bool dark)
    {
        var colors = Colors(theme, dark);
        string[] roles = ["select", "warn", "permit", "error", "ok"];
        Assert.Equal(roles.Length, roles.Select(r => colors[r]).Distinct().Count());
    }

    [Fact]
    public void The_picker_and_the_stylesheet_offer_the_same_themes_with_the_same_colours()
    {
        var ids = Blocks().Matches(Css("themes.css")).Select(m => m.Groups["id"].Value);
        Assert.Equal(Theme.All.Select(t => t.Id), ids);

        var names = Colors(Theme.All[0].Id, true).Keys;
        Assert.All(Theme.All, t => Assert.Equal(names, Colors(t.Id, true).Keys));
    }

    [Fact]
    public void Every_colour_the_editor_uses_is_defined()
    {
        var app = Css("app.css");
        var defined = Regex.Matches(app + Css("themes.css"), @"--(?<name>[\w-]+):").Select(m => m.Groups["name"].Value).ToHashSet();
        var used = Uses().Matches(app).Select(m => m.Groups["name"].Value).ToHashSet();
        Assert.Subset(defined, used);
    }
}
