
namespace ReN4.Engine.Tests;

/// <summary>The animation scheduler, driven by the fake clock: no test waits for real time.</summary>
public class GifTests
{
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
        // Eight 20 ms frames (red x5, blue x3) at 10 fps become two: red for 100 ms, blue for 60 ms.
        var gif = TestImages.Gif(16, 16, (0, 2), (0, 2), (0, 2), (0, 2), (0, 2), (1, 2), (1, 2), (1, 2));
        await using var h = await StartWithGifAsync(gif, ", \"maxFps\": 10");
        var start = h.Deck.KeyDraws(0);

        await h.AdvanceAsync(100);
        Assert.True(Shows(h, 0, Blue));
        await h.AdvanceAsync(60);
        Assert.True(Shows(h, 0, Red));

        Assert.Equal(start + 2, h.Deck.KeyDraws(0));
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
