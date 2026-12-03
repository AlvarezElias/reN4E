using ReN4.Core.Runtime;

namespace ReN4.Engine.Tests;

/// <summary>Hot reload: debounce, the last valid version surviving a broken file, and what gets redrawn.</summary>
public class ReloadTests
{
    private static string Colored(string id, string color, string press = "") => J.Simple(id,
        J.Key("1,1", $"\"style\": {{ \"background\": \"{color}\" }}" + (press.Length > 0 ? ", " + J.OnPress(press) : "")));

    private static bool Shows(EngineHarness h, int key, byte r, byte g, byte b) =>
        TestImages.IsNear(TestImages.Pixel(h.Deck.KeyImage(key)!, 56, 56), r, g, b);

    private static async Task<EngineHarness> StartAsync(string json)
    {
        var h = new EngineHarness();
        h.WriteProfile("dev", json);
        await h.StartAsync();
        return h;
    }

    [Fact]
    public async Task A_valid_change_is_picked_up_after_the_debounce_and_redrawn()
    {
        await using var h = await StartAsync(Colored("dev", "#FF0000"));
        Assert.True(Shows(h, 0, 255, 0, 0));

        h.WriteProfile("dev", Colored("dev", "#0000FF"));
        h.Changes!.Raise("dev");
        await h.AdvanceAsync(299);
        Assert.True(Shows(h, 0, 255, 0, 0));
        Assert.DoesNotContain(h.Events, e => e is ProfileReloadedEvent);

        await h.AdvanceAsync(1);

        Assert.True(Shows(h, 0, 0, 0, 255));
        var reloaded = Assert.Single(h.Events.OfType<ProfileReloadedEvent>());
        Assert.Equal("dev", reloaded.ProfileId);
        Assert.False(reloaded.KeptPrevious);
        Assert.NotNull(reloaded.Revision);
    }

    [Fact]
    public async Task A_burst_of_changes_becomes_one_reload()
    {
        await using var h = await StartAsync(Colored("dev", "#FF0000"));

        for (var i = 0; i < 4; i++)
        {
            h.WriteProfile("dev", Colored("dev", i % 2 == 0 ? "#00FF00" : "#0000FF"));
            h.Changes!.Raise("dev");
            await h.AdvanceAsync(100);
        }

        Assert.Empty(h.Events.OfType<ProfileReloadedEvent>());
        await h.AdvanceAsync(200);

        Assert.Single(h.Events.OfType<ProfileReloadedEvent>());
        Assert.True(Shows(h, 0, 0, 0, 255));
    }

    [Fact]
    public async Task A_broken_file_keeps_the_previous_version_running()
    {
        await using var h = await StartAsync(Colored("dev", "#FF0000", J.Media()));
        var draws = h.Deck.DrawCount;

        h.WriteProfile("dev", "{ esto no es JSON");
        h.Changes!.Raise("dev");
        await h.AdvanceAsync(300);

        var reloaded = Assert.Single(h.Events.OfType<ProfileReloadedEvent>());
        Assert.True(reloaded.KeptPrevious);
        Assert.NotEmpty(reloaded.Issues);
        Assert.True(Shows(h, 0, 255, 0, 0));
        Assert.Equal(draws, h.Deck.DrawCount);

        h.Deck.Press(0);
        await h.IdleAsync();
        Assert.Equal(["media:Next"], h.Calls.Lines);
    }

    [Fact]
    public async Task A_file_with_validation_errors_also_keeps_the_previous_version()
    {
        await using var h = await StartAsync(Colored("dev", "#FF0000"));

        h.WriteProfile("dev", J.Simple("dev", J.Key("1,1", "\"style\": { \"background\": \"#FF0000\" }, " + J.OnPress(J.Media("rebobinar")))));
        var result = await h.Engine.ReloadProfileAsync("dev");

        Assert.True(result.Ok);
        Assert.Contains("última versión válida", result.Message);
        await h.IdleAsync();
        Assert.True(Shows(h, 0, 255, 0, 0));
        Assert.True(Assert.Single(h.Events.OfType<ProfileReloadedEvent>()).KeptPrevious);
    }

    [Fact]
    public async Task Fixing_the_file_after_a_broken_save_brings_the_new_version_in()
    {
        await using var h = await StartAsync(Colored("dev", "#FF0000"));
        h.WriteProfile("dev", "{ roto");
        await h.Engine.ReloadProfileAsync("dev");

        h.WriteProfile("dev", Colored("dev", "#00FF00"));
        var result = await h.Engine.ReloadProfileAsync("dev");

        await h.IdleAsync();
        Assert.True(result.Ok);
        Assert.Null(result.Message);
        Assert.True(Shows(h, 0, 0, 255, 0));
        Assert.False(h.Events.OfType<ProfileReloadedEvent>().Last().KeptPrevious);
    }

    [Fact]
    public async Task Reloading_an_unknown_profile_explains_that_it_does_not_exist()
    {
        await using var h = await StartAsync(Colored("dev", "#FF0000"));

        var result = await h.Engine.ReloadProfileAsync("nada");

        Assert.False(result.Ok);
        Assert.Contains("nada", result.Message);
    }

    [Fact]
    public async Task A_new_action_in_the_reloaded_file_is_what_runs_next()
    {
        await using var h = await StartAsync(Colored("dev", "#FF0000", J.Media("next")));

        h.WriteProfile("dev", Colored("dev", "#FF0000", J.Media("previous")));
        await h.Engine.ReloadProfileAsync("dev");
        h.Deck.Press(0);
        await h.IdleAsync();

        Assert.Equal(["media:Previous"], h.Calls.Lines);
    }

    [Fact]
    public async Task The_page_on_screen_is_kept_when_the_profile_is_reloaded()
    {
        await using var h = new EngineHarness();
        string Pages(string second) => J.Profile("dev",
            J.Page("a", keys: J.Key("1,1", "\"style\": { \"background\": \"#FF0000\" }"))
            + ", " + J.Page("b", keys: J.Key("1,1", $"\"style\": {{ \"background\": \"{second}\" }}")));
        h.WriteProfile("dev", Pages("#0000FF"));
        await h.StartAsync();
        await h.Engine.ActivateProfileAsync("dev", "b");

        h.WriteProfile("dev", Pages("#00FF00"));
        await h.Engine.ReloadProfileAsync("dev");

        Assert.Equal("b", h.Engine.GetStatus().ActivePageId);
        Assert.True(Shows(h, 0, 0, 255, 0));
    }

    [Fact]
    public async Task Only_the_keys_that_changed_are_sent_again()
    {
        await using var h = new EngineHarness();
        h.WriteProfile("dev", J.Simple("dev",
            J.Key("1,1", "\"style\": { \"background\": \"#FF0000\" }") + ", " + J.Key("1,2", "\"style\": { \"background\": \"#00FF00\" }")));
        await h.StartAsync();
        var untouched = h.Deck.KeyDraws(1);

        h.WriteProfile("dev", J.Simple("dev",
            J.Key("1,1", "\"style\": { \"background\": \"#0000FF\" }") + ", " + J.Key("1,2", "\"style\": { \"background\": \"#00FF00\" }")));
        h.Changes!.Raise("dev");
        await h.AdvanceAsync(300);

        Assert.Equal(untouched, h.Deck.KeyDraws(1));
    }

    [Fact]
    public async Task A_changed_icon_file_redraws_the_key_without_a_reload_event()
    {
        await using var h = new EngineHarness();
        h.WriteAsset("dev", "assets/i.png", TestImages.Png(32, 32, new SkiaSharp.SKColor(255, 0, 0)));
        h.WriteProfile("dev", J.Simple("dev", J.Key("1,1", "\"icon\": { \"file\": \"assets/i.png\", \"fit\": \"cover\" }")));
        await h.StartAsync();
        Assert.True(Shows(h, 0, 255, 0, 0));

        h.WriteAsset("dev", "assets/i.png", TestImages.Png(32, 32, new SkiaSharp.SKColor(0, 0, 255)));
        h.Changes!.Raise("dev");
        await h.AdvanceAsync(300);

        Assert.True(Shows(h, 0, 0, 0, 255));
        Assert.Empty(h.Events.OfType<ProfileReloadedEvent>());
    }

    [Fact]
    public async Task Deleting_the_profile_on_screen_falls_back_to_another_one()
    {
        await using var h = new EngineHarness();
        h.WriteProfile("a", Colored("a", "#FF0000"));
        h.WriteProfile("b", Colored("b", "#0000FF"));
        await h.StartAsync();
        Assert.Equal("a", h.Engine.GetStatus().ActiveProfileId);

        Directory.Delete(h.ProfileFolder("a"), recursive: true);
        h.Changes!.Raise("a");
        await h.AdvanceAsync(300);

        Assert.Equal("b", h.Engine.GetStatus().ActiveProfileId);
        Assert.True(Shows(h, 0, 0, 0, 255));
        Assert.DoesNotContain(h.Engine.GetStatus().Profiles, p => p.Id == "a");
    }

    [Fact]
    public async Task An_empty_id_means_look_at_everything_and_finds_new_profiles()
    {
        await using var h = await StartAsync(Colored("dev", "#FF0000"));
        Assert.Single(h.Engine.GetStatus().Profiles);

        h.WriteProfile("nuevo", Colored("nuevo", "#00FF00"));
        h.Changes!.Raise("");
        await h.AdvanceAsync(300);

        Assert.Equal(["dev", "nuevo"], h.Engine.GetStatus().Profiles.Select(p => p.Id).Order());
    }

    [Fact]
    public async Task The_reload_adds_the_approvals_that_are_now_pending()
    {
        await using var h = await StartAsync(Colored("dev", "#FF0000"));
        Assert.Equal(0, h.Engine.GetStatus().Profiles.Single().PendingApprovals);

        h.WriteProfile("dev", Colored("dev", "#FF0000", J.Hotkey("cmd+k")));
        h.Changes!.Raise("dev");
        await h.AdvanceAsync(300);

        Assert.Equal(1, h.Engine.GetStatus().Profiles.Single().PendingApprovals);
    }

    [Fact]
    public async Task The_real_file_watcher_notices_a_saved_profile()
    {
        await using var h = new EngineHarness(realWatcher: true);
        h.WriteProfile("dev", Colored("dev", "#FF0000"));
        await h.StartAsync();

        h.WriteProfile("dev", Colored("dev", "#0000FF"));

        // The debounce runs on the fake clock, so keep moving it until the operating system reports the write.
        await EngineHarness.EventuallyAsync(() =>
        {
            h.Time.Advance(TimeSpan.FromMilliseconds(300));
            return h.Events.OfType<ProfileReloadedEvent>().Any();
        }, "el vigilante real debía avisar del cambio");
        await h.IdleAsync();

        Assert.True(Shows(h, 0, 0, 0, 255));
    }

    [Fact]
    public async Task Stopping_the_engine_stops_listening_for_changes()
    {
        var h = await StartAsync(Colored("dev", "#FF0000"));
        var source = h.Changes!;

        await h.DisposeAsync();

        Assert.True(source.IsDisposed);
    }
}
