using ReN4.Core.Actions;
using ReN4.Core.Model;
using ReN4.Interchange.StreamDock;

namespace ReN4.Interchange.Tests;

/// <summary>Knobs and strip that every imported page repeats are lifted into the profile (T14).</summary>
public sealed class StreamDockCommonControlsTests
{
    private const string Web = """{ "path": "https://example.org" }""";

    private static string Touchbar(params string[] children) =>
        Sd.Act("touchbar", extra: $", \"Actions\": [ {string.Join(", ", children)} ]");

    private static async Task<SdRun> ImportAsync(string root, params (string Uuid, string Actions)[] others)
    {
        var run = new SdRun();
        var dir = Sd.Profile(run.Source, "N4E-0001", "Mi N4E", root, pages: Sd.PageList("N4E-0001", others.Select(o => o.Uuid).ToArray()));
        foreach (var (uuid, actions) in others) Sd.Page(dir, uuid, actions);
        await run.ImportAsync();
        Assert.True(run.Result.Success, run.Result.ToDetailedText());
        return run;
    }

    private static (string, string) PageKnob(int x, string title = "Páginas") => ($"{x},0", Sd.Act("page.change", controller: "Knob", title: title));

    private static (string, string) Key(string coordinate, string title) => (coordinate, Sd.Act("system.website", Web, title: title));

    [Fact]
    public async Task The_same_knob_on_every_page_moves_to_the_profile()
    {
        using var run = await ImportAsync(
            Sd.Actions(PageKnob(0), Key("0,1", "A")),
            ("P2-0001", Sd.Actions(PageKnob(0), Key("0,1", "B"))));

        var profile = run.Load("mi-n4e");
        Assert.Equal(2, profile.Pages.Count);
        var knob = Assert.Single(profile.Knobs!);
        Assert.Equal("1", knob.Key);
        Assert.IsType<PagePreviousAction>(knob.Value.OnRotateLeft);
        Assert.IsType<PageNextAction>(knob.Value.OnRotateRight);
        Assert.All(profile.Pages, p => Assert.Null(p.Knobs));
        Assert.All(profile.Pages, p => Assert.Single(p.Keys!));
    }

    [Fact]
    public async Task Knobs_that_differ_stay_on_their_pages()
    {
        using var run = await ImportAsync(
            Sd.Actions(PageKnob(0, "Una"), Key("0,1", "A")),
            ("P2-0001", Sd.Actions(PageKnob(0, "Otra"), Key("0,1", "B"))));

        var profile = run.Load("mi-n4e");
        Assert.Null(profile.Knobs);
        Assert.Equal("Una", profile.Pages[0].Knobs!["1"].Title);
        Assert.Equal("Otra", profile.Pages[1].Knobs!["1"].Title);
    }

    [Fact]
    public async Task Only_the_knobs_that_match_move_and_the_rest_stay()
    {
        using var run = await ImportAsync(
            Sd.Actions(PageKnob(0), PageKnob(1, "Uno"), Key("0,1", "A")),
            ("P2-0001", Sd.Actions(PageKnob(0), PageKnob(1, "Dos"), Key("0,1", "B"))));

        var profile = run.Load("mi-n4e");
        Assert.Equal(["1"], profile.Knobs!.Keys);
        Assert.Equal(["2"], profile.Pages[0].Knobs!.Keys);
        Assert.Equal("Uno", profile.Pages[0].Knobs!["2"].Title);
        Assert.Equal("Dos", profile.Pages[1].Knobs!["2"].Title);
    }

    [Fact]
    public async Task A_knob_missing_on_one_page_is_not_common()
    {
        using var run = await ImportAsync(
            Sd.Actions(PageKnob(0), Key("0,1", "A")),
            ("P2-0001", Sd.Actions(Key("0,1", "B"))));

        var profile = run.Load("mi-n4e");
        Assert.Null(profile.Knobs);
        Assert.NotNull(profile.Pages[0].Knobs);
        Assert.Null(profile.Pages[1].Knobs);
    }

    [Fact]
    public async Task With_a_single_page_nothing_moves()
    {
        using var run = await ImportAsync(Sd.Actions(PageKnob(0), Key("0,1", "A")));

        var profile = run.Load("mi-n4e");
        Assert.Null(profile.Knobs);
        Assert.NotNull(profile.Pages[0].Knobs);
    }

    [Fact]
    public async Task The_same_strip_zones_move_and_different_ones_stay()
    {
        using var run = await ImportAsync(
            Sd.Actions(("touchbar", Touchbar(Sd.Act("touchbar.mute"), Sd.Act("touchbar.playpause"))), Key("0,1", "A")),
            ("P2-0001", Sd.Actions(("touchbar", Touchbar(Sd.Act("touchbar.mute"), Sd.Act("touchbar.nexttrack"))), Key("0,1", "B"))));

        var profile = run.Load("mi-n4e");
        var common = Assert.Single(profile.Strip!.Zones!);
        Assert.Equal("1", common.Key);
        Assert.IsType<AudioMuteAction>(common.Value.OnTap);
        Assert.Equal(["2"], profile.Pages[0].Strip!.Zones!.Keys);
        Assert.IsType<MediaAction>(profile.Pages[1].Strip!.Zones!["2"].OnTap);
    }

    [Fact]
    public async Task Report_locations_follow_the_actions_that_moved()
    {
        using var run = await ImportAsync(
            Sd.Actions(PageKnob(0), PageKnob(1, "Uno"), Key("0,1", "A")),
            ("P2-0001", Sd.Actions(PageKnob(0), PageKnob(1, "Dos"), Key("0,1", "B"))));

        var targets = run.Result.Actions.Select(a => a.TargetLocation).Where(t => t is not null).ToList();
        Assert.Contains("mi-n4e/knobs/1", targets);
        Assert.DoesNotContain("mi-n4e/pages/0/knobs/1", targets);
        Assert.Contains("mi-n4e/pages/0/knobs/2", targets);
        Assert.Contains("mi-n4e/pages/1/knobs/2", targets);
    }

    [Fact]
    public async Task The_imported_profile_with_common_knobs_validates_and_loads()
    {
        using var run = await ImportAsync(
            Sd.Actions(PageKnob(0), Key("0,1", "A")),
            ("P2-0001", Sd.Actions(PageKnob(0), Key("0,1", "B"))));

        var loaded = await new ReN4.Core.Storage.ProfileStore(run.Store).LoadAsync("mi-n4e");

        Assert.True(loaded.IsUsable);
        Assert.DoesNotContain(loaded.Issues, i => i.Severity == ReN4.Core.Validation.IssueSeverity.Error);
        Assert.True(ProfileControls.Knob(loaded.Profile!, loaded.Profile!.Pages[1], "1")!.Value.IsCommon);
    }
}
