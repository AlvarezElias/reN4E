using ReN4.Core.Runtime;

namespace ReN4.Engine.Tests;

public class PressCycleTests
{
    private const string Looks = """
        "states":[{"style":{"background":"#FF0000"}},{"style":{"background":"#0000FF"}}]
        """;
    private const string Actions = """
        "onPress":{"type":"media","command":"previous"},
        "states":[{"title":"A","onPress":{"type":"media","command":"next"}},{"title":"B"}]
        """;

    private static async Task<EngineHarness> StartAsync(string body)
    {
        var h = new EngineHarness();
        h.WriteProfile("dev", J.Simple("dev", J.Key("1,1", body)));
        await h.StartAsync();
        return h;
    }

    [Fact]
    public async Task Press_uses_visible_action_then_inherits_base_and_wraps()
    {
        await using var h = await StartAsync(Actions);
        var first = h.Deck.KeyImage(0);
        var draws = h.Deck.DrawCount;
        h.Deck.Press(0);
        await h.IdleAsync();
        Assert.NotEqual(first, h.Deck.KeyImage(0));
        Assert.Equal(draws + 1, h.Deck.DrawCount);
        h.Deck.Press(0);
        await h.IdleAsync();
        Assert.Equal(first, h.Deck.KeyImage(0));
        Assert.Equal(["media:Next", "media:Previous"], h.Calls.Lines);
        Assert.Equal(["/pages/0/keys/1,1/states/0/onPress", "/pages/0/keys/1,1/onPress"], h.Runs.Select(r => r.ActionPointer));
    }

    [Fact]
    public async Task Rapid_visual_presses_survive_sleep_and_reload_resets_the_cycle()
    {
        await using var h = await StartAsync(Looks);
        var first = h.Deck.KeyImage(0);
        h.Engine.SetDisplayAwake(false);
        await h.IdleAsync();
        for (var i = 0; i < 9; i++) h.Deck.Press(0);
        await h.IdleAsync();
        Assert.Equal(first, h.Deck.KeyImage(0));
        h.Engine.SetDisplayAwake(true);
        await h.IdleAsync();
        Assert.NotEqual(first, h.Deck.KeyImage(0));
        h.WriteProfile("dev", J.Simple("dev", J.Key("1,1", Looks + ", " + J.OnPress(J.Media()))));
        h.Changes!.Raise("dev");
        await h.AdvanceAsync(300);
        Assert.Equal(first, h.Deck.KeyImage(0));
        Assert.Empty(h.Calls.Lines);
    }

    [Fact]
    public async Task Busy_action_does_not_skip_another_state()
    {
        var slow = J.Sequence(J.Delay(1000) + ", " + J.Media());
        await using var h = await StartAsync(Looks + ", " + J.OnPress(slow));
        var first = h.Deck.KeyImage(0);
        h.Deck.Press(0);
        await h.TimerArmedAsync(1_000);
        h.Deck.Press(0);
        await h.AdvanceAsync(1000);
        Assert.NotEqual(first, h.Deck.KeyImage(0));
        Assert.Contains(h.Runs, r => r.Outcome == ActionOutcome.Cancelled);
        Assert.Equal(["media:Next"], h.Calls.Lines);
    }

    [Fact]
    public async Task Long_press_does_not_advance()
    {
        await using var h = await StartAsync(Actions + ", \"onLongPress\":" + J.Media("playpause"));
        h.Deck.Press(0);
        await h.AdvanceAsync(500);
        h.Deck.Release(0);
        h.Deck.Press(0);
        h.Deck.Release(0);
        await h.IdleAsync();
        Assert.Equal(["media:PlayPause", "media:Next"], h.Calls.Lines);
    }

    [Fact]
    public async Task Common_knob_and_zone_share_position_across_pages_except_explicit_taps_and_turns()
    {
        await using var h = new EngineHarness();
        var pages = J.Page("a", keys: J.Key("1,1", J.OnPress(J.Act("page.next"))),
            strip: "\"zones\":{\"1\":{\"onTap\":" + J.Media("playpause") + "}}") + "," + J.Page("b");
        h.WriteProfile("dev", J.Profile("dev", pages, ", \"knobs\":{" + J.Knob(1, Actions) + "}"));
        await h.StartAsync();
        var first = h.Deck.ZoneImage(0);
        h.Deck.Tap(0);
        h.Deck.RotateLeft(0);
        await h.AdvanceAsync(60);
        Assert.Equal(first, h.Deck.ZoneImage(0));
        h.Deck.PressKnob(0);
        await h.IdleAsync();
        Assert.NotEqual(first, h.Deck.ZoneImage(0));
        h.Deck.Press(0);
        await h.IdleAsync();
        h.Deck.Tap(0);
        await h.IdleAsync();
        Assert.Equal(first, h.Deck.ZoneImage(0));
        Assert.Equal(["media:PlayPause", "media:Next", "media:Previous"], h.Calls.Lines);
        Assert.Contains(h.Runs, r => r.ActionPointer == "/knobs/1/states/0/onPress");
    }

    [Fact]
    public async Task Hidden_sensitive_press_is_pending_and_blocked()
    {
        await using var h = await StartAsync("\"states\":[{},{" + J.OnPress(J.Hotkey("cmd+k")) + "}]");
        Assert.Equal(1, h.Engine.GetStatus().Profiles.Single().PendingApprovals);
        h.Deck.Press(0);
        h.Deck.Press(0);
        await h.IdleAsync();
        var run = Assert.Single(h.Runs);
        Assert.Equal(ActionOutcome.Blocked, run.Outcome);
        Assert.Equal("/pages/0/keys/1,1/states/1/onPress", run.ActionPointer);
        Assert.Empty(h.Calls.Lines);
    }

    [Fact]
    public async Task Testing_a_state_does_not_advance_the_cycle()
    {
        await using var h = await StartAsync(Actions);
        var result = await h.Engine.TestActionAsync("dev", "/pages/0/keys/1,1/states/0/onPress");
        Assert.True(result.Ok, result.Message);
        h.Deck.Press(0);
        await h.IdleAsync();
        Assert.Equal(["media:Next", "media:Next"], h.Calls.Lines);
    }

    [Fact]
    public async Task Same_profile_id_in_another_user_starts_at_first_state()
    {
        await using var h = await StartAsync(Looks);
        Assert.True(h.Db.Users.Create("ana", "Ana").IsSuccess);
        h.WriteProfile("dev", J.Simple("dev", J.Key("1,1", Looks)), user: "ana");
        var first = h.Deck.KeyImage(0);
        h.Deck.Press(0);
        await h.IdleAsync();
        Assert.NotEqual(first, h.Deck.KeyImage(0));
        Assert.True((await h.Engine.SwitchUserAsync("ana")).Ok);
        Assert.Equal(first, h.Deck.KeyImage(0));
    }

    [Fact]
    public async Task A_visual_state_can_replace_a_gif_and_stop_its_timer()
    {
        await using var h = new EngineHarness();
        h.WriteAsset("dev", "assets/a.gif", TestImages.Gif(16, 16, (0, 10), (1, 10)));
        h.WriteProfile("dev", J.Simple("dev", J.Key("1,1", """
            "states":[{"icon":{"file":"assets/a.gif"}},{"title":"Fin"}]
            """)));
        await h.StartAsync();
        var initial = h.Deck.KeyDraws(0);
        await h.AdvanceAsync(100);
        Assert.Equal(initial + 1, h.Deck.KeyDraws(0));
        h.Deck.Press(0);
        await h.IdleAsync();
        await h.AdvanceAsync(100);
        Assert.Equal(initial + 2, h.Deck.KeyDraws(0));
    }
}
