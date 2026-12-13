using ReN4.Core.Json;
using ReN4.Core.Runtime;
using ReN4.Engine.Actions;
using ReN4.Platform.MacOS;

namespace ReN4.Engine.Tests;

/// <summary>User switching, testing one action from the editor, and the JSON Pointer that names it.</summary>
public class CommandTests
{
    private const string Press = "/pages/0/keys/1,1/onPress";

    private static async Task<EngineHarness> StartWithAnaAsync()
    {
        var h = new EngineHarness();
        h.WriteProfile("dev", J.Simple("dev", J.Key("1,1", "\"style\": { \"background\": \"#FF0000\" }")));
        Assert.True(h.Db.Users.Create("ana", "Ana").IsSuccess);
        h.WriteProfile("ana-perfil", J.Simple("ana-perfil", J.Key("1,1", "\"style\": { \"background\": \"#0000FF\" }")), user: "ana");
        await h.StartAsync();
        return h;
    }

    [Fact]
    public async Task Switching_user_loads_that_users_profiles_and_remembers_the_choice()
    {
        await using var h = await StartWithAnaAsync();
        Assert.Equal("owner", h.Engine.GetStatus().UserId);

        var result = await h.Engine.SwitchUserAsync("ana");

        Assert.True(result.Ok, result.Message);
        var status = h.Engine.GetStatus();
        Assert.Equal("ana", status.UserId);
        Assert.Equal("ana-perfil", status.ActiveProfileId);
        Assert.Equal(["ana-perfil"], status.Profiles.Select(p => p.Id));
        Assert.Equal("ana", h.Db.AppState.GetActiveUserId());
        Assert.True(TestImages.IsNear(TestImages.Pixel(h.Deck.KeyImage(0)!, 56, 56), 0, 0, 255));
    }

    [Fact]
    public async Task Switching_to_an_unknown_user_is_refused_and_nothing_changes()
    {
        await using var h = await StartWithAnaAsync();

        var result = await h.Engine.SwitchUserAsync("nadie");

        Assert.False(result.Ok);
        Assert.False(string.IsNullOrWhiteSpace(result.Message));
        Assert.Equal("owner", h.Engine.GetStatus().UserId);
        Assert.Equal("owner", h.Db.AppState.GetActiveUserId());
    }

    [Fact]
    public async Task Switching_to_the_current_user_does_nothing()
    {
        await using var h = await StartWithAnaAsync();
        var draws = h.Deck.DrawCount;

        var result = await h.Engine.SwitchUserAsync("owner");

        Assert.True(result.Ok);
        Assert.Equal(draws, h.Deck.DrawCount);
    }

    [Fact]
    public async Task After_switching_user_actions_are_logged_for_that_user()
    {
        await using var h = await StartWithAnaAsync();
        h.WriteProfile("ana-perfil", J.Simple("ana-perfil", J.Key("1,1", J.OnPress(J.Media()))), user: "ana");
        await h.Engine.SwitchUserAsync("ana");
        await h.Engine.ReloadProfileAsync("ana-perfil");

        h.Deck.Press(0);
        await h.IdleAsync();

        Assert.Single(h.Db.ActionRuns.List("ana"));
        Assert.Empty(h.Db.ActionRuns.List("owner"));
    }

    [Fact]
    public async Task Switching_user_changes_the_brightness_to_that_users_preference()
    {
        await using var h = await StartWithAnaAsync();
        h.Db.Preferences.SetInt32("ana", "brightness", 25);

        await h.Engine.SwitchUserAsync("ana");

        Assert.Equal(25, h.Engine.GetStatus().Device.Brightness);
    }

    [Fact]
    public async Task Testing_an_action_runs_it_and_says_so()
    {
        await using var h = new EngineHarness();
        h.WriteProfile("dev", J.Simple("dev", J.Key("1,1", J.OnPress(J.Media("playpause")))));
        await h.StartAsync();

        var result = await h.Engine.TestActionAsync("dev", Press);
        await h.IdleAsync();

        Assert.True(result.Ok, result.Message);
        Assert.Equal(["media:PlayPause"], h.Calls.Lines);
        Assert.Equal(ActionOutcome.Succeeded, Assert.Single(h.Runs).Outcome);
    }

    [Fact]
    public async Task Testing_reads_the_saved_file_even_if_it_was_not_reloaded_yet()
    {
        await using var h = new EngineHarness();
        h.WriteProfile("dev", J.Simple("dev", J.Key("1,1", J.OnPress(J.Media("next")))));
        await h.StartAsync();

        h.WriteProfile("dev", J.Simple("dev", J.Key("1,1", J.OnPress(J.Media("previous")))));
        var result = await h.Engine.TestActionAsync("dev", Press);

        Assert.True(result.Ok, result.Message);
        Assert.Equal(["media:Previous"], h.Calls.Lines);
    }

    [Fact]
    public async Task Testing_a_step_inside_a_sequence_runs_only_that_step()
    {
        await using var h = new EngineHarness();
        h.WriteProfile("dev", J.Simple("dev", J.Key("1,1", J.OnPress(J.Sequence(J.Media("next") + ", " + J.Media("previous"))))));
        await h.StartAsync();

        var result = await h.Engine.TestActionAsync("dev", Press + "/steps/1");

        Assert.True(result.Ok, result.Message);
        Assert.Equal(["media:Previous"], h.Calls.Lines);
    }

    [Theory]
    [InlineData("pages/0/keys/1,1/onPress")]
    [InlineData("/pages/9/keys/1,1/onPress")]
    [InlineData("/pages/0/keys/9,9/onPress")]
    [InlineData("/pages/0/keys/1,1/onLongPress")]
    [InlineData("/pages/0/keys/1,1/onPress/steps/3")]
    [InlineData("/cualquier/cosa")]
    [InlineData("")]
    public async Task Testing_a_pointer_that_names_no_action_fails_with_a_message(string pointer)
    {
        await using var h = new EngineHarness();
        h.WriteProfile("dev", J.Simple("dev", J.Key("1,1", J.OnPress(J.Media()))));
        await h.StartAsync();

        var result = await h.Engine.TestActionAsync("dev", pointer);

        Assert.False(result.Ok);
        Assert.False(string.IsNullOrWhiteSpace(result.Message));
        Assert.Empty(h.Calls.Lines);
    }

    [Fact]
    public async Task Testing_an_unknown_profile_fails_with_a_message()
    {
        await using var h = new EngineHarness();
        h.WriteProfile("dev", J.Simple("dev", J.Key("1,1", J.OnPress(J.Media()))));
        await h.StartAsync();

        var result = await h.Engine.TestActionAsync("nada", Press);

        Assert.False(result.Ok);
        Assert.Contains("nada", result.Message);
    }

    [Fact]
    public async Task Testing_a_failing_action_reports_the_failure()
    {
        await using var h = new EngineHarness();
        h.Processes.Handler = (_, _) => Task.FromResult(new ProcessResult(1, false, false, "", "", false, null, TimeSpan.Zero));
        h.WriteProfile("dev", J.Simple("dev", J.Key("1,1", J.OnPress(J.Process("/bin/false")))));
        h.Approve("dev", Press);
        await h.StartAsync();

        var result = await h.Engine.TestActionAsync("dev", Press);
        await h.IdleAsync();

        Assert.False(result.Ok);
        Assert.Equal(ActionOutcome.Failed, Assert.Single(h.Runs).Outcome);
    }

    [Fact]
    public async Task Testing_before_the_engine_started_fails_cleanly()
    {
        await using var h = new EngineHarness();

        var result = await h.Engine.TestActionAsync("dev", Press);

        Assert.False(result.Ok);
    }

    // ---- ActionPointer ----

    private static ReN4.Core.Model.Profile Parse(string json) => ProfileJson.Deserialize(json)!;

    [Fact]
    public void Pointer_finds_keys_knobs_zones_and_swipes()
    {
        var profile = Parse(J.Simple("dev",
            J.Key("2,3", J.OnPress(J.Media("next")) + ", \"onRelease\": " + J.Media("previous") + ", \"onLongPress\": " + J.Hotkey("cmd+k")),
            knobs: J.Knob(2, "\"onRotateLeft\": " + J.Volume(-5) + ", \"onRotateRight\": " + J.Volume(5) + ", \"onPress\": " + J.Media()),
            strip: "\"zones\": { \"1\": { \"onTap\": " + J.Media() + " } }, \"onSwipeLeft\": " + J.Act("page.previous") + ", \"onSwipeRight\": " + J.Act("page.next")));

        foreach (var pointer in new[]
        {
            "/pages/0/keys/2,3/onPress", "/pages/0/keys/2,3/onRelease", "/pages/0/keys/2,3/onLongPress",
            "/pages/0/knobs/2/onRotateLeft", "/pages/0/knobs/2/onRotateRight", "/pages/0/knobs/2/onPress",
            "/pages/0/strip/zones/1/onTap", "/pages/0/strip/onSwipeLeft", "/pages/0/strip/onSwipeRight",
        })
        {
            Assert.True(ActionPointer.TryResolve(profile, pointer, out var action, out var error), pointer + ": " + error);
            Assert.NotNull(action);
        }
    }

    [Fact]
    public void Pointer_reaches_steps_nested_in_sequences()
    {
        var inner = J.Sequence(J.Media("next") + ", " + J.Hotkey("cmd+k"));
        var profile = Parse(J.Simple("dev", J.Key("1,1", J.OnPress(J.Sequence(J.Media() + ", " + inner)))));

        Assert.True(ActionPointer.TryResolve(profile, Press + "/steps/1/steps/1", out var action, out _));
        Assert.Equal("hotkey", action!.Type);
        Assert.False(ActionPointer.TryResolve(profile, Press + "/steps/0/steps/0", out _, out var error));
        Assert.False(string.IsNullOrEmpty(error));
    }

    [Fact]
    public void Pointer_with_a_negative_or_text_index_is_refused()
    {
        var profile = Parse(J.Simple("dev", J.Key("1,1", J.OnPress(J.Media()))));

        Assert.False(ActionPointer.TryResolve(profile, "/pages/-1/keys/1,1/onPress", out _, out _));
        Assert.False(ActionPointer.TryResolve(profile, "/pages/uno/keys/1,1/onPress", out _, out _));
        Assert.False(ActionPointer.TryResolve(profile, Press + "/steps/x", out _, out _));
    }
}
