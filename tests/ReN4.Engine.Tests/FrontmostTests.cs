namespace ReN4.Engine.Tests;

/// <summary>Profiles that wake up for an app, and the manual profile that comes back afterwards.</summary>
public class FrontmostTests
{
    private const string Editor = "com.test.editor";

    private static string Colored(string id, string color, string extra = "") => J.Simple(id,
        J.Key("1,1", $"\"style\": {{ \"background\": \"{color}\" }}"), extra: extra);

    private static bool Shows(EngineHarness h, byte r, byte g, byte b) =>
        TestImages.IsNear(TestImages.Pixel(h.Deck.KeyImage(0)!, 56, 56), r, g, b);

    /// <summary>"a-main" is the profile the user picks by hand; "z-editor" belongs to the editor app.</summary>
    private static async Task<EngineHarness> StartAsync(string? frontmostAtStart = null)
    {
        var h = new EngineHarness(withFrontmost: true);
        h.WriteProfile("a-main", Colored("a-main", "#FF0000"));
        h.WriteProfile("z-editor", Colored("z-editor", "#0000FF", $", \"activateWhen\": {{ \"apps\": [\"{Editor}\"] }}"));
        h.Frontmost!.Set(frontmostAtStart);
        await h.StartAsync();
        return h;
    }

    [Fact]
    public async Task The_app_of_a_profile_brings_that_profile_up()
    {
        await using var h = await StartAsync();
        Assert.Equal("a-main", h.Engine.GetStatus().ActiveProfileId);

        h.Frontmost!.Switch(Editor);
        await h.IdleAsync();

        Assert.Equal("z-editor", h.Engine.GetStatus().ActiveProfileId);
        Assert.True(Shows(h, 0, 0, 255));
    }

    [Fact]
    public async Task Leaving_the_app_brings_the_manual_profile_back()
    {
        await using var h = await StartAsync();
        h.Frontmost!.Switch(Editor);
        await h.IdleAsync();

        h.Frontmost.Switch("com.test.other");
        await h.IdleAsync();

        Assert.Equal("a-main", h.Engine.GetStatus().ActiveProfileId);
        Assert.True(Shows(h, 255, 0, 0));
    }

    [Fact]
    public async Task The_app_that_is_already_in_front_when_starting_picks_its_profile()
    {
        await using var h = await StartAsync(frontmostAtStart: Editor);

        Assert.Equal("z-editor", h.Engine.GetStatus().ActiveProfileId);
        Assert.Equal(Editor, h.Engine.GetStatus().FrontmostApp);
    }

    [Fact]
    public async Task The_status_reports_the_app_in_front()
    {
        await using var h = await StartAsync();

        h.Frontmost!.Switch("com.test.other");
        await h.IdleAsync();

        Assert.Equal("com.test.other", h.Engine.GetStatus().FrontmostApp);
    }

    [Fact]
    public async Task An_app_no_profile_asks_for_changes_nothing()
    {
        await using var h = await StartAsync();
        var draws = h.Deck.DrawCount;

        h.Frontmost!.Switch("com.test.other");
        await h.IdleAsync();

        Assert.Equal("a-main", h.Engine.GetStatus().ActiveProfileId);
        Assert.Equal(draws, h.Deck.DrawCount);
    }

    [Fact]
    public async Task Bundle_ids_are_compared_ignoring_case()
    {
        await using var h = await StartAsync();

        h.Frontmost!.Switch(Editor.ToUpperInvariant());
        await h.IdleAsync();

        Assert.Equal("z-editor", h.Engine.GetStatus().ActiveProfileId);
    }

    [Fact]
    public async Task A_manual_choice_made_while_the_app_is_in_front_wins_when_the_app_leaves()
    {
        await using var h = await StartAsync();
        h.Frontmost!.Switch(Editor);
        await h.IdleAsync();

        await h.Engine.ActivateProfileAsync("a-main");
        h.Frontmost.Switch("com.test.other");
        await h.IdleAsync();

        Assert.Equal("a-main", h.Engine.GetStatus().ActiveProfileId);
        Assert.Equal("a-main", h.Db.Devices.Get("owner", h.Deck.Serial)!.ProfileId);
    }

    [Fact]
    public async Task The_automatic_profile_is_not_saved_as_the_manual_one()
    {
        await using var h = await StartAsync();
        h.Frontmost!.Switch(Editor);
        await h.IdleAsync();

        var saved = h.Db.Devices.Get("owner", h.Deck.Serial);

        Assert.True(saved is null || saved.ProfileId != "z-editor");
    }

    [Fact]
    public async Task Coming_back_the_page_of_the_manual_profile_is_the_one_shown()
    {
        await using var h = new EngineHarness(withFrontmost: true);
        h.WriteProfile("a-main", J.Profile("a-main",
            J.Page("uno", keys: J.Key("1,1", "\"style\": { \"background\": \"#FF0000\" }"))
            + ", " + J.Page("dos", keys: J.Key("1,1", "\"style\": { \"background\": \"#00FF00\" }"))));
        h.WriteProfile("z-editor", Colored("z-editor", "#0000FF", $", \"activateWhen\": {{ \"apps\": [\"{Editor}\"] }}"));
        await h.StartAsync();
        await h.Engine.ActivateProfileAsync("a-main", "dos");

        h.Frontmost!.Switch(Editor);
        await h.IdleAsync();
        h.Frontmost.Switch("com.test.other");
        await h.IdleAsync();

        Assert.Equal("dos", h.Engine.GetStatus().ActivePageId);
        Assert.True(Shows(h, 0, 255, 0));
    }

    [Fact]
    public async Task Changing_the_page_of_an_automatic_profile_does_not_make_it_manual()
    {
        await using var h = new EngineHarness(withFrontmost: true);
        h.WriteProfile("a-main", Colored("a-main", "#FF0000"));
        h.WriteProfile("z-editor", J.Profile("z-editor", J.Page("uno") + ", " + J.Page("dos"), $", \"activateWhen\": {{ \"apps\": [\"{Editor}\"] }}"));
        await h.StartAsync();
        await h.Engine.ActivateProfileAsync("a-main");
        h.Frontmost!.Switch(Editor);
        await h.IdleAsync();

        await h.Engine.ActivateProfileAsync("z-editor", "dos");
        Assert.Equal("dos", h.Engine.GetStatus().ActivePageId);
        h.Frontmost.Switch("com.test.other");
        await h.IdleAsync();

        Assert.Equal("a-main", h.Engine.GetStatus().ActiveProfileId);
    }

    [Fact]
    public async Task Moving_between_two_apps_of_the_same_profile_does_not_redraw()
    {
        await using var h = new EngineHarness(withFrontmost: true);
        h.WriteProfile("a-main", Colored("a-main", "#FF0000"));
        h.WriteProfile("z-editor", Colored("z-editor", "#0000FF", ", \"activateWhen\": { \"apps\": [\"com.test.uno\", \"com.test.dos\"] }"));
        await h.StartAsync();
        h.Frontmost!.Switch("com.test.uno");
        await h.IdleAsync();
        var draws = h.Deck.DrawCount;

        h.Frontmost.Switch("com.test.dos");
        await h.IdleAsync();

        Assert.Equal("z-editor", h.Engine.GetStatus().ActiveProfileId);
        Assert.Equal(draws, h.Deck.DrawCount);
    }

    [Fact]
    public async Task Without_a_frontmost_service_profiles_are_never_switched_by_app()
    {
        await using var h = new EngineHarness();
        h.WriteProfile("a-main", Colored("a-main", "#FF0000"));
        h.WriteProfile("z-editor", Colored("z-editor", "#0000FF", $", \"activateWhen\": {{ \"apps\": [\"{Editor}\"] }}"));

        await h.StartAsync();

        Assert.Equal("a-main", h.Engine.GetStatus().ActiveProfileId);
        Assert.Null(h.Engine.GetStatus().FrontmostApp);
    }
}
