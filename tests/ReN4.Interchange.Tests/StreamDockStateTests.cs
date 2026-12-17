using ReN4.Core.Actions;
using ReN4.Interchange.StreamDock;

namespace ReN4.Interchange.Tests;

public class StreamDockStateTests
{
    private const string Looks = """
        [{"Title":"Uno","Image":"a.png","TitleColor":"#123456"},{"Title":"Dos","Image":"b.gif","TitleAlignment":"top"}]
        """;

    private static string Control(string kind, string extra = "", string controller = "Keypad", int index = 1, string looks = Looks) =>
        $$"""
        {"UUID":"com.hotspot.streamdock.{{kind}}","Controller":"{{controller}}",
         "State":{{index}},"States":{{looks}} {{extra}}}
        """;

    private static string Create(SdRun run, string action, string coordinate = "0,1")
    {
        var dir = Sd.Profile(run.Source, "DEMO", "Demo", Sd.Actions((coordinate, action)));
        Sd.Image(dir, "a.png");
        Sd.Image(dir, "b.gif", Mbg.Gif());
        return dir;
    }

    [Fact]
    public async Task Hotkey_switch_rotates_images_and_shortcuts_together_and_keeps_both_pending()
    {
        using var run = new SdRun();
        var settings = ",\"Settings\":{\"Hotkeys\":[" + Sd.Hotkey(0, cmd: true) + "," + Sd.Hotkey(1, cmd: true) + "]}";
        var dir = Create(run, Control("system.hotkeySwitch", settings));
        var source = File.ReadAllText(Path.Combine(dir, "manifest.json"));
        await run.ImportAsync();
        Assert.True(run.Result.Success);
        var key = run.Key("demo", "1,1");
        Assert.Null(key.OnPress);
        var states = key.States!;
        Assert.Equal(["Dos", "Uno"], states.Select(s => s.Title));
        Assert.Equal(["cmd+s", "cmd+a"], states.Select(s => Assert.IsType<HotkeyAction>(s.OnPress).Keys));
        Assert.Equal("top", states[0].Style!.TitlePosition);
        Assert.Equal("#123456", states[1].Style!.TitleColor);
        Assert.Equal(Mbg.Gif(), File.ReadAllBytes(Path.Combine(run.Target, "demo", states[0].Icon!.File!)));
        Assert.Equal(2, run.Result.SensitiveActionCount);
        Assert.Contains(run.Result.Actions, a => a.SourceLocation.EndsWith("/States[1]") && a.TargetLocation == "demo/pages/0/keys/1,1/states/0/onPress");
        Assert.Equal(source, File.ReadAllText(Path.Combine(dir, "manifest.json")));
    }

    [Fact]
    public async Task Toggle_keeps_branches_separate_including_a_sequence()
    {
        using var run = new SdRun();
        var branches = ",\"Actions\":[[" + Sd.Act("page.next") + "," + Sd.Act("touchbar.nexttrack") + "]," + Sd.Act("touchbar.mute") + "]";
        Create(run, Control("multiactions.toggle", branches));
        await run.ImportAsync();
        var states = run.Key("demo", "1,1").States!;
        Assert.IsType<AudioMuteAction>(states[0].OnPress);
        Assert.Equal(2, Assert.IsType<SequenceAction>(states[1].OnPress).Steps!.Count);
        Assert.Contains(run.Result.Actions, a => a.TargetLocation == "demo/pages/0/keys/1,1/states/1/onPress/steps/1");
    }

    [Fact]
    public async Task Mute_uses_system_order_and_retains_knob_turns()
    {
        using var run = new SdRun();
        Create(run, Control("touchbar.volume", controller: "Knob"), "0,0");
        await run.ImportAsync();
        var knob = run.Load("demo").Pages[0].Knobs!["1"];
        Assert.Equal("Dos", knob.Title);
        Assert.Equal("audio.muted", knob.StateSource!.Type);
        Assert.Equal(["Uno", "Dos"], knob.States!.Select(s => s.Title));
        Assert.IsType<AudioMuteAction>(knob.OnPress);
        Assert.True(Assert.IsType<AudioVolumeAction>(knob.OnRotateLeft).Step < 0);
        Assert.True(Assert.IsType<AudioVolumeAction>(knob.OnRotateRight).Step > 0);
        Assert.Contains(run.Result.Messages, m => m.Code == "streamdock.state-mute");
    }

    [Fact]
    public async Task Play_pause_uses_local_cycle_and_original_plugin_image_indexes()
    {
        using var run = new SdRun();
        using var app = new TempDir();
        SdPlugins.Create(app.Path, "player", "[" + SdPlugins.Action("touchbar.playpause", "Images/a", "Images/b") + "]",
            ("Images/a.png", Samples.Png), ("Images/b.gif", Mbg.Gif()));
        Create(run, Control("touchbar.playpause", looks: "[{},{}]"));
        await run.ImportAsync(options: new StreamDockImportOptions { AppResourcesPath = app.Path });
        var key = run.Key("demo", "1,1");
        Assert.Null(key.StateSource);
        Assert.IsType<MediaAction>(key.OnPress);
        Assert.EndsWith(".gif", key.States![0].Icon!.File);
        Assert.EndsWith(".png", key.States[1].Icon!.File);
        Assert.Contains(run.Result.Messages, m => m.Code == "streamdock.state-playback");
    }

    [Theory]
    [InlineData("system.hotkeySwitch", ",\"Settings\":{\"Hotkeys\":[]}")]
    [InlineData("system.hotkeySwitch", ",\"Settings\":{\"Hotkeys\":[{},{}]}")]
    [InlineData("multiactions.toggle", ",\"Actions\":[{}]")]
    [InlineData("obsstudio.record", "")]
    [InlineData("page.next", "")]
    public async Task Unknown_transition_keeps_visible_look_and_reports_it(string type, string extra)
    {
        using var run = new SdRun();
        Create(run, Control(type, extra));
        await run.ImportAsync();
        var key = run.Key("demo", "1,1");
        Assert.Equal("Dos", key.Title);
        Assert.Null(key.States);
        Assert.EndsWith(".gif", key.Icon!.File);
        Assert.Contains(run.Result.Messages, m => m.Code == "streamdock.state-static");
        if (type != "page.next") Assert.IsType<UnknownAction>(key.OnPress);
    }

    [Fact]
    public async Task Plugin_controlled_state_does_not_cycle_even_for_a_known_toggle()
    {
        using var run = new SdRun();
        using var app = new TempDir();
        SdPlugins.Create(app.Path, "player", """
            [{"UUID":"com.hotspot.streamdock.touchbar.playpause","DisableAutomaticStates":true}]
            """);
        Create(run, Control("touchbar.playpause", index: 9));
        await run.ImportAsync(options: new StreamDockImportOptions { AppResourcesPath = app.Path });
        Assert.Null(run.Key("demo", "1,1").States);
        Assert.Equal("Dos", run.Key("demo", "1,1").Title);
        Assert.Contains(run.Result.Messages, m => m.Code == "streamdock.state-index");
    }

    [Fact]
    public async Task Hidden_unsafe_image_is_rejected_without_inheriting_the_visible_icon()
    {
        using var run = new SdRun();
        Create(run, Control("touchbar.mute", looks: """
            [{"Title":"Sonido","Image":"../outside.png"},{"Title":"Silencio","Image":"b.gif"}]
            """));
        await run.ImportAsync();
        var key = run.Key("demo", "1,1");
        Assert.Null(key.Icon);
        Assert.Null(key.States![0].Icon);
        Assert.NotNull(key.States[1].Icon);
        Assert.Contains(run.Result.Messages, m => m.Code == "streamdock.image-path");
    }

    [Fact]
    public async Task Common_knob_branches_keep_profile_level_report_paths()
    {
        using var run = new SdRun();
        var branches = ",\"Actions\":[" + Sd.Act("touchbar.nexttrack") + "," + Sd.Act("touchbar.mute") + "]";
        var knob = Control("multiactions.LunBo", branches, "Knob", looks: """[{"Title":"A"},{"Title":"B"}]""");
        var actions = Sd.Actions(("0,0", knob));
        var dir = Sd.Profile(run.Source, "DEMO", "Demo", actions, pages: Sd.PageList("DEMO", "P2"));
        Sd.Page(dir, "P2", actions);
        await run.ImportAsync();
        var profile = run.Load("demo");
        Assert.Equal("B", profile.Knobs!["1"].States![0].Title);
        Assert.All(profile.Pages, page => Assert.Null(page.Knobs));
        Assert.Equal(2, run.Result.Actions.Count(a => a.TargetLocation == "demo/knobs/1/states/0/onPress"));
    }

    [Fact]
    public async Task Explicit_automatic_states_rotate_all_visuals_without_duplicating_the_base_action()
    {
        using var run = new SdRun();
        Create(run, Control("page.next", ",\"DisableAutomaticStates\":false",
            looks: """[{"Title":"A"},{"Title":"B"},{"Title":"C"}]"""));
        await run.ImportAsync();
        var key = run.Key("demo", "1,1");
        Assert.Equal(["B", "C", "A"], key.States!.Select(s => s.Title));
        Assert.IsType<PageNextAction>(key.OnPress);
        Assert.Single(ProfileActions.Enumerate(run.Load("demo")));
    }
}
