using ReN4.Core.Runtime;

namespace ReN4.Engine.Tests;

/// <summary>Knobs and strip defined in the profile apply to every page; a page replaces them one by one.</summary>
public class CommonControlsTests
{
    private static string Style(string color) => $"\"style\": {{ \"background\": \"{color}\" }}";

    private static string CommonKnobs(string knobs, string? strip = null) =>
        $", \"knobs\": {{ {knobs} }}" + (strip is null ? "" : $", \"strip\": {{ {strip} }}");

    private static async Task<EngineHarness> StartAsync(string profile)
    {
        var h = new EngineHarness();
        h.WriteProfile("dev", profile);
        await h.StartAsync();
        return h;
    }

    private static string Keys => J.Key("1,1", Style("#FF0000"));

    [Fact]
    public async Task A_common_knob_works_on_a_page_that_defines_no_knobs()
    {
        await using var h = await StartAsync(J.Profile("dev",
            J.Page("a", keys: Keys) + ", " + J.Page("b", keys: Keys),
            CommonKnobs(J.Knob(2, J.OnPress(J.Media("playpause"))))));

        h.Deck.PressKnob(1);
        await h.IdleAsync();

        Assert.Equal(["media:PlayPause"], h.Calls.Lines);
        Assert.Contains(h.Runs, r => r.ActionPointer == "/knobs/2/onPress");
    }

    [Fact]
    public async Task A_page_knob_replaces_the_common_one_entirely()
    {
        await using var h = await StartAsync(J.Profile("dev",
            J.Page("a", keys: Keys, knobs: J.Knob(1, "\"onRotateRight\": " + J.Media("previous"))),
            CommonKnobs(J.Knob(1, "\"onRotateRight\": " + J.Media("next") + ", " + J.OnPress(J.Media("playpause"))))));

        h.Deck.RotateRight(0, 1);
        h.Deck.PressKnob(0);
        await h.AdvanceAsync(60);
        await h.IdleAsync();

        // The press is not inherited: the page's knob has none.
        Assert.Equal(["media:Previous"], h.Calls.Lines);
        Assert.Contains(h.Runs, r => r.ActionPointer == "/pages/0/knobs/1/onRotateRight");
    }

    [Fact]
    public async Task An_empty_page_knob_leaves_the_common_one_blank_on_that_page()
    {
        await using var h = await StartAsync(J.Profile("dev",
            J.Page("a", keys: Keys, knobs: "\"1\": {}"),
            CommonKnobs(J.Knob(1, J.OnPress(J.Media("playpause"))))));

        h.Deck.PressKnob(0);
        await h.IdleAsync();

        Assert.Empty(h.Calls.Lines);
        Assert.Empty(h.Runs);
    }

    [Fact]
    public async Task Pages_change_what_the_knob_does()
    {
        await using var h = await StartAsync(J.Profile("dev",
            J.Page("a", keys: J.Key("1,1", J.OnPress(J.Act("page.next"))))
            + ", " + J.Page("b", keys: Keys, knobs: "\"1\": {}") ,
            CommonKnobs(J.Knob(1, J.OnPress(J.Media("playpause"))))));

        h.Deck.PressKnob(0);
        await h.IdleAsync();
        Assert.Equal(["media:PlayPause"], h.Calls.Lines);

        h.Deck.Press(0);
        await h.IdleAsync();
        Assert.Equal("b", h.Engine.GetStatus().ActivePageId);

        h.Deck.PressKnob(0);
        await h.IdleAsync();
        Assert.Equal(["media:PlayPause"], h.Calls.Lines);
    }

    [Fact]
    public async Task A_common_zone_runs_on_every_page_and_a_page_can_replace_it()
    {
        await using var h = await StartAsync(J.Profile("dev",
            J.Page("a", keys: J.Key("1,1", J.OnPress(J.Act("page.next"))))
            + ", " + J.Page("b", keys: Keys, strip: "\"zones\": { \"1\": { \"onTap\": " + J.Media("previous") + " } }"),
            CommonKnobs(J.Knob(4, "\"title\": \"x\""), "\"zones\": { \"1\": { \"onTap\": " + J.Media("next") + " } }")));

        h.Deck.Tap(0);
        await h.IdleAsync();
        Assert.Equal(["media:Next"], h.Calls.Lines);
        Assert.Contains(h.Runs, r => r.ActionPointer == "/strip/zones/1/onTap");

        h.Deck.Press(0);
        await h.IdleAsync();
        h.Deck.Tap(0);
        await h.IdleAsync();
        Assert.Equal(["media:Next", "media:Previous"], h.Calls.Lines);
    }

    [Fact]
    public async Task A_zone_without_action_presses_the_common_knob_below()
    {
        await using var h = await StartAsync(J.Profile("dev", J.Page("a", keys: Keys),
            CommonKnobs(J.Knob(3, J.OnPress(J.Media("playpause"))))));

        h.Deck.Tap(2);
        await h.IdleAsync();

        Assert.Equal(["media:PlayPause"], h.Calls.Lines);
        Assert.Contains(h.Runs, r => r.ActionPointer == "/knobs/3/onPress");
    }

    [Fact]
    public async Task Each_swipe_is_inherited_on_its_own()
    {
        await using var h = await StartAsync(J.Profile("dev",
            J.Page("a", keys: Keys, strip: "\"onSwipeLeft\": " + J.Media("previous")),
            CommonKnobs(J.Knob(4, "\"title\": \"x\""),
                "\"onSwipeLeft\": " + J.Media("next") + ", \"onSwipeRight\": " + J.Media("playpause"))));

        h.Deck.Swipe(left: true);
        await h.IdleAsync();
        h.Deck.Swipe(left: false);
        await h.IdleAsync();

        Assert.Equal(["media:Previous", "media:PlayPause"], h.Calls.Lines);
        Assert.Contains(h.Runs, r => r.ActionPointer == "/pages/0/strip/onSwipeLeft");
        Assert.Contains(h.Runs, r => r.ActionPointer == "/strip/onSwipeRight");
    }

    [Fact]
    public async Task Zones_show_the_title_of_the_common_knob_and_follow_page_overrides()
    {
        await using var h = await StartAsync(J.Profile("dev",
            J.Page("a", keys: J.Key("1,1", J.OnPress(J.Act("page.next"))))
            + ", " + J.Page("b", keys: Keys, knobs: "\"1\": {}"),
            CommonKnobs(J.Knob(1, "\"title\": \"Volumen\""))));

        Assert.NotEqual(h.Deck.ZoneImage(0), h.Deck.ZoneImage(1));
        var withTitle = h.Deck.ZoneImage(0);

        h.Deck.Press(0);
        await h.IdleAsync();

        Assert.Equal(h.Deck.ZoneImage(1), h.Deck.ZoneImage(0));
        Assert.NotEqual(withTitle, h.Deck.ZoneImage(0));
    }

    [Fact]
    public async Task Turning_a_common_volume_knob_shows_the_level_in_its_zone()
    {
        await using var h = await StartAsync(J.Profile("dev", J.Page("a", keys: Keys),
            CommonKnobs(J.Knob(1, "\"title\": \"Volumen\", \"onRotateRight\": " + J.Volume(2)))));
        var before = h.Deck.ZoneImage(0);

        h.Deck.RotateRight(0, 1);
        await h.AdvanceAsync(60);
        await h.IdleAsync();
        Assert.NotEqual(before, h.Deck.ZoneImage(0));

        await h.AdvanceAsync(1500);
        await h.IdleAsync();
        Assert.Equal(before, h.Deck.ZoneImage(0));
    }

    // ---- wrap ----

    private static string ThreePages(string press) => J.Profile("dev",
        J.Page("a", keys: J.Key("1,1", J.OnPress(press)))
        + ", " + J.Page("b", keys: J.Key("1,1", J.OnPress(press)))
        + ", " + J.Page("c", keys: J.Key("1,1", J.OnPress(press))));

    [Fact]
    public async Task Next_wraps_to_the_first_page_by_default()
    {
        await using var h = await StartAsync(ThreePages(J.Act("page.next")));

        for (var i = 0; i < 3; i++)
        {
            h.Deck.Press(0);
            await h.IdleAsync();
        }

        Assert.Equal("a", h.Engine.GetStatus().ActivePageId);
    }

    [Fact]
    public async Task Next_with_wrap_false_stays_on_the_last_page()
    {
        await using var h = await StartAsync(ThreePages(J.Act("page.next", "\"wrap\": false")));

        for (var i = 0; i < 4; i++)
        {
            h.Deck.Press(0);
            await h.IdleAsync();
        }

        Assert.Equal("c", h.Engine.GetStatus().ActivePageId);
    }

    [Fact]
    public async Task Previous_with_wrap_false_stays_on_the_first_page_and_default_wraps()
    {
        await using var h = await StartAsync(ThreePages(J.Act("page.previous", "\"wrap\": false")));
        h.Deck.Press(0);
        await h.IdleAsync();
        Assert.Equal("a", h.Engine.GetStatus().ActivePageId);

        await using var wrapping = await StartAsync(ThreePages(J.Act("page.previous")));
        wrapping.Deck.Press(0);
        await wrapping.IdleAsync();
        Assert.Equal("c", wrapping.Engine.GetStatus().ActivePageId);
    }

    [Theory]
    [InlineData("page.next", "true")]
    [InlineData("page.next", "false")]
    [InlineData("page.previous", "true")]
    [InlineData("page.previous", "false")]
    public async Task With_a_single_page_the_page_actions_do_nothing(string type, string wrap)
    {
        await using var h = await StartAsync(J.Profile("dev", J.Page("a", keys: J.Key("1,1", J.OnPress(J.Act(type, $"\"wrap\": {wrap}"))))));

        h.Deck.Press(0);
        await h.IdleAsync();

        Assert.Equal("a", h.Engine.GetStatus().ActivePageId);
        Assert.All(h.Runs, r => Assert.Equal(ActionOutcome.Succeeded, r.Outcome));
    }

    [Fact]
    public async Task A_common_page_knob_can_always_go_back_even_from_a_page_without_knobs()
    {
        await using var h = await StartAsync(J.Profile("dev",
            J.Page("a", keys: J.Key("1,1", J.OnPress(J.Act("page.next")))) + ", " + J.Page("b", keys: Keys),
            CommonKnobs(J.Knob(4, "\"onRotateLeft\": " + J.Act("page.previous", "\"wrap\": false")
                + ", \"onRotateRight\": " + J.Act("page.next", "\"wrap\": false")))));

        h.Deck.RotateRight(3, 1);
        await h.AdvanceAsync(60);
        await h.IdleAsync();
        Assert.Equal("b", h.Engine.GetStatus().ActivePageId);

        h.Deck.RotateLeft(3, 1);
        await h.AdvanceAsync(60);
        await h.IdleAsync();
        Assert.Equal("a", h.Engine.GetStatus().ActivePageId);
    }

    // ---- approvals ----

    [Fact]
    public async Task A_sensitive_common_action_is_blocked_until_approved_and_then_runs()
    {
        await using var h = await StartAsync(J.Profile("dev", J.Page("a", keys: Keys),
            CommonKnobs(J.Knob(1, J.OnPress(J.Hotkey("cmd+k"))))));

        h.Deck.PressKnob(0);
        await h.IdleAsync();
        Assert.Empty(h.Calls.Lines);
        var blocked = Assert.Single(h.Runs);
        Assert.Equal(ActionOutcome.Blocked, blocked.Outcome);
        Assert.Equal("/knobs/1/onPress", blocked.ActionPointer);

        h.Approve("dev", "/knobs/1/onPress");
        h.Deck.PressKnob(0);
        await h.IdleAsync();

        Assert.Equal(["hotkey:cmd+k"], h.Calls.Lines);
    }

    [Fact]
    public async Task Pending_approvals_count_the_common_actions()
    {
        await using var h = await StartAsync(J.Profile("dev", J.Page("a", keys: Keys),
            CommonKnobs(J.Knob(1, J.OnPress(J.Hotkey("cmd+k"))), "\"zones\": { \"2\": { \"onTap\": " + J.Hotkey("cmd+j") + " } }")));

        Assert.Equal(2, h.Engine.GetStatus().Profiles.Single(p => p.Id == "dev").PendingApprovals);
    }

    [Fact]
    public async Task Test_action_resolves_profile_level_pointers()
    {
        await using var h = await StartAsync(J.Profile("dev", J.Page("a", keys: Keys),
            CommonKnobs(J.Knob(1, J.OnPress(J.Media("playpause"))))));

        var result = await h.Engine.TestActionAsync("dev", "/knobs/1/onPress", CancellationToken.None);

        Assert.True(result.Ok, result.Message);
        Assert.Equal(["media:PlayPause"], h.Calls.Lines);
    }
}
