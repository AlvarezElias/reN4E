using ReN4.Platform.MacOS;

namespace ReN4.Engine.Tests;

public class SystemStateTests
{
    private const string States = """
        "onPress":{"type":"media","command":"playpause"},
        "states":[{"title":"Off","onPress":{"type":"media","command":"previous"}},
                  {"title":"On","onPress":{"type":"media","command":"next"}}]
        """;
    private const string Mute = States + ",\"stateSource\":{\"type\":\"audio.muted\"}";
    private static string App(string type, string id = "com.apple.Music") =>
        States + $",\"stateSource\":{{\"type\":\"{type}\",\"bundleId\":\"{id}\"}}";

    [Fact]
    public async Task Microphone_source_follows_input_mute_independently()
    {
        await using var h = new EngineHarness();
        h.WriteProfile("dev", J.Simple("dev", J.Key("1,1", Mute.Replace("audio.muted", "microphone.muted"))));
        await h.StartAsync();
        var first = h.Deck.KeyImage(0);
        h.Audio.InputMuted = true;
        await h.AdvanceAsync(2000);
        Assert.NotEqual(first, h.Deck.KeyImage(0));
        Assert.Equal(0, h.Audio.Reads);
        var muted = h.Deck.KeyImage(0);
        h.Audio.InputMuted = null;
        await h.AdvanceAsync(2000);
        Assert.NotEqual(muted, h.Deck.KeyImage(0));
    }

    [Fact]
    public async Task One_read_drives_key_and_zone_and_stops_during_sleep_or_disconnect()
    {
        await using var h = new EngineHarness();
        h.WriteProfile("dev", J.Simple("dev", J.Key("1,1", Mute), J.Knob(1, Mute)));
        await h.StartAsync();
        Assert.Equal(1, h.Audio.Reads);
        var initial = h.Deck.KeyImage(0);
        var zone = h.Deck.ZoneImage(0);
        var count = h.Deck.DrawCount;
        await h.AdvanceAsync(2000);
        Assert.Equal(count, h.Deck.DrawCount);
        h.Audio.Reading = new AudioResult(true, "ok", new VolumeState(50, true));
        await h.AdvanceAsync(2000);
        Assert.Equal(3, h.Audio.Reads);
        Assert.NotEqual(initial, h.Deck.KeyImage(0));
        Assert.NotEqual(zone, h.Deck.ZoneImage(0));
        Assert.Equal(count + 2, h.Deck.DrawCount);
        h.Engine.SetDisplayAwake(false);
        await h.IdleAsync();
        await h.AdvanceAsync(2000);
        Assert.Equal(3, h.Audio.Reads);
        h.Engine.SetDisplayAwake(true);
        await h.IdleAsync();
        Assert.Equal(4, h.Audio.Reads);
        h.Connector.Available = false;
        h.Deck.Disconnect();
        await h.IdleAsync();
        await h.AdvanceAsync(2000);
        Assert.Equal(4, h.Audio.Reads);
    }

    [Fact]
    public async Task Mute_change_does_not_cut_short_the_volume_overlay()
    {
        await using var h = new EngineHarness();
        var knob = J.Knob(1, Mute + ", \"onRotateRight\":" + J.Volume(5));
        h.WriteProfile("dev", J.Simple("dev", "", knob));
        await h.StartAsync();
        var initial = h.Deck.ZoneImage(0);
        await h.AdvanceAsync(1800);
        h.Deck.RotateRight(0);
        await h.AdvanceAsync(60);
        var overlay = h.Deck.ZoneImage(0);
        Assert.NotEqual(initial, overlay);
        h.Audio.Reading = new AudioResult(true, "ok", new VolumeState(50, true));
        await h.AdvanceAsync(140);
        Assert.Equal(overlay, h.Deck.ZoneImage(0));
        await h.AdvanceAsync(1360);
        Assert.NotEqual(overlay, h.Deck.ZoneImage(0));
        Assert.NotEqual(initial, h.Deck.ZoneImage(0));
    }

    [Fact]
    public async Task Unknown_read_uses_base_then_keeps_last_confirmed_state_even_after_a_press()
    {
        await using var h = new EngineHarness();
        h.Audio.Reading = new AudioResult(false, "error", null);
        h.WriteProfile("dev", J.Simple("dev", J.Key("1,1", Mute)));
        await h.StartAsync();
        h.Audio.Reading = new AudioResult(true, "ok", new VolumeState(20, true));
        h.Deck.Press(0);
        await h.IdleAsync();
        Assert.Equal(2, h.Audio.Reads);
        var active = h.Deck.KeyImage(0);
        h.Audio.Reading = new AudioResult(false, "error", null);
        h.Deck.Press(0);
        await h.IdleAsync();
        h.Deck.Press(0);
        await h.IdleAsync();
        Assert.Equal(active, h.Deck.KeyImage(0));
        Assert.Equal(["media:PlayPause", "media:Next", "media:Next"], h.Calls.Lines);
    }

    [Fact]
    public async Task Frontmost_events_update_a_common_knob_without_switching_profiles()
    {
        await using var h = new EngineHarness(withFrontmost: true);
        h.Frontmost!.Set("com.other.app");
        h.WriteProfile("dev", J.Profile("dev", J.Page("a", keys: J.Key("1,1", "\"title\":\"A\"")),
            ",\"knobs\":{" + J.Knob(1, App("app.frontmost")) + "}"));
        await h.StartAsync();
        var initial = h.Deck.ZoneImage(0);
        h.Frontmost.Switch("com.apple.Music");
        await h.IdleAsync();
        Assert.NotEqual(initial, h.Deck.ZoneImage(0));
        h.Deck.Tap(0);
        await h.IdleAsync();
        Assert.Equal("/knobs/1/states/1/onPress", Assert.Single(h.Runs).ActionPointer);
        h.Frontmost.Switch("com.other.app");
        await h.IdleAsync();
        Assert.Equal(initial, h.Deck.ZoneImage(0));
    }

    [Theory]
    [InlineData("com.apple.Music")]
    [InlineData("com.spotify.client")]
    public async Task Only_open_players_are_queried_and_duplicate_controls_share_the_answer(string id)
    {
        var running = false;
        var reads = 0;
        await using var h = new EngineHarness(isAppRunning: app => { reads++; return app == id && running; });
        var player = App("media.playing", id);
        h.WriteProfile("dev", J.Simple("dev", J.Key("1,1", App("app.running", id)) + "," + J.Key("1,2", player),
            J.Knob(1, player)));
        h.Processes.Handler = (_, _) => Task.FromResult(FakeProcessRunner.Exit(0) with { StandardOutput = "true\n" });
        await h.StartAsync();
        var first = h.Deck.KeyImage(0);
        var second = h.Deck.KeyImage(1);
        Assert.Empty(h.Processes.Specs);
        running = true;
        await h.AdvanceAsync(2000);
        Assert.Equal(2, reads);
        var script = Assert.Single(h.Processes.Specs);
        Assert.Equal("/usr/bin/osascript", script.FileName);
        Assert.Contains(id, script.Arguments.Last());
        Assert.NotEqual(first, h.Deck.KeyImage(0));
        Assert.NotEqual(second, h.Deck.KeyImage(1));
        var active = h.Deck.ZoneImage(0);
        h.Processes.Handler = (_, _) => Task.FromResult(FakeProcessRunner.Exit(1));
        await h.AdvanceAsync(2000);
        Assert.Equal(active, h.Deck.ZoneImage(0));
    }

    [Fact]
    public async Task Switching_pages_cancels_a_slow_read_and_never_draws_its_result()
    {
        await using var h = new EngineHarness(isAppRunning: _ => true);
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var cancelled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        h.Processes.Handler = async (_, ct) =>
        {
            started.TrySetResult();
            using var registration = ct.Register(() => cancelled.TrySetResult());
            await cancelled.Task.WaitAsync(TimeSpan.FromSeconds(3));
            return FakeProcessRunner.Exit(0) with { StandardOutput = "true" };
        };
        var keys = J.Key("1,1", App("media.playing")) + "," + J.Key("1,2", J.OnPress(J.Act("page.next")));
        h.WriteProfile("dev", J.Profile("dev", J.Page("a", keys: keys) + "," + J.Page("b", keys: J.Key("1,1", "\"title\":\"B\""))));
        Assert.True((await h.Engine.StartAsync()).Ok);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(3));
        h.Deck.Press(1);
        await h.IdleAsync();
        Assert.True(cancelled.Task.IsCompletedSuccessfully);
        var count = h.Deck.DrawCount;
        await h.AdvanceAsync(2000);
        Assert.Equal(count, h.Deck.DrawCount);
        Assert.Single(h.Processes.Specs);
    }
}
