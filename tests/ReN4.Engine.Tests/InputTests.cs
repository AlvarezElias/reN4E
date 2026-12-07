using ReN4.Core.Runtime;

namespace ReN4.Engine.Tests;

public class InputTests
{
    private static async Task<EngineHarness> StartWithAsync(string profile)
    {
        var h = new EngineHarness();
        h.WriteProfile("dev", profile);
        await h.StartAsync();
        return h;
    }

    [Fact]
    public async Task Key_without_long_press_runs_on_press_as_soon_as_it_goes_down()
    {
        await using var h = await StartWithAsync(J.Simple("dev", J.Key("1,1", J.OnPress(J.Media("next")))));

        h.Deck.Press(0);
        await h.IdleAsync();

        Assert.Equal(["media:Next"], h.Calls.Lines);
        Assert.Contains(h.Runs, r => r.Outcome == ActionOutcome.Succeeded && r.ActionPointer == "/pages/0/keys/1,1/onPress");
    }

    [Fact]
    public async Task On_release_runs_when_the_key_comes_up()
    {
        await using var h = await StartWithAsync(J.Simple("dev",
            J.Key("1,2", J.OnPress(J.Media("next")) + ", \"onRelease\": " + J.Media("previous"))));

        h.Deck.Press(1);
        await h.IdleAsync();
        Assert.Equal(["media:Next"], h.Calls.Lines);

        h.Deck.Release(1);
        await h.IdleAsync();
        Assert.Equal(["media:Next", "media:Previous"], h.Calls.Lines);
    }

    [Fact]
    public async Task Short_press_with_a_long_press_action_runs_on_press_when_released()
    {
        await using var h = await StartWithAsync(J.Simple("dev",
            J.Key("1,1", J.OnPress(J.Media("next")) + ", \"onLongPress\": " + J.Media("previous"))));

        h.Deck.Press(0);
        await h.AdvanceAsync(200);
        Assert.Empty(h.Calls.Lines);

        h.Deck.Release(0);
        await h.IdleAsync();
        Assert.Equal(["media:Next"], h.Calls.Lines);

        // The long-press timer must not fire after the key is up.
        await h.AdvanceAsync(1000);
        Assert.Equal(["media:Next"], h.Calls.Lines);
    }

    [Fact]
    public async Task Held_key_runs_the_long_press_action_after_500_ms_and_not_on_press()
    {
        await using var h = await StartWithAsync(J.Simple("dev",
            J.Key("1,1", J.OnPress(J.Media("next")) + ", \"onLongPress\": " + J.Media("previous"))));

        h.Deck.Press(0);
        await h.AdvanceAsync(499);
        Assert.Empty(h.Calls.Lines);

        await h.AdvanceAsync(1);
        Assert.Equal(["media:Previous"], h.Calls.Lines);

        h.Deck.Release(0);
        await h.IdleAsync();
        Assert.Equal(["media:Previous"], h.Calls.Lines);
    }

    [Fact]
    public async Task On_release_still_runs_after_a_long_press()
    {
        await using var h = await StartWithAsync(J.Simple("dev",
            J.Key("1,1", "\"onLongPress\": " + J.Media("previous") + ", \"onRelease\": " + J.Media("next"))));

        h.Deck.Press(0);
        await h.AdvanceAsync(500);
        h.Deck.Release(0);
        await h.IdleAsync();

        Assert.Equal(["media:Previous", "media:Next"], h.Calls.Lines);
    }

    [Fact]
    public async Task Knob_clicks_inside_the_window_are_merged_and_volume_step_is_multiplied()
    {
        await using var h = await StartWithAsync(J.Simple("dev", J.Key("1,1", J.OnPress(J.Media())),
            knobs: J.Knob(1, "\"onRotateRight\": " + J.Volume(2) + ", \"onRotateLeft\": " + J.Volume(-2))));

        h.Deck.RotateRight(0, 5);
        await h.AdvanceAsync(59);
        Assert.Empty(h.Calls.Lines);

        await h.AdvanceAsync(1);
        Assert.Equal(["volume:10"], h.Calls.Lines);
        var input = Assert.Single(h.Events.OfType<ControlInputEvent>(), e => e.Input == ControlInput.RotateRight);
        Assert.Equal("knobs/1", input.Control);
        Assert.Equal(5, input.Count);
    }

    [Fact]
    public async Task Knob_clicks_in_separate_windows_run_separately()
    {
        await using var h = await StartWithAsync(J.Simple("dev", J.Key("1,1", J.OnPress(J.Media())),
            knobs: J.Knob(1, "\"onRotateRight\": " + J.Volume(2))));

        h.Deck.RotateRight(0, 2);
        await h.AdvanceAsync(60);
        h.Deck.RotateRight(0, 1);
        await h.AdvanceAsync(60);

        Assert.Equal(["volume:4", "volume:2"], h.Calls.Lines);
    }

    [Fact]
    public async Task Other_actions_repeat_once_per_click_up_to_five_times()
    {
        await using var h = await StartWithAsync(J.Simple("dev", J.Key("1,1", J.OnPress(J.Media())),
            knobs: J.Knob(2, "\"onRotateRight\": " + J.Media("next"))));

        h.Deck.RotateRight(1, 3);
        await h.AdvanceAsync(60);
        Assert.Equal(3, h.Calls.Lines.Count(l => l == "media:Next"));

        h.Deck.RotateRight(1, 9);
        await h.AdvanceAsync(60);
        Assert.Equal(3 + 5, h.Calls.Lines.Count(l => l == "media:Next"));
    }

    [Fact]
    public async Task Turning_the_other_way_sends_what_was_gathered_first()
    {
        await using var h = await StartWithAsync(J.Simple("dev", J.Key("1,1", J.OnPress(J.Media())),
            knobs: J.Knob(1, "\"onRotateRight\": " + J.Volume(2) + ", \"onRotateLeft\": " + J.Volume(-2))));

        h.Deck.RotateLeft(0, 2);
        h.Deck.RotateRight(0, 1);
        await h.IdleAsync();
        Assert.Equal(["volume:-4"], h.Calls.Lines);

        await h.AdvanceAsync(60);
        Assert.Equal(["volume:-4", "volume:2"], h.Calls.Lines);
    }

    [Fact]
    public async Task Knob_turns_that_arrive_while_the_previous_one_runs_are_not_lost()
    {
        await using var h = await StartWithAsync(J.Simple("dev", J.Key("1,1", J.OnPress(J.Media())),
            knobs: J.Knob(1, "\"onRotateRight\": " + J.Process("/bin/echo", "\"hola\""))));
        h.Approve("dev", "/pages/0/knobs/1/onRotateRight");
        var release = new TaskCompletionSource();
        h.Processes.Handler = async (_, _) =>
        {
            await release.Task;
            return FakeProcessRunner.Exit(0);
        };

        h.Deck.RotateRight(0, 1);
        h.Time.Advance(TimeSpan.FromMilliseconds(60));
        await EngineHarness.EventuallyAsync(() => h.Processes.Specs.Count == 1, "la primera ejecución arrancó");

        // The first run is still going: this group waits its turn instead of being dropped.
        h.Deck.RotateRight(0, 2);
        h.Time.Advance(TimeSpan.FromMilliseconds(60));
        release.SetResult();
        await h.IdleAsync();

        Assert.Equal(3, h.Processes.Specs.Count);
        Assert.DoesNotContain(h.Runs, r => r.Outcome == ActionOutcome.Cancelled);
    }

    [Fact]
    public async Task Brightness_step_is_multiplied_and_saved_as_a_preference()
    {
        await using var h = await StartWithAsync(J.Simple("dev", J.Key("1,1", J.OnPress(J.Media())),
            knobs: J.Knob(3, "\"onRotateRight\": " + J.Act("device.brightness", "\"step\": 5"))));

        h.Deck.RotateRight(2, 3);
        await h.AdvanceAsync(60);

        Assert.Equal(75, h.Deck.BrightnessLog[^1]);
        Assert.Equal(75, h.Db.Preferences.GetInt32("owner", "brightness"));
        Assert.Equal(75, h.Engine.GetStatus().Device.Brightness);
    }

    [Fact]
    public async Task Knob_press_runs_its_action_and_reports_the_input()
    {
        await using var h = await StartWithAsync(J.Simple("dev", J.Key("1,1", J.OnPress(J.Media())),
            knobs: J.Knob(4, J.OnPress(J.Act("audio.mute", "\"mode\": \"toggle\"")))));

        h.Deck.PressKnob(3);
        await h.IdleAsync();

        Assert.Equal(["mute:toggle"], h.Calls.Lines);
        Assert.Contains(h.Events.OfType<ControlInputEvent>(), e => e.Control == "knobs/4" && e.Input == ControlInput.Down);
    }

    [Fact]
    public async Task Strip_zone_runs_on_tap_when_released()
    {
        await using var h = await StartWithAsync(J.Simple("dev", J.Key("1,1", J.OnPress(J.Media())),
            strip: "\"zones\": { \"2\": { \"onTap\": " + J.Media("playpause") + " } }"));

        h.Deck.Tap(1);
        await h.IdleAsync();

        Assert.Equal(["media:PlayPause"], h.Calls.Lines);
        Assert.Contains(h.Events.OfType<ControlInputEvent>(), e => e.Control == "strip/zones/2" && e.Input == ControlInput.Tap);
    }

    [Fact]
    public async Task Strip_zone_without_its_own_action_does_what_the_knob_below_does()
    {
        await using var h = await StartWithAsync(J.Simple("dev", J.Key("1,1", J.OnPress(J.Media())),
            knobs: J.Knob(3, J.OnPress(J.Media("playpause")))));

        h.Deck.Tap(2);
        await h.IdleAsync();

        Assert.Equal(["media:PlayPause"], h.Calls.Lines);
        Assert.Contains(h.Runs, r => r.ActionPointer == "/pages/0/knobs/3/onPress");
    }

    [Fact]
    public async Task Zone_with_its_own_action_does_not_run_the_knob_press()
    {
        await using var h = await StartWithAsync(J.Simple("dev", J.Key("1,1", J.OnPress(J.Media())),
            knobs: J.Knob(2, J.OnPress(J.Media("playpause"))),
            strip: "\"zones\": { \"2\": { \"onTap\": " + J.Media("next") + " } }"));

        h.Deck.Tap(1);
        await h.IdleAsync();

        Assert.Equal(["media:Next"], h.Calls.Lines);
    }

    [Fact]
    public async Task Turning_a_volume_knob_shows_the_level_above_it_and_then_restores_the_zone()
    {
        await using var h = await StartWithAsync(J.Simple("dev", J.Key("1,1", J.OnPress(J.Media())),
            knobs: J.Knob(1, "\"title\": \"Volumen\", \"onRotateRight\": " + J.Volume(2))));
        var before = h.Deck.ZoneImage(0);
        var draws = h.Deck.ZoneDraws(0);

        h.Deck.RotateRight(0, 1);
        await h.AdvanceAsync(60);
        await h.IdleAsync();

        Assert.Equal(draws + 1, h.Deck.ZoneDraws(0));
        Assert.NotEqual(before, h.Deck.ZoneImage(0));

        await h.AdvanceAsync(1500);
        await h.IdleAsync();

        Assert.Equal(before, h.Deck.ZoneImage(0));
    }

    [Fact]
    public async Task Swipes_run_the_strip_actions()
    {
        await using var h = await StartWithAsync(J.Simple("dev", J.Key("1,1", J.OnPress(J.Media())),
            strip: "\"onSwipeLeft\": " + J.Media("next") + ", \"onSwipeRight\": " + J.Media("previous")));

        h.Deck.Swipe(left: true);
        await h.IdleAsync();
        h.Deck.Swipe(left: false);
        await h.IdleAsync();

        Assert.Equal(["media:Next", "media:Previous"], h.Calls.Lines);
        Assert.Contains(h.Events.OfType<ControlInputEvent>(), e => e.Control == "strip" && e.Input == ControlInput.SwipeLeft);
    }

    [Fact]
    public async Task Inputs_are_reported_even_without_actions()
    {
        await using var h = await StartWithAsync(J.Simple("dev", J.Key("1,1", J.OnPress(J.Media()))));

        h.Deck.Press(4);
        h.Deck.Release(4);
        await h.IdleAsync();

        var inputs = h.Events.OfType<ControlInputEvent>().Select(e => (e.Control, e.Input)).ToList();
        Assert.Equal([("keys/1,5", ControlInput.Down), ("keys/1,5", ControlInput.Up)], inputs);
        Assert.Empty(h.Calls.Lines);
    }

    [Fact]
    public async Task Keys_are_named_row_then_column_from_one()
    {
        await using var h = await StartWithAsync(J.Simple("dev", J.Key("2,3", J.OnPress(J.Media("previous")))));

        h.Deck.Press(h.Deck.KeyAt(2, 3));
        await h.IdleAsync();

        Assert.Equal(["media:Previous"], h.Calls.Lines);
        Assert.Contains(h.Events.OfType<ControlInputEvent>(), e => e.Control == "keys/2,3");
    }
}
