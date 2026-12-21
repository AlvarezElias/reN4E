using ReN4.Engine.Device;
using SkiaSharp;

namespace ReN4.Engine.Tests;

public class PaintingTests
{
    private static string Style(string color) => $"\"style\": {{ \"background\": \"{color}\" }}";

    private static string Icon(string file, string extra = "") => $"\"icon\": {{ \"file\": \"{file}\"{extra} }}";

    [Fact]
    public async Task Rotations_draw_distinct_symbols_without_files_or_titles()
    {
        await using var h = new EngineHarness();
        h.WriteProfile("dev", J.Simple("dev", "", knobs: string.Join(", ",
            J.Knob(1, """ "onRotateLeft":{"type":"audio.volume","step":-5} """),
            J.Knob(2, """ "onRotateRight":{"type":"screen.brightness","step":5} """),
            J.Knob(4, """ "onRotateRight":{"type":"page.next"} """))));

        await h.StartAsync();

        var images = Enumerable.Range(0, 4).Select(i => h.Deck.ZoneImage(i)!).ToArray();
        Assert.Equal(4, images.Select(bytes => Convert.ToBase64String(bytes)).Distinct().Count());
        foreach (var i in new[] { 0, 1, 3 })
        {
            using var bitmap = SKBitmap.Decode(images[i]);
            Assert.True(bitmap.Pixels.Count(pixel => pixel.Green > 100) > 250);
        }
    }

    [Fact]
    public async Task Connecting_draws_every_key_and_zone_once_at_the_right_size()
    {
        await using var h = new EngineHarness();
        h.WriteProfile("dev", J.Simple("dev", J.Key("1,1", Style("#FF0000"))));

        await h.StartAsync();

        Assert.Equal(14, h.Deck.DrawCount);
        for (var key = 0; key < 10; key++)
        {
            Assert.Equal((112, 112), TestImages.SizeOf(h.Deck.KeyImage(key)!));
        }

        for (var zone = 0; zone < 4; zone++)
        {
            Assert.Equal((176, 112), TestImages.SizeOf(h.Deck.ZoneImage(zone)!));
        }

        Assert.Equal([60], h.Deck.BrightnessLog);
    }

    [Fact]
    public async Task Background_color_and_gradient_come_from_the_key_style()
    {
        await using var h = new EngineHarness();
        h.WriteProfile("dev", J.Simple("dev",
            J.Key("1,1", Style("#00AA00")) + ", "
            + J.Key("1,2", "\"style\": { \"background\": { \"from\": \"#FF0000\", \"to\": \"#0000FF\" } }")));

        await h.StartAsync();

        Assert.True(TestImages.IsNear(TestImages.Pixel(h.Deck.KeyImage(0)!, 56, 56), 0x00, 0xAA, 0x00));
        var top = TestImages.Pixel(h.Deck.KeyImage(1)!, 56, 5);
        var bottom = TestImages.Pixel(h.Deck.KeyImage(1)!, 56, 106);
        Assert.NotEqual(top.Red > top.Blue, bottom.Red > bottom.Blue);
    }

    [Fact]
    public async Task Titles_expand_variables_and_can_be_hidden()
    {
        await using var h = new EngineHarness();
        h.WriteProfile("dev", J.Simple("dev",
            J.Key("1,1", "\"title\": \"Hola\"") + ", "
            + J.Key("1,2", "\"title\": \"${saludo}\"") + ", "
            + J.Key("1,3", "\"title\": \"Hola\", \"style\": { \"showTitle\": false }") + ", "
            + J.Key("1,4", ""),
            extra: ", \"variables\": { \"saludo\": \"Hola\" }"));

        await h.StartAsync();

        Assert.Equal(h.Deck.KeyImage(0), h.Deck.KeyImage(1));
        Assert.NotEqual(h.Deck.KeyImage(0), h.Deck.KeyImage(3));
        Assert.Equal(h.Deck.KeyImage(3), h.Deck.KeyImage(2));
    }

    [Fact]
    public async Task Keys_that_look_the_same_share_one_cached_image()
    {
        await using var h = new EngineHarness();
        h.WriteProfile("dev", J.Simple("dev",
            J.Key("1,1", Style("#123456") + ", \"title\": \"Igual\"") + ", " + J.Key("2,5", Style("#123456") + ", \"title\": \"Igual\"")));

        await h.StartAsync();

        Assert.Same(h.Deck.KeyImage(0), h.Deck.KeyImage(9));
    }

    [Fact]
    public async Task Icons_are_loaded_from_the_profile_folder()
    {
        await using var h = new EngineHarness();
        h.WriteAsset("dev", "assets/verde.png", TestImages.Png(64, 64, new SKColor(0, 200, 0)));
        h.WriteProfile("dev", J.Simple("dev", J.Key("1,1", Icon("assets/verde.png", ", \"fit\": \"cover\""))));

        await h.StartAsync();

        Assert.True(TestImages.IsNear(TestImages.Pixel(h.Deck.KeyImage(0)!, 56, 56), 0, 200, 0));
    }

    [Fact]
    public async Task An_icon_that_does_not_decode_shows_a_warning_on_the_key_and_nothing_throws()
    {
        await using var h = new EngineHarness();
        h.WriteAsset("dev", "assets/roto.png", "esto no es una imagen"u8.ToArray());
        h.WriteAsset("dev", "assets/vector.png", "<svg xmlns=\"http://www.w3.org/2000/svg\"/>"u8.ToArray());
        h.WriteProfile("dev", J.Simple("dev",
            J.Key("1,1", Icon("assets/roto.png")) + ", " + J.Key("1,2", Icon("assets/vector.png")) + ", " + J.Key("1,3", "\"title\": \"ok\"")));

        await h.StartAsync();

        foreach (var key in new[] { 0, 1 })
        {
            Assert.True(TestImages.IsNear(TestImages.Pixel(h.Deck.KeyImage(key)!, 3, 3), 0x7F, 0x1D, 0x1D, 30), $"la tecla {key} debe mostrar el aviso");
        }

        Assert.NotEqual(h.Deck.KeyImage(2), h.Deck.KeyImage(0));
        Assert.DoesNotContain(h.Events, e => e is ReN4.Core.Runtime.ActionRunEvent);
        Assert.Equal(14, h.Deck.DrawCount);
    }

    [Fact]
    public async Task An_icon_deleted_while_running_turns_into_a_warning_and_the_profile_keeps_working()
    {
        await using var h = new EngineHarness();
        h.WriteAsset("dev", "assets/verde.png", TestImages.Png(64, 64, new SKColor(0, 200, 0)));
        h.WriteProfile("dev", J.Simple("dev", J.Key("1,1", Icon("assets/verde.png") + ", " + J.OnPress(J.Media()))));
        await h.StartAsync();

        File.Delete(Path.Combine(h.ProfileFolder("dev"), "assets", "verde.png"));
        h.Changes!.Raise("dev");
        await h.AdvanceAsync(300);

        Assert.True(TestImages.IsNear(TestImages.Pixel(h.Deck.KeyImage(0)!, 3, 3), 0x7F, 0x1D, 0x1D, 30));
        h.Deck.Press(0);
        await h.IdleAsync();
        Assert.Equal(["media:Next"], h.Calls.Lines);
    }

    [Fact]
    public async Task Strip_zones_show_the_title_of_the_knob_below()
    {
        await using var h = new EngineHarness();
        h.WriteProfile("dev", J.Simple("dev", J.Key("1,1", Style("#222222")),
            knobs: J.Knob(1, "\"title\": \"Volumen\"")));

        await h.StartAsync();

        Assert.NotEqual(h.Deck.ZoneImage(0), h.Deck.ZoneImage(1));
        Assert.Equal(h.Deck.ZoneImage(1), h.Deck.ZoneImage(3));
    }

    [Fact]
    public async Task Only_what_changed_is_sent_after_a_reload()
    {
        await using var h = new EngineHarness();
        h.WriteProfile("dev", J.Simple("dev", J.Key("1,1", Style("#FF0000")) + ", " + J.Key("1,2", Style("#00FF00"))));
        await h.StartAsync();
        var before = h.Deck.DrawCount;

        h.WriteProfile("dev", J.Simple("dev", J.Key("1,1", Style("#FF0000")) + ", " + J.Key("1,2", Style("#0000FF"))));
        await h.Engine.ReloadProfileAsync("dev");

        Assert.Equal(before + 1, h.Deck.DrawCount);
        Assert.True(TestImages.IsNear(TestImages.Pixel(h.Deck.KeyImage(1)!, 56, 56), 0, 0, 255));
    }

    [Fact]
    public async Task Nothing_is_drawn_while_the_display_is_off_and_everything_when_it_wakes()
    {
        await using var h = new EngineHarness();
        h.WriteProfile("dev", J.Profile("dev",
            J.Page("a", keys: J.Key("1,1", Style("#FF0000") + ", " + J.OnPress(J.Act("page.next"))))
            + ", " + J.Page("b", keys: J.Key("1,1", Style("#0000FF")))));
        await h.StartAsync();

        h.Engine.SetDisplayAwake(false);
        await h.IdleAsync();
        var asleep = h.Deck.DrawCount;
        h.Deck.Press(0);
        await h.IdleAsync();
        Assert.Equal(asleep, h.Deck.DrawCount);

        h.Engine.SetDisplayAwake(true);
        await h.IdleAsync();

        Assert.Equal(asleep + 14, h.Deck.DrawCount);
        Assert.True(TestImages.IsNear(TestImages.Pixel(h.Deck.KeyImage(0)!, 56, 56), 0, 0, 255));
    }

    [Fact]
    public async Task Successful_process_with_show_result_flashes_green()
    {
        await using var h = new EngineHarness();
        h.WriteProfile("dev", J.Simple("dev", J.Key("1,1", J.OnPress(J.Process("/bin/echo", "\"ok\"", "\"showResult\": true")))));
        h.Approve("dev", "/pages/0/keys/1,1/onPress");
        await h.StartAsync();

        h.Deck.Press(0);
        await h.IdleAsync();

        Assert.True(TestImages.IsNear(TestImages.Pixel(h.Deck.KeyImage(0)!, 2, 56), 0x43, 0xA0, 0x47));
    }

    [Fact]
    public async Task Simulated_deck_geometry_decides_how_many_keys_exist()
    {
        await using var h = new EngineHarness();
        h.Connector.Factory = () => new ReN4.Engine.Simulation.SimulatedDeck(
            new DeckGeometry(2, 3, 2, 2, new(112, 112), new(176, 112), 180));
        h.WriteProfile("dev", J.Simple("dev", J.Key("1,1", Style("#FF0000"))));

        await h.StartAsync();

        Assert.Equal(6 + 2, h.Deck.DrawCount);
    }
}
