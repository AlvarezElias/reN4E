using ReN4.Core.Runtime;
using ReN4.Platform.MacOS;

namespace ReN4.Engine.Tests;

/// <summary>How each action type reaches the platform services: arguments, expansion and results.</summary>
public class ActionTests
{
    /// <summary>A profile with one key whose press runs <paramref name="action"/>, already approved if sensitive.</summary>
    private static async Task<EngineHarness> StartAsync(string action, string extra = "", bool approve = true)
    {
        var h = new EngineHarness();
        h.WriteProfile("dev", J.Simple("dev", J.Key("1,1", J.OnPress(action)), extra: extra));
        if (approve)
        {
            h.Approve("dev", "/pages/0/keys/1,1/onPress");
        }

        await h.StartAsync();
        return h;
    }

    private static async Task PressAsync(EngineHarness h)
    {
        h.Deck.Press(0);
        await h.IdleAsync();
    }

    [Fact]
    public async Task Cycle_windows_reaches_the_launcher()
    {
        await using var h = await StartAsync(J.Act("app.open", "\"bundleId\":\"org.example.Editor\",\"cycleWindows\":true"), approve: false);
        await PressAsync(h);
        Assert.Equal(["cycle:org.example.Editor"], h.Calls.Lines);
    }

    [Theory]
    [InlineData("toggle", false, true, true)]
    [InlineData("on", false, true, true)]
    [InlineData("off", true, false, true)]
    [InlineData("toggle", true, true, false)]
    public async Task Microphone_is_separate_from_output_and_requires_approval(string mode, bool initial, bool expected, bool approved)
    {
        await using var h = await StartAsync(J.Act("audio.mute", $"\"mode\":\"{mode}\",\"microphone\":true"), approve: approved);
        h.Audio.InputMuted = initial;
        await PressAsync(h);
        Assert.Equal(expected, h.Audio.InputMuted);
        if (approved) Assert.Equal(["mic:" + expected], h.Calls.Lines);
        else Assert.Empty(h.Calls.Lines);
    }

    [Fact]
    public async Task App_toggle_expands_the_path_without_approval()
    {
        await using var h = await StartAsync(J.Act("app.open", "\"path\": \"~/Applications/Editor.app\", \"toggle\": true"), approve: false);
        await PressAsync(h);
        Assert.Equal(["toggle:/home/tester/Applications/Editor.app"], h.Calls.Lines);
    }

    [Fact]
    public async Task App_open_uses_the_bundle_id_or_the_expanded_path()
    {
        await using var byId = await StartAsync(J.Act("app.open", "\"bundleId\": \"com.apple.Safari\""));
        await PressAsync(byId);
        Assert.Equal(["app:com.apple.Safari"], byId.Calls.Lines);

        await using var byPath = await StartAsync(
            J.Act("app.open", "\"path\": \"${apps}/Editor.app\""), extra: ", \"variables\": { \"apps\": \"~/Applications\" }");
        await PressAsync(byPath);
        Assert.Equal(["app:/home/tester/Applications/Editor.app"], byPath.Calls.Lines);
    }

    [Fact]
    public async Task Web_urls_use_only_the_safe_schemes_and_expand_variables()
    {
        await using var h = await StartAsync(
            J.Act("url.open", "\"url\": \"https://${host}/panel\""), extra: ", \"variables\": { \"host\": \"example.test\" }");

        await PressAsync(h);

        Assert.Equal(["url:https://example.test/panel [http,https,mailto]"], h.Calls.Lines);
    }

    [Fact]
    public async Task File_open_expands_the_home_folder()
    {
        await using var h = await StartAsync(J.Act("file.open", "\"path\": \"~/Docs/notas.txt\""));

        await PressAsync(h);

        Assert.Equal(["file:/home/tester/Docs/notas.txt"], h.Calls.Lines);
    }

    [Fact]
    public async Task Process_run_passes_arguments_folder_environment_and_time_limit_without_a_shell()
    {
        await using var h = await StartAsync(
            J.Process("/usr/bin/env", "\"dotnet\", \"test\", \"--filter\", \"${filter}\"",
                "\"workingDirectory\": \"${repo}\", \"env\": { \"MODO\": \"${filter}\" }, \"timeoutSeconds\": 120"),
            extra: ", \"variables\": { \"repo\": \"~/src/api\", \"filter\": \"Name~Foo bar\" }");

        await PressAsync(h);

        var spec = Assert.Single(h.Processes.Specs);
        Assert.Equal("/usr/bin/env", spec.FileName);
        Assert.Equal(["dotnet", "test", "--filter", "Name~Foo bar"], spec.Arguments);
        Assert.Equal("/home/tester/src/api", spec.WorkingDirectory);
        Assert.Equal("Name~Foo bar", spec.Environment!["MODO"]);
        Assert.Equal(TimeSpan.FromSeconds(120), spec.Timeout);
        Assert.True(spec.UseLoginShellPath);
    }

    [Fact]
    public async Task Process_run_failure_is_reported_without_the_program_output()
    {
        await using var h = await StartAsync(J.Process("/bin/false"));
        h.Processes.Handler = (_, _) => Task.FromResult(new ProcessResult(3, false, false, "SECRETO-EN-SALIDA", "", false, null, TimeSpan.Zero));

        await PressAsync(h);

        var run = Assert.Single(h.Runs);
        Assert.Equal(ActionOutcome.Failed, run.Outcome);
        Assert.DoesNotContain("SECRETO", run.Message);
        Assert.Contains("código 3", run.Message);
    }

    [Fact]
    public async Task Terminal_run_sends_the_command_and_expanded_folder()
    {
        await using var h = await StartAsync(
            J.Act("terminal.run", "\"command\": \"docker compose logs --follow api\", \"workingDirectory\": \"${repo}\""),
            extra: ", \"variables\": { \"repo\": \"~/src/api\" }");

        await PressAsync(h);

        var command = Assert.Single(h.Terminal.Commands);
        Assert.Equal("docker compose logs --follow api", command.Command);
        Assert.Equal("/home/tester/src/api", command.WorkingDirectory);
    }

    [Fact]
    public async Task Hotkey_and_text_go_to_the_keyboard_with_variables_expanded()
    {
        await using var hotkey = await StartAsync(J.Hotkey("cmd+shift+4"));
        await PressAsync(hotkey);
        Assert.Equal(["hotkey:cmd+shift+4"], hotkey.Calls.Lines);

        await using var text = await StartAsync(
            J.Act("text.type", "\"text\": \"hola ${nombre}\""), extra: ", \"variables\": { \"nombre\": \"Ana\" }");
        await PressAsync(text);
        Assert.Equal(["type:hola Ana"], text.Calls.Lines);
    }

    [Fact]
    public async Task Typed_text_never_reaches_the_log_or_the_events()
    {
        await using var h = await StartAsync(J.Act("text.type", "\"text\": \"CLAVE-SECRETA-123\""));

        await PressAsync(h);

        var record = Assert.Single(h.Db.ActionRuns.List("owner"));
        Assert.Equal("text.type", record.ActionType);
        Assert.Equal("succeeded", record.Result);
        Assert.DoesNotContain("CLAVE", record.Error ?? "");
        Assert.DoesNotContain(h.Events.OfType<ActionRunEvent>(), e => (e.Message ?? "").Contains("CLAVE"));
        Assert.DoesNotContain(h.Logs, l => l.Contains("CLAVE"));
    }

    [Theory]
    [InlineData("playpause", "media:PlayPause")]
    [InlineData("next", "media:Next")]
    [InlineData("previous", "media:Previous")]
    public async Task Media_commands_map_to_system_keys(string command, string expected)
    {
        await using var h = await StartAsync(J.Media(command));

        await PressAsync(h);

        Assert.Equal([expected], h.Calls.Lines);
    }

    [Theory]
    [InlineData("toggle", "mute:toggle")]
    [InlineData("on", "mute:on")]
    [InlineData("off", "mute:off")]
    public async Task Mute_modes_map_to_the_audio_service(string mode, string expected)
    {
        await using var h = await StartAsync(J.Act("audio.mute", $"\"mode\": \"{mode}\""));

        await PressAsync(h);

        Assert.Equal([expected], h.Calls.Lines);
    }

    [Fact]
    public async Task Volume_changes_by_the_step()
    {
        await using var h = await StartAsync(J.Volume(-6));

        await PressAsync(h);

        Assert.Equal(["volume:-6"], h.Calls.Lines);
    }

    [Fact]
    public async Task Apple_shortcut_runs_by_name()
    {
        await using var h = await StartAsync(J.Act("shortcut.run", "\"name\": \"Mi atajo\""));

        await PressAsync(h);

        Assert.Equal(["shortcut:Mi atajo"], h.Calls.Lines);
    }

    [Fact]
    public async Task Applescript_travels_as_one_argument_of_osascript()
    {
        const string Script = "tell application \"Finder\" to activate";
        await using var h = await StartAsync(J.Act("applescript", $"\"script\": \"{Script.Replace("\"", "\\\"")}\""));

        await PressAsync(h);

        var spec = Assert.Single(h.Processes.Specs);
        Assert.Equal("/usr/bin/osascript", spec.FileName);
        Assert.Equal(["-e", Script], spec.Arguments);
    }

    [Fact]
    public async Task Sequence_runs_steps_in_order_and_waits_for_delays_on_the_clock()
    {
        await using var h = await StartAsync(J.Sequence(
            J.Act("app.open", "\"bundleId\": \"com.docker.docker\"") + ", " + J.Delay(2000) + ", " + J.Media("next")));

        h.Deck.Press(0);
        await EngineHarness.EventuallyAsync(() => h.Calls.Count == 1, "el primer paso corrió");
        Assert.Equal(["app:com.docker.docker"], h.Calls.Lines);

        await h.ArmedAsync(2_000);
        await h.StepAsync(1999);
        Assert.Single(h.Calls.Lines);

        h.Time.Advance(TimeSpan.FromMilliseconds(1));
        await h.IdleAsync();
        Assert.Equal(["app:com.docker.docker", "media:Next"], h.Calls.Lines);
        Assert.Equal(ActionOutcome.Succeeded, Assert.Single(h.Runs).Outcome);
    }

    [Fact]
    public async Task Sequence_stops_at_the_first_failure_by_default()
    {
        await using var h = await StartAsync(J.Sequence(
            J.Act("app.open", "\"bundleId\": \"a.b\"") + ", " + J.Media("next")));
        h.Apps.Result = PlatformResult.Fail("No se pudo abrir.");

        await PressAsync(h);

        Assert.Equal(["app:a.b"], h.Calls.Lines);
        var run = Assert.Single(h.Runs);
        Assert.Equal(ActionOutcome.Failed, run.Outcome);
        Assert.Equal("No se pudo abrir.", run.Message);
    }

    [Fact]
    public async Task Sequence_with_on_error_continue_keeps_going_and_reports_the_failure()
    {
        await using var h = await StartAsync(J.Sequence(
            J.Act("app.open", "\"bundleId\": \"a.b\"") + ", " + J.Media("next"), "\"onError\": \"continue\""));
        h.Apps.Result = PlatformResult.Fail("No se pudo abrir.");

        await PressAsync(h);

        Assert.Equal(["app:a.b", "media:Next"], h.Calls.Lines);
        var run = Assert.Single(h.Runs);
        Assert.Equal(ActionOutcome.Failed, run.Outcome);
        Assert.StartsWith("1 de 2 pasos fallaron", run.Message);
    }

    [Fact]
    public async Task Delay_is_cancelled_when_the_engine_shuts_down()
    {
        await using var h = await StartAsync(J.Sequence(J.Delay(60_000) + ", " + J.Media("next")));

        h.Deck.Press(0);
        await h.ArmedAsync(60_000);
        await h.Engine.DisposeAsync();

        Assert.Empty(h.Calls.Lines);
        Assert.Equal(ActionOutcome.Cancelled, Assert.Single(h.Runs).Outcome);
    }

    [Fact]
    public async Task Process_that_hangs_times_out_with_its_own_limit()
    {
        await using var h = await StartAsync(J.Process("/usr/bin/sleep", "\"999\"", "\"timeoutSeconds\": 5"));
        h.Processes.Handler = (_, ct) => FakeProcessRunner.Hang(ct);

        h.Deck.Press(0);
        await EngineHarness.EventuallyAsync(() => h.Processes.Specs.Count == 1, "el proceso arrancó");
        await h.StepAsync(4999);
        Assert.Empty(h.Runs);

        h.Time.Advance(TimeSpan.FromMilliseconds(1));
        await h.IdleAsync();
        var run = Assert.Single(h.Runs);
        Assert.Equal(ActionOutcome.TimedOut, run.Outcome);
        Assert.Contains("5 s", run.Message);
    }

    [Fact]
    public async Task Actions_without_their_own_limit_time_out_after_30_seconds()
    {
        await using var h = await StartAsync(J.Act("shortcut.run", "\"name\": \"Lento\""));
        h.Shortcuts.Hang = true;

        h.Deck.Press(0);
        await EngineHarness.EventuallyAsync(() => h.Calls.Count == 1, "el atajo arrancó");
        await h.StepAsync(29_000);
        Assert.Empty(h.Runs);

        h.Time.Advance(TimeSpan.FromSeconds(1));
        await h.IdleAsync();
        Assert.Equal(ActionOutcome.TimedOut, Assert.Single(h.Runs).Outcome);
    }

    [Fact]
    public async Task Unknown_action_type_is_blocked_and_never_runs()
    {
        await using var h = await StartAsync(J.Act("hologram.show"), approve: false);

        await PressAsync(h);

        Assert.Empty(h.Calls.Lines);
        var run = Assert.Single(h.Runs);
        Assert.Equal(ActionOutcome.Blocked, run.Outcome);
        Assert.Equal("hologram.show", run.ActionType);
    }

    [Fact]
    public async Task Every_run_is_logged_with_user_trigger_and_result()
    {
        await using var h = await StartAsync(J.Media("next"));

        await PressAsync(h);

        var record = Assert.Single(h.Db.ActionRuns.List("owner"));
        Assert.Equal("dev", record.ProfileId);
        Assert.Equal("media", record.ActionType);
        Assert.Equal("press", record.Trigger);
        Assert.Equal("succeeded", record.Result);
        Assert.Null(record.Error);
    }
}
