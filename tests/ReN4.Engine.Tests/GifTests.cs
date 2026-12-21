
namespace ReN4.Engine.Tests;

/// <summary>The animation scheduler, driven by the fake clock: no test waits for real time.</summary>
public class GifTests
{
    [Fact]
    public async Task Timing_reports_preparation_once_per_surface_without_asset_names()
    {
        await using var h = new EngineHarness(options: new DeckEngineOptions { TraceGif = true });
        h.WriteAsset("dev", "assets/private.gif", TestImages.Gif(16, 16, (0, 10), (1, 20)));
        const string icon = """ "icon":{"file":"assets/private.gif"} """;
        h.WriteProfile("dev", J.Simple("dev", J.Key("1,1", icon), knobs: J.Knob(1, icon)));
        await h.StartAsync();
        await h.AdvanceAsync(100);
        var lines = h.Logs.Where(line => line.StartsWith("gif ", StringComparison.Ordinal)).ToArray();
        Assert.Equal(2, lines.Length);
        Assert.Contains(lines, line => line.Contains("surface=Key-1"));
        Assert.Contains(lines, line => line.Contains("surface=Zone-1"));
        Assert.All(lines, line =>
        {
            Assert.Contains("source=local", line);
            Assert.Contains("decode_ms=", line);
            Assert.Contains("compose_ms=", line);
            Assert.Contains("transport=simulated", line);
            Assert.DoesNotContain("private", line);
        });
    }

    [Fact]
    public async Task Giphy_loads_outside_the_engine_lock_and_refresh_discards_the_old_frames()
    {
        var response = new TaskCompletionSource<byte[]?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var count = 0;
        await using var h = new EngineHarness(options: new DeckEngineOptions
        {
            TraceGif = true,
            LoadGiphy = (_, id, ct) => Interlocked.Increment(ref count) == 1 && id == "abc123"
                ? response.Task.WaitAsync(ct) : Task.FromResult<byte[]?>(null)
        });
        h.WriteProfile("dev", J.Simple("dev", J.Key("1,1", "\"icon\":{\"giphyId\":\"abc123\"}")));
        await h.StartAsync();
        Assert.False(Shows(h, 0, Red));
        response.SetResult(TestImages.Gif(16, 16, (0, 10), (1, 20)));
        for (var i = 0; i < 200 && !Shows(h, 0, Red); i++) await Task.Delay(10);
        Assert.True(Shows(h, 0, Red));
        var firstFrame = Assert.Single(h.Logs, line => line.Contains("source=giphy"));
        Assert.Contains("repaint_ms=", firstFrame);
        Assert.DoesNotContain("abc123", firstFrame);
        await h.AdvanceAsync(100);
        Assert.True(Shows(h, 0, Blue));
        h.Engine.RefreshGiphy();
        await h.IdleAsync();
        Assert.False(Shows(h, 0, Blue));
    }

    private static readonly (byte R, byte G, byte B) Red = (255, 0, 0);
    private static readonly (byte R, byte G, byte B) Blue = (0, 0, 255);

    private static bool Shows(EngineHarness h, int key, (byte R, byte G, byte B) color) =>
        TestImages.IsNear(TestImages.Pixel(h.Deck.KeyImage(key)!, 56, 56), color.R, color.G, color.B);

    private static async Task<EngineHarness> StartWithGifAsync(byte[] gif, string iconExtra = "", params int[] keys)
    {
        var h = new EngineHarness();
        h.WriteAsset("dev", "assets/a.gif", gif);
        var coordinates = (keys.Length == 0 ? [0] : keys).Select(k => J.Key($"{k / 5 + 1},{k % 5 + 1}", $"\"icon\": {{ \"file\": \"assets/a.gif\"{iconExtra} }}"));
        h.WriteProfile("dev", J.Simple("dev", string.Join(", ", coordinates)));
        await h.StartAsync();
        return h;
    }

    [Fact]
    public async Task A_gif_key_follows_the_delay_of_each_frame()
    {
        // Red for 100 ms, then blue for 200 ms, looping.
        await using var h = await StartWithGifAsync(TestImages.Gif(16, 16, (0, 10), (1, 20)));
        Assert.True(Shows(h, 0, Red));
        var drawsAtStart = h.Deck.KeyDraws(0);

        await h.AdvanceAsync(99);
        Assert.True(Shows(h, 0, Red));
        Assert.Equal(drawsAtStart, h.Deck.KeyDraws(0));

        await h.AdvanceAsync(1);
        Assert.True(Shows(h, 0, Blue));

        await h.AdvanceAsync(199);
        Assert.True(Shows(h, 0, Blue));

        await h.AdvanceAsync(1);
        Assert.True(Shows(h, 0, Red));
        Assert.Equal(drawsAtStart + 2, h.Deck.KeyDraws(0));
    }

    [Fact]
    public async Task A_long_gif_is_adapted_instead_of_showing_a_warning()
    {
        var clip = TestImages.Gif(4, 4, Enumerable.Range(0, 600).Select(i => (i / 2 % 2, 10)).ToArray());
        await using var h = await StartWithGifAsync(clip);
        Assert.True(Shows(h, 0, Red));
        await h.AdvanceAsync(200);
        Assert.True(Shows(h, 0, Blue));
    }

    [Fact]
    public async Task A_one_frame_gif_stays_still()
    {
        await using var h = await StartWithGifAsync(TestImages.Gif(16, 16, (1, 10)));
        var draws = h.Deck.DrawCount;

        await h.AdvanceAsync(5_000);

        Assert.Equal(draws, h.Deck.DrawCount);
    }

    [Fact]
    public async Task Frames_faster_than_max_fps_are_merged()
    {
        // Eight 20 ms frames (red x5, blue x3) at 10 fps become two: red for 100 ms, blue padded from 60 to 100 ms.
        var gif = TestImages.Gif(16, 16, (0, 2), (0, 2), (0, 2), (0, 2), (0, 2), (1, 2), (1, 2), (1, 2));
        await using var h = await StartWithGifAsync(gif, ", \"maxFps\": 10");
        var start = h.Deck.KeyDraws(0);

        await h.AdvanceAsync(100);
        Assert.True(Shows(h, 0, Blue));
        await h.AdvanceAsync(60);
        Assert.True(Shows(h, 0, Blue));
        await h.AdvanceAsync(40);
        Assert.True(Shows(h, 0, Red));

        Assert.Equal(start + 2, h.Deck.KeyDraws(0));
    }

    private const string GifIcon = "\"icon\": { \"file\": \"assets/a.gif\" }";

    [Fact]
    public async Task Short_clips_still_animate_at_a_low_frame_limit()
    {
        await using var h = await StartWithGifAsync(TestImages.Gif(16, 16, (0, 2), (1, 2)), ", \"maxFps\": 2");
        await h.AdvanceAsync(499);
        Assert.True(Shows(h, 0, Red));
        await h.AdvanceAsync(1);
        Assert.True(Shows(h, 0, Blue));
    }

    [Fact]
    public async Task Synchronized_keys_and_zones_share_the_update_budget()
    {
        await using var h = new EngineHarness();
        h.WriteAsset("dev", "assets/a.gif", TestImages.Gif(16, 16, (0, 10), (1, 10)));
        var keys = Enumerable.Range(0, 10).Select(k => J.Key($"{k / 5 + 1},{k % 5 + 1}", GifIcon));
        var knobs = Enumerable.Range(1, 4).Select(i => J.Knob(i, GifIcon));
        h.WriteProfile("dev", J.Simple("dev", string.Join(", ", keys), string.Join(", ", knobs)));
        await h.StartAsync();
        var start = h.Deck.DrawCount;
        for (var i = 0; i < 20; i++) await h.AdvanceAsync(100);

        Assert.InRange(h.Deck.DrawCount - start, 60, 126);
        for (var i = 0; i < 10; i++) Assert.True(h.Deck.KeyDraws(i) > 2);
        for (var i = 0; i < 4; i++) Assert.True(h.Deck.ZoneDraws(i) > 2);
    }

    [Fact]
    public async Task Zone_animation_yields_to_volume_then_resumes()
    {
        await using var h = new EngineHarness();
        h.WriteAsset("dev", "assets/a.gif", TestImages.Gif(16, 16, (0, 10), (1, 10)));
        h.WriteProfile("dev", J.Simple("dev", "", J.Knob(1, GifIcon + ", \"onRotateRight\": " + J.Volume(5))));
        await h.StartAsync();
        var red = h.Deck.ZoneImage(0);
        await h.AdvanceAsync(100);
        var blue = h.Deck.ZoneImage(0);
        Assert.NotEqual(red, blue);
        h.Deck.RotateRight(0, 1);
        await h.AdvanceAsync(60);
        var overlay = h.Deck.ZoneImage(0);
        Assert.NotEqual(blue, overlay);
        await h.AdvanceAsync(1499);
        Assert.Equal(overlay, h.Deck.ZoneImage(0));
        await h.AdvanceAsync(1);
        await h.AdvanceAsync(1);
        var restored = h.Deck.ZoneImage(0);
        Assert.True(restored == red || restored == blue);
        await h.AdvanceAsync(100);
        Assert.NotEqual(restored, h.Deck.ZoneImage(0));
    }

    [Fact]
    public async Task Display_polling_handles_sleep_at_connect_unknown_readings_and_completed_gifs()
    {
        bool? awake = false;
        await using var h = new EngineHarness(options: new DeckEngineOptions { ScanInterval = TimeSpan.FromMilliseconds(50) },
            readDisplayAwake: () => awake);
        h.WriteAsset("dev", "assets/a.gif", TestImages.Gif(16, 16, loopForever: false, (0, 10), (1, 10)));
        h.WriteProfile("dev", J.Simple("dev", J.Key("1,1", GifIcon)));
        await h.StartAsync();
        Assert.Equal(0, h.Deck.DrawCount);
        awake = true;
        await h.AdvanceAsync(50);
        Assert.True(Shows(h, 0, Red));
        await h.AdvanceAsync(100);
        await h.AdvanceAsync(100);
        Assert.True(Shows(h, 0, Blue));
        awake = false;
        await h.AdvanceAsync(50);
        var asleep = h.Deck.DrawCount;
        awake = null;
        await h.AdvanceAsync(200);
        Assert.Equal(asleep, h.Deck.DrawCount);
        awake = true;
        await h.AdvanceAsync(50);
        Assert.True(h.Deck.DrawCount > asleep);
        Assert.True(Shows(h, 0, Blue));
    }

    [Fact]
    public async Task A_gif_that_plays_once_stops_on_its_last_frame()
    {
        await using var h = await StartWithGifAsync(TestImages.Gif(16, 16, loopForever: false, (0, 10), (1, 10)));
        var start = h.Deck.KeyDraws(0);

        await h.AdvanceAsync(100);
        Assert.True(Shows(h, 0, Blue));

        await h.AdvanceAsync(5_000);
        Assert.True(Shows(h, 0, Blue));
        Assert.Equal(start + 1, h.Deck.KeyDraws(0));
    }

    [Fact]
    public async Task Many_animated_keys_stay_under_the_global_update_limit()
    {
        // Ten keys, each changing every 100 ms: 100 updates a second wanted, 60 allowed.
        var gif = TestImages.Gif(16, 16, (0, 10), (1, 10));
        await using var h = await StartWithGifAsync(gif, "", [0, 1, 2, 3, 4, 5, 6, 7, 8, 9]);
        var start = h.Deck.DrawCount;

        for (var i = 0; i < 20; i++)
        {
            await h.AdvanceAsync(100);
        }

        var updates = h.Deck.DrawCount - start;
        Assert.InRange(updates, 40, 130);
    }

    [Fact]
    public async Task Animations_pause_when_the_display_is_off_and_resume_when_it_wakes()
    {
        await using var h = await StartWithGifAsync(TestImages.Gif(16, 16, (0, 10), (1, 10)));
        h.Engine.SetDisplayAwake(false);
        await h.IdleAsync();
        var asleep = h.Deck.DrawCount;

        await h.AdvanceAsync(2_000);
        Assert.Equal(asleep, h.Deck.DrawCount);

        h.Engine.SetDisplayAwake(true);
        await h.IdleAsync();
        var awake = h.Deck.DrawCount;
        await h.AdvanceAsync(100);

        Assert.True(h.Deck.DrawCount > awake);
    }

    [Fact]
    public async Task Animations_stop_while_the_deck_is_unplugged_and_restart_on_a_new_deck()
    {
        await using var h = await StartWithGifAsync(TestImages.Gif(16, 16, (0, 10), (1, 10)));
        var first = h.Deck;
        first.Disconnect();
        await h.IdleAsync();
        var draws = first.DrawCount;

        await h.AdvanceAsync(1_000);
        Assert.Equal(draws, first.DrawCount);

        // The next scan finds a (new) deck and the animation runs on it.
        await h.AdvanceAsync(2_000);
        var second = h.Deck;
        Assert.NotSame(first, second);
        var start = second.KeyDraws(0);
        await h.AdvanceAsync(100);
        Assert.True(second.KeyDraws(0) > start);
    }

    [Fact]
    public async Task Leaving_the_page_stops_that_animation()
    {
        await using var h = new EngineHarness();
        h.WriteAsset("dev", "assets/a.gif", TestImages.Gif(16, 16, (0, 10), (1, 10)));
        h.WriteProfile("dev", J.Profile("dev",
            J.Page("a", keys: J.Key("1,1", "\"icon\": { \"file\": \"assets/a.gif\" }, " + J.OnPress(J.Act("page.next"))))
            + ", " + J.Page("b", keys: J.Key("1,1", "\"title\": \"fin\""))));
        await h.StartAsync();

        h.Deck.Press(0);
        await h.IdleAsync();
        var draws = h.Deck.DrawCount;
        await h.AdvanceAsync(1_000);

        Assert.Equal(draws, h.Deck.DrawCount);
    }
}
