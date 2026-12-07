using ReN4.Core.Runtime;

namespace ReN4.Engine.Tests;

public class NavigationTests
{
    private static string Style(string color) => $"\"style\": {{ \"background\": \"{color}\" }}";

    /// <summary>Two pages whose first key is red (a) or blue (b), both with a page action on press.</summary>
    private static string TwoPages(string pressA, string pressB) => J.Profile("dev",
        J.Page("a", keys: J.Key("1,1", Style("#FF0000") + ", " + J.OnPress(pressA)) + ", " + J.Key("1,2", Style("#00FF00")))
        + ", "
        + J.Page("b", keys: J.Key("1,1", Style("#0000FF") + ", " + J.OnPress(pressB)) + ", " + J.Key("1,2", Style("#00FF00"))));

    private static async Task<EngineHarness> StartAsync(string profile)
    {
        var h = new EngineHarness();
        h.WriteProfile("dev", profile);
        await h.StartAsync();
        return h;
    }

    [Fact]
    public async Task Next_page_changes_the_page_and_redraws_the_keys()
    {
        await using var h = await StartAsync(TwoPages(J.Act("page.next"), J.Act("page.next")));
        Assert.Equal("a", h.Engine.GetStatus().ActivePageId);
        Assert.True(TestImages.IsNear(TestImages.Pixel(h.Deck.KeyImage(0)!, 56, 56), 255, 0, 0));

        h.Deck.Press(0);
        await h.IdleAsync();

        Assert.Equal("b", h.Engine.GetStatus().ActivePageId);
        Assert.True(TestImages.IsNear(TestImages.Pixel(h.Deck.KeyImage(0)!, 56, 56), 0, 0, 255));
    }

    [Fact]
    public async Task Previous_page_goes_back_and_both_directions_wrap_around()
    {
        await using var h = await StartAsync(TwoPages(J.Act("page.previous"), J.Act("page.next")));

        h.Deck.Press(0);
        await h.IdleAsync();
        Assert.Equal("b", h.Engine.GetStatus().ActivePageId);

        h.Deck.Press(0);
        await h.IdleAsync();
        Assert.Equal("a", h.Engine.GetStatus().ActivePageId);
    }

    [Fact]
    public async Task Goto_page_jumps_to_that_page()
    {
        await using var h = await StartAsync(TwoPages(J.Act("page.goto", "\"page\": \"b\""), J.Act("page.goto", "\"page\": \"a\"")));

        h.Deck.Press(0);
        await h.IdleAsync();
        Assert.Equal("b", h.Engine.GetStatus().ActivePageId);

        h.Deck.Press(0);
        await h.IdleAsync();
        Assert.Equal("a", h.Engine.GetStatus().ActivePageId);
    }

    [Fact]
    public async Task Keys_that_look_the_same_on_both_pages_are_not_sent_again()
    {
        await using var h = await StartAsync(TwoPages(J.Act("page.next"), J.Act("page.next")));
        var sharedBefore = h.Deck.KeyDraws(1);
        var changingBefore = h.Deck.KeyDraws(0);

        h.Deck.Press(0);
        await h.IdleAsync();

        Assert.Equal(sharedBefore, h.Deck.KeyDraws(1));
        Assert.Equal(changingBefore + 1, h.Deck.KeyDraws(0));
    }

    [Fact]
    public async Task Swipe_can_turn_the_page()
    {
        await using var h = await StartAsync(J.Profile("dev",
            J.Page("a", keys: J.Key("1,1", Style("#FF0000")), strip: "\"onSwipeLeft\": " + J.Act("page.next"))
            + ", " + J.Page("b", keys: J.Key("1,1", Style("#0000FF")))));

        h.Deck.Swipe(left: true);
        await h.IdleAsync();

        Assert.Equal("b", h.Engine.GetStatus().ActivePageId);
    }

    [Fact]
    public async Task The_page_is_saved_for_this_user_and_deck()
    {
        await using var h = await StartAsync(TwoPages(J.Act("page.next"), J.Act("page.next")));

        h.Deck.Press(0);
        await h.IdleAsync();

        var state = h.Db.Devices.Get("owner", h.Deck.Serial);
        Assert.Equal("dev", state!.ProfileId);
        Assert.Equal("b", state.PageId);
    }

    [Fact]
    public async Task Switching_profile_from_an_action_activates_it_and_saves_the_choice()
    {
        await using var h = new EngineHarness();
        h.WriteProfile("a", J.Simple("a", J.Key("1,1", Style("#FF0000") + ", " + J.OnPress(J.Act("profile.switch", "\"profile\": \"b\"")))));
        h.WriteProfile("b", J.Simple("b", J.Key("1,1", Style("#0000FF"))));
        await h.StartAsync();
        Assert.Equal("a", h.Engine.GetStatus().ActiveProfileId);

        h.Deck.Press(0);
        await h.IdleAsync();

        Assert.Equal("b", h.Engine.GetStatus().ActiveProfileId);
        Assert.True(TestImages.IsNear(TestImages.Pixel(h.Deck.KeyImage(0)!, 56, 56), 0, 0, 255));
        Assert.Equal("b", h.Db.Devices.Get("owner", h.Deck.Serial)!.ProfileId);
    }

    [Fact]
    public async Task Next_and_previous_profile_cycle_through_profiles_in_id_order()
    {
        await using var h = new EngineHarness();
        var keys = J.Key("1,1", J.OnPress(J.Act("profile.next"))) + ", " + J.Key("1,2", J.OnPress(J.Act("profile.previous")));
        h.WriteProfile("a", J.Simple("a", keys));
        h.WriteProfile("b", J.Simple("b", keys));
        h.WriteProfile("c", J.Simple("c", keys));
        await h.StartAsync();
        Assert.Equal("a", h.Engine.GetStatus().ActiveProfileId);

        h.Deck.Press(0);
        await h.IdleAsync();
        Assert.Equal("b", h.Engine.GetStatus().ActiveProfileId);

        h.Deck.Press(1);
        await h.IdleAsync();
        h.Deck.Press(1);
        await h.IdleAsync();
        Assert.Equal("c", h.Engine.GetStatus().ActiveProfileId);

        h.Deck.Press(0);
        await h.IdleAsync();
        Assert.Equal("a", h.Engine.GetStatus().ActiveProfileId);
    }

    [Fact]
    public async Task Activate_command_picks_profile_and_page_and_rejects_unknown_ones()
    {
        await using var h = new EngineHarness();
        h.WriteProfile("a", J.Simple("a", J.Key("1,1", Style("#FF0000"))));
        h.WriteProfile("b", TwoPages(J.Act("page.next"), J.Act("page.next")).Replace("\"dev\"", "\"b\""));
        await h.StartAsync();

        var ok = await h.Engine.ActivateProfileAsync("b", "b");
        Assert.True(ok.Ok, ok.Message);
        var status = h.Engine.GetStatus();
        Assert.Equal(("b", "b"), (status.ActiveProfileId, status.ActivePageId));

        var noProfile = await h.Engine.ActivateProfileAsync("nada");
        var noPage = await h.Engine.ActivateProfileAsync("b", "nada");
        Assert.False(noProfile.Ok);
        Assert.False(noPage.Ok);
        Assert.Contains("nada", noProfile.Message);
        Assert.Equal("b", h.Engine.GetStatus().ActiveProfileId);
    }

    [Fact]
    public async Task A_deck_that_comes_back_restores_its_profile_and_page()
    {
        await using var h = new EngineHarness();
        h.WriteProfile("a", J.Simple("a", J.Key("1,1", Style("#FF0000"))));
        h.WriteProfile("dev", TwoPages(J.Act("page.next"), J.Act("page.next")));
        h.Db.Devices.Set("owner", "SIM-0001", "dev", "b");

        await h.StartAsync();

        var status = h.Engine.GetStatus();
        Assert.Equal(("dev", "b"), (status.ActiveProfileId, status.ActivePageId));
        Assert.True(TestImages.IsNear(TestImages.Pixel(h.Deck.KeyImage(0)!, 56, 56), 0, 0, 255));
    }

    [Fact]
    public async Task Without_a_stored_choice_the_first_profile_is_used()
    {
        await using var h = new EngineHarness();
        h.WriteProfile("zeta", J.Simple("zeta", J.Key("1,1", Style("#FF0000"))));
        h.WriteProfile("alfa", J.Simple("alfa", J.Key("1,1", Style("#0000FF"))));

        await h.StartAsync();

        Assert.Equal("alfa", h.Engine.GetStatus().ActiveProfileId);
    }
}
