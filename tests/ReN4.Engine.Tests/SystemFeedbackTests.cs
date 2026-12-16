using ReN4.Core.Runtime;
using ReN4.Platform.MacOS;

namespace ReN4.Engine.Tests;

/// <summary>Volume and screen brightness through the system keys, and the exact brightness through DisplayServices.</summary>
public class SystemFeedbackTests
{
    private static async Task<EngineHarness> StartAsync(string action)
    {
        var h = new EngineHarness();
        h.WriteProfile("dev", J.Simple("dev", J.Key("1,1", J.OnPress(action))));
        await h.StartAsync();
        return h;
    }

    private static async Task PressAsync(EngineHarness h)
    {
        h.Deck.Press(0);
        await h.IdleAsync();
    }

    [Fact]
    public async Task Volume_without_feedback_stays_silent()
    {
        await using var h = await StartAsync(J.Act("audio.volume", "\"step\": 12"));

        await PressAsync(h);

        Assert.Equal(["volume:12"], h.Calls.Lines);
    }

    [Theory]
    [InlineData(6, 1)]
    [InlineData(12, 2)]
    [InlineData(100, 16)]
    public async Task Volume_with_system_feedback_presses_the_sound_up_key(int step, int presses)
    {
        await using var h = await StartAsync(J.Act("audio.volume", $"\"step\": {step}, \"feedback\": \"system\""));

        await PressAsync(h);

        Assert.Equal(Enumerable.Repeat("media:SoundUp", presses), h.Calls.Lines);
    }

    [Fact]
    public async Task Negative_volume_step_with_system_feedback_presses_sound_down()
    {
        await using var h = await StartAsync(J.Act("audio.volume", "\"step\": -7, \"feedback\": \"system\""));

        await PressAsync(h);

        Assert.Equal(["media:SoundDown"], h.Calls.Lines);
    }

    [Fact]
    public async Task Mute_toggle_with_system_feedback_presses_the_mute_key()
    {
        await using var h = await StartAsync(J.Act("audio.mute", "\"mode\": \"toggle\", \"feedback\": \"system\""));

        await PressAsync(h);

        Assert.Equal(["media:Mute"], h.Calls.Lines);
    }

    [Fact]
    public async Task Mute_on_with_system_feedback_does_nothing_if_already_muted_or_presses_if_not()
    {
        // The fake audio reports "not muted", so "on" needs the key and "off" does not.
        await using var on = await StartAsync(J.Act("audio.mute", "\"mode\": \"on\", \"feedback\": \"system\""));
        await PressAsync(on);
        Assert.Equal(["media:Mute"], on.Calls.Lines);

        await using var off = await StartAsync(J.Act("audio.mute", "\"mode\": \"off\", \"feedback\": \"system\""));
        await PressAsync(off);
        Assert.Empty(off.Calls.Lines);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Explicit_mute_never_toggles_an_unknown_state(bool success)
    {
        await using var h = await StartAsync(J.Act("audio.mute", "\"mode\": \"on\", \"feedback\": \"system\""));
        h.Audio.Reading = new(success, "", success ? new VolumeState(12, null) : null);
        await PressAsync(h);
        Assert.Empty(h.Calls.Lines);
    }

    [Fact]
    public async Task Screen_brightness_step_presses_the_brightness_keys()
    {
        await using var h = await StartAsync(J.Act("screen.brightness", "\"step\": 12"));
        await PressAsync(h);
        Assert.Equal(["media:BrightnessUp", "media:BrightnessUp"], h.Calls.Lines);

        await using var down = await StartAsync(J.Act("screen.brightness", "\"step\": -1"));
        await PressAsync(down);
        Assert.Equal(["media:BrightnessDown"], down.Calls.Lines);
    }

    [Fact]
    public async Task Screen_brightness_value_is_set_through_display_services()
    {
        await using var h = await StartAsync(J.Act("screen.brightness", "\"value\": 70"));

        await PressAsync(h);

        Assert.Equal(["screen-set:70"], h.Calls.Lines);
        Assert.Equal(70, h.Screen.Level);
    }

    [Fact]
    public async Task Screen_brightness_value_without_display_services_says_so_and_sends_no_keys()
    {
        await using var h = await StartAsync(J.Act("screen.brightness", "\"value\": 70"));
        h.Screen.Level = null;

        await PressAsync(h);

        Assert.Empty(h.Calls.Lines);
        var run = Assert.Single(h.Runs);
        Assert.Equal(ActionOutcome.Failed, run.Outcome);
        Assert.Contains("no permite fijar el brillo exacto", run.Message);
    }

    [Fact]
    public async Task Screen_brightness_step_still_works_when_the_exact_level_is_unavailable()
    {
        await using var h = await StartAsync(J.Act("screen.brightness", "\"step\": 6"));
        h.Screen.Level = null;

        await PressAsync(h);

        Assert.Equal(["media:BrightnessUp"], h.Calls.Lines);
    }

    [Fact]
    public async Task Knob_clicks_are_merged_into_one_screen_brightness_step_and_the_zone_shows_the_level()
    {
        await using var h = new EngineHarness();
        h.WriteProfile("dev", J.Simple("dev", J.Key("1,1", J.OnPress(J.Media())),
            knobs: J.Knob(1, "\"onRotateRight\": " + J.Act("screen.brightness", "\"step\": 6"))));
        await h.StartAsync();
        var before = h.Deck.ZoneImage(0);

        h.Deck.RotateRight(0, 2);
        await h.AdvanceAsync(60);
        await h.IdleAsync();

        Assert.Equal(["media:BrightnessUp", "media:BrightnessUp"], h.Calls.Lines);
        Assert.NotEqual(before, h.Deck.ZoneImage(0));
    }

    [Fact]
    public async Task Zone_shows_nothing_new_when_the_level_cannot_be_read()
    {
        await using var h = new EngineHarness();
        h.WriteProfile("dev", J.Simple("dev", J.Key("1,1", J.OnPress(J.Media())),
            knobs: J.Knob(1, "\"onRotateRight\": " + J.Act("screen.brightness", "\"step\": 6"))));
        await h.StartAsync();
        h.Screen.Level = null;
        var before = h.Deck.ZoneImage(0);

        h.Deck.RotateRight(0, 1);
        await h.AdvanceAsync(60);
        await h.IdleAsync();

        Assert.Equal(before, h.Deck.ZoneImage(0));
    }
}
