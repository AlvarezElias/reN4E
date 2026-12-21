using System.Security.Cryptography;
using System.Text.Json;
using ReN4.Core.Actions;
using ReN4.Core.Validation;
using ReN4.Interchange.StreamDock;

namespace ReN4.Interchange.Tests;

public sealed class StreamDockImporterTests
{
    private static async Task<SdRun> RunAsync(string actions, string name = "Mi Perfil", string[]? pages = null, Action<SdRun, string>? setup = null)
    {
        var run = new SdRun();
        var dir = Sd.Profile(run.Source, "ZK9X-0001", name, actions, pages);
        Sd.Image(dir, "a.png");
        setup?.Invoke(run, dir);
        await run.ImportAsync();
        return run;
    }

    /// <summary>One action on the first key (1,1) or, for a knob, on the first knob (N4 family grid: knobs at y=0, keys at y=1 and 2).</summary>
    private static async Task<SdRun> SingleAsync(string kind, string settings = "{}", string controller = "Keypad", string? coordinate = null, bool plugin = false)
    {
        coordinate ??= controller == "Knob" ? "0,0" : "0,1";
        var run = await RunAsync(Sd.Actions((coordinate, Sd.Act(kind, settings, controller, plugin: plugin))));
        Assert.True(run.Result.Success, run.Result.ToDetailedText());
        return run;
    }

    // ---------- action types ----------

    [Fact]
    public async Task Website_Http_ConvertsToUrlOpen()
    {
        using var run = await SingleAsync("system.website", """{ "path": "https://example.org/inicio", "openInBrowser": true }""");

        var action = Assert.IsType<UrlOpenAction>(run.Key("mi-perfil", "1,1").OnPress);
        Assert.Equal("https://example.org/inicio", action.Url);
        Assert.False(action.IsSensitive);
        Assert.Equal(ActionStatus.Converted, run.Entry("system.website").Status);
    }

    [Fact]
    public async Task Website_CustomScheme_IsSensitiveAndWarns()
    {
        using var run = await SingleAsync("system.website", """{ "path": "ejemplo-app://abrir/algo" }""");

        Assert.True(run.Key("mi-perfil", "1,1").OnPress!.IsSensitive);
        Assert.Equal(ActionStatus.ConvertedWithWarning, run.Entry("system.website").Status);
        Assert.Equal(1, run.Result.SensitiveActionCount);
    }

    [Fact]
    public async Task Hotkey_UsesVKeyCodeAndModifiers()
    {
        // 21 is the virtual key code of "4".
        using var run = await SingleAsync("system.hotkey", $$"""{ "Hotkeys": [ {{Sd.Hotkey(21, cmd: true, shift: true)}} ] }""");

        var action = Assert.IsType<HotkeyAction>(run.Key("mi-perfil", "1,1").OnPress);
        Assert.Equal("cmd+shift+4", action.Keys);
        Assert.True(action.IsSensitive);
    }

    [Fact]
    public async Task Hotkey_OnKey_UsesOnlyTheFirstSlot_AndWarnsAboutTheOthers()
    {
        using var run = await SingleAsync("system.hotkey", $$"""{ "Hotkeys": [ {{Sd.Hotkey(8, cmd: true)}}, {{Sd.Hotkey(9, cmd: true, option: true)}}, {{Sd.Hotkey(0)}} ] }""");

        Assert.Equal("cmd+c", Assert.IsType<HotkeyAction>(run.Key("mi-perfil", "1,1").OnPress).Keys);
        var entry = run.Entry("system.hotkey");
        Assert.Equal(ActionStatus.ConvertedWithWarning, entry.Status);
        Assert.Contains("primera casilla", entry.Message);
    }

    [Fact]
    public async Task Hotkey_OnKnob_SlotsAreTurnLeftTurnRightAndPress()
    {
        using var run = await SingleAsync("system.hotkey",
            $$"""{ "Hotkeys": [ {{Sd.Hotkey(123, option: true)}}, {{Sd.Hotkey(124, option: true)}}, {{Sd.Hotkey(18, cmd: true)}} ] }""", controller: "Knob");

        var knob = run.Load("mi-perfil").Pages[0].Knobs!["1"];
        Assert.Equal("alt+left", Assert.IsType<HotkeyAction>(knob.OnRotateLeft).Keys);
        Assert.Equal("alt+right", Assert.IsType<HotkeyAction>(knob.OnRotateRight).Keys);
        Assert.Equal("cmd+1", Assert.IsType<HotkeyAction>(knob.OnPress).Keys);
        Assert.Equal(ActionStatus.Converted, run.Entry("system.hotkey").Status);
    }

    [Fact]
    public async Task Hotkey_OnKnob_ASlotWithAnUnknownCode_IsLostAlone_AndTheOthersAreKept()
    {
        using var run = await SingleAsync("system.hotkey",
            $$"""{ "Hotkeys": [ {{Sd.Hotkey(123, option: true)}}, {{Sd.Hotkey(9999)}}, {{Sd.Hotkey(18, cmd: true)}} ] }""", controller: "Knob");

        var knob = run.Load("mi-perfil").Pages[0].Knobs!["1"];
        Assert.Equal("alt+left", Assert.IsType<HotkeyAction>(knob.OnRotateLeft).Keys);
        Assert.Null(knob.OnRotateRight);
        Assert.Equal("cmd+1", Assert.IsType<HotkeyAction>(knob.OnPress).Keys);
        var entry = run.Entry("system.hotkey");
        Assert.Equal(ActionStatus.ConvertedWithWarning, entry.Status);
        Assert.Contains("giro a la derecha", entry.Message);
        Assert.Contains("9999", entry.Message);
    }

    [Fact]
    public async Task Hotkey_OnKnob_WhenEverySlotIsUnknown_IsUnsupported()
    {
        using var run = await SingleAsync("system.hotkey",
            $$"""{ "Hotkeys": [ {{Sd.Hotkey(9998)}}, {{Sd.EmptyHotkey()}}, {{Sd.Hotkey(9999)}} ] }""", controller: "Knob");

        Assert.Equal(ActionStatus.Unsupported, run.Entry("system.hotkey").Status);
    }

    [Fact]
    public async Task Hotkey_OnKnob_WithEmptySlots_KeepsOnlyTheUsedOnes()
    {
        using var run = await SingleAsync("system.hotkey",
            $$"""{ "Hotkeys": [ {{Sd.EmptyHotkey()}}, {{Sd.Hotkey(126)}}, {{Sd.EmptyHotkey()}} ] }""", controller: "Knob");

        var knob = run.Load("mi-perfil").Pages[0].Knobs!["1"];
        Assert.Null(knob.OnRotateLeft);
        Assert.Equal("up", Assert.IsType<HotkeyAction>(knob.OnRotateRight).Keys);
        Assert.Null(knob.OnPress);
    }

    [Fact]
    public async Task Hotkey_OnKnob_WithUnknownCode_IsKeptAsUnknownAction()
    {
        using var run = await SingleAsync("system.hotkey", $$"""{ "Hotkeys": [ {{Sd.Hotkey(250)}}, {{Sd.EmptyHotkey()}}, {{Sd.EmptyHotkey()}} ] }""", controller: "Knob");

        Assert.IsType<UnknownAction>(run.Load("mi-perfil").Pages[0].Knobs!["1"].OnPress);
        Assert.Equal(ActionStatus.Unsupported, run.Entry("system.hotkey").Status);
    }

    [Fact]
    public async Task Hotkey_EmptySlots_AreSkippedSilently()
    {
        using var run = await SingleAsync("system.hotkey", $$"""{ "Hotkeys": [ {{Sd.Hotkey(8, cmd: true)}}, {{Sd.EmptyHotkey()}}, {{Sd.EmptyHotkey()}} ] }""");

        Assert.Equal("cmd+c", Assert.IsType<HotkeyAction>(run.Key("mi-perfil", "1,1").OnPress).Keys);
        Assert.Equal(ActionStatus.Converted, run.Entry("system.hotkey").Status);
        Assert.Equal(0, run.Result.Count(ActionStatus.Unsupported));
    }

    [Fact]
    public async Task Hotkey_AllSlotsEmpty_IsIgnoredAsEmpty()
    {
        using var run = await SingleAsync("system.hotkey", $$"""{ "Hotkeys": [ {{Sd.EmptyHotkey()}}, {{Sd.EmptyHotkey()}}, {{Sd.EmptyHotkey()}} ] }""");

        var entry = run.Entry("system.hotkey");
        Assert.Equal(ActionStatus.Ignored, entry.Status);
        Assert.Contains("Atajo vacío", entry.Message);
        Assert.Null(run.Key("mi-perfil", "1,1").OnPress);
    }

    [Fact]
    public async Task Hotkey_NativeCodeIsOnlyAFallbackWhenVKeyCodeIsMinusOne()
    {
        using var run = await SingleAsync("system.hotkey", $$"""{ "Hotkeys": [ {{Sd.Hotkey(-1, 0)}} ] }""");

        Assert.Equal("a", Assert.IsType<HotkeyAction>(run.Key("mi-perfil", "1,1").OnPress).Keys);
    }

    [Fact]
    public async Task Hotkey_AllFourModifiers_AreMappedAndKeyModifiersIsIgnored()
    {
        using var run = await SingleAsync("system.hotkey", $$"""{ "Hotkeys": [ {{Sd.Hotkey(0, cmd: true, shift: true, ctrl: true, option: true)}} ] }""");

        Assert.Equal("cmd+ctrl+alt+shift+a", Assert.IsType<HotkeyAction>(run.Key("mi-perfil", "1,1").OnPress).Keys);
    }

    // ---------- grids of other devices ----------

    private static StreamDockImportOptions Others(bool reflow = true) =>
        new() { IncludeOtherDevices = true, Reflow = reflow };

    /// <summary>A profile of another device (K1 Pro): not imported unless asked for, and the only kind that is relocated.</summary>
    private static async Task<SdRun> GridAsync(int columns, int rows, StreamDockImportOptions? options = null, string deviceType = "K1ProUS")
    {
        var run = new SdRun();
        Sd.Profile(run.Source, "ZK9X-0001", "Mi Perfil", Sd.Grid(columns, rows), deviceType: deviceType);
        await run.ImportAsync(options: options ?? Others());
        return run;
    }

    [Theory]
    [InlineData(5, 3, 2)]
    [InlineData(6, 3, 2)]
    [InlineData(3, 6, 2)]
    [InlineData(8, 4, 4)]
    public async Task LargerGrids_OfOtherDevices_AreRelocatedInReadingOrderOnPagesOfTen(int columns, int rows, int expectedPages)
    {
        using var run = await GridAsync(columns, rows);

        Assert.True(run.Result.Success, run.Result.ToDetailedText());
        Assert.Equal(0, run.Result.Count(ActionStatus.Unsupported));
        var pages = run.Load("mi-perfil").Pages;
        Assert.Equal(expectedPages, pages.Count);
        Assert.Equal("Principal", pages[0].Name);
        Assert.Equal("Principal (2)", pages[1].Name);
        Assert.Equal(columns * rows, pages.Sum(p => p.Keys!.Count));
        Assert.All(pages.Take(pages.Count - 1), p => Assert.Equal(10, p.Keys!.Count));

        var expected = Enumerable.Range(0, rows).SelectMany(y => Enumerable.Range(0, columns).Select(x => $"K{x}-{y}")).ToList();
        var actual = pages.SelectMany(p => p.Keys!.OrderBy(k => k.Key, KeyOrder.Instance).Select(k => k.Value.Title!)).ToList();
        Assert.Equal(expected, actual);
        Assert.Equal(expected[0], pages[0].Keys!["1,1"].Title);
        Assert.Equal(expected[5], pages[0].Keys!["2,1"].Title);
        Assert.Equal(expected[10], pages[1].Keys!["1,1"].Title);
    }

    [Fact]
    public async Task RelocatedPages_ReportOneWarningPerProfile_AndHaveUniqueIds()
    {
        using var run = await GridAsync(5, 3);

        var warning = Assert.Single(run.Result.Messages, m => m.Code == "streamdock.reflow");
        Assert.Equal(MessageSeverity.Warning, warning.Severity);
        Assert.Contains("5×3", warning.Text);
        Assert.Contains("15 teclas", warning.Text);
        Assert.Contains("2 páginas", warning.Text);
        var ids = run.Load("mi-perfil").Pages.Select(p => p.Id).ToList();
        Assert.Equal(ids.Count, ids.Distinct().Count());
    }

    [Fact]
    public async Task N4FamilyGrid_5x3_IsExact_AndNeverTriggersTheRelocationWarning()
    {
        using var run = await GridAsync(5, 3, deviceType: "MBox-N4E");

        var pages = run.Load("mi-perfil").Pages;
        var page = Assert.Single(pages);
        Assert.DoesNotContain(run.Result.Messages, m => m.Code == "streamdock.reflow");
        Assert.Equal(["1", "2", "3", "4"], page.Knobs!.Keys.Order());
        Assert.Equal(10, page.Keys!.Count);
        Assert.Equal("K0-1", page.Keys["1,1"].Title);
        Assert.Equal("K4-1", page.Keys["1,5"].Title);
        Assert.Equal("K0-2", page.Keys["2,1"].Title);
        Assert.Equal("K4-2", page.Keys["2,5"].Title);
        Assert.Equal("K0-0", page.Knobs["1"].Title);
        Assert.Equal("K3-0", page.Knobs["4"].Title);
        Assert.Equal(1, run.Result.Count(ActionStatus.Unsupported)); // 4,0 does not exist on the panel
        Assert.Contains(run.Result.Actions, a => a.Status == ActionStatus.Unsupported && a.SourceLocation.EndsWith("Actions[4,0]"));
    }

    [Theory]
    [InlineData("MBox-N4E")]
    [InlineData("MBox-N4")]
    [InlineData("N4ProE")]
    [InlineData("N4Pro")]
    [InlineData("mbox-n4e ")]
    [InlineData("  N4PRO")]
    public async Task EveryDeviceTypeOfTheN4Family_UsesTheSameGrid_ComparedWithoutSpacesOrCase(string deviceType)
    {
        using var run = new SdRun();
        Sd.Profile(run.Source, "ZK9X-0001", "Mi Perfil", Sd.Actions(
            ("0,0", Sd.Act("page.change", controller: "", title: "perilla")),
            ("0,1", Sd.Act("page.change", title: "arriba")),
            ("4,2", Sd.Act("page.change", title: "abajo"))), deviceType: deviceType);

        // The N4 Pro ones are of the family (same grid) but are not the connected device: they are chosen by hand.
        await run.ImportAsync(options: new StreamDockImportOptions { SourceIds = ["ZK9X-0001"] });

        var page = run.Load("mi-perfil").Pages[0];
        Assert.Equal("perilla", page.Knobs!["1"].Title);
        Assert.Equal("arriba", page.Keys!["1,1"].Title);
        Assert.Equal("abajo", page.Keys["2,5"].Title);
    }

    [Fact]
    public async Task Reflow_Disabled_KeepsTheOldBehaviourForOtherDevices()
    {
        using var run = await GridAsync(5, 3, Others(reflow: false));

        Assert.Single(run.Load("mi-perfil").Pages);
        Assert.Equal(5, run.Result.Count(ActionStatus.Unsupported));
        Assert.DoesNotContain(run.Result.Messages, m => m.Code == "streamdock.reflow");
    }

    [Fact]
    public async Task Reflow_KeepsKnobsAndStripOnTheFirstPage()
    {
        using var run = new SdRun();
        var items = Enumerable.Range(0, 3).SelectMany(y => Enumerable.Range(0, 5)
            .Select(x => ($"{x},{y}", Sd.Act("page.change")))).ToList();
        items.Add(("0,0", Sd.Act("page.change", controller: "Knob")));
        items.RemoveAt(0);
        items.Add(("-1,-1", Sd.Act("system.website", """{ "path": "https://example.org" }""")));
        Sd.Profile(run.Source, "ZK9X-0001", "Mi Perfil", Sd.Actions(items.ToArray()), deviceType: "XL");
        await run.ImportAsync(options: Others());

        var pages = run.Load("mi-perfil").Pages;
        Assert.Equal(2, pages.Count);
        Assert.NotNull(pages[0].Knobs);
        Assert.NotNull(pages[0].Strip);
        Assert.Null(pages[1].Knobs);
        Assert.Null(pages[1].Strip);
    }

    private sealed class KeyOrder : IComparer<string>
    {
        public static readonly KeyOrder Instance = new();

        public int Compare(string? a, string? b) => string.CompareOrdinal(a, b);
    }

    [Fact]
    public async Task Hotkey_UnknownCode_IsKeptAsUnknownAction()
    {
        using var run = await SingleAsync("system.hotkey", $$"""{ "Hotkeys": [ {{Sd.Hotkey(250)}} ] }""");

        Assert.IsType<UnknownAction>(run.Key("mi-perfil", "1,1").OnPress);
        Assert.Equal(ActionStatus.Unsupported, run.Entry("system.hotkey").Status);
    }

    [Fact]
    public async Task ProfileRotate_LinksToImportedProfile()
    {
        using var run = new SdRun();
        var otro = Sd.Profile(run.Source, "ZZ-OTRO", "Otro", Sd.Actions());
        var uno = Sd.Profile(run.Source, "AA-UNO", "Uno", Sd.Actions(("0,1", Sd.Act("profile.rotate", """{ "ProfileUUID": "ZZ-OTRO.sdProfile", "DeviceUUID": "X" }"""))));
        Assert.True(Directory.Exists(otro) && Directory.Exists(uno));

        await run.ImportAsync();

        Assert.True(run.Result.Success, run.Result.ToDetailedText());
        Assert.Equal("otro", Assert.IsType<ProfileSwitchAction>(run.Key("uno", "1,1").OnPress).Profile);
    }

    [Fact]
    public async Task ProfileRotate_ToProfileNotImported_IsReported()
    {
        using var run = await SingleAsync("profile.rotate", """{ "ProfileUUID": "NO-IMPORTADO" }""");

        Assert.IsType<UnknownAction>(run.Key("mi-perfil", "1,1").OnPress);
        Assert.Contains("no se importó", run.Entry("profile.rotate").Message);
    }

    [Fact]
    public async Task PageChange_OnKey_IsPageNext()
    {
        using var run = await SingleAsync("page.change");

        Assert.IsType<PageNextAction>(run.Key("mi-perfil", "1,1").OnPress);
    }

    [Fact]
    public async Task PageChange_OnKnob_RotatesBothWays()
    {
        using var run = await SingleAsync("page.change", controller: "Knob");

        var knob = run.Load("mi-perfil").Pages[0].Knobs!["1"];
        Assert.IsType<PageNextAction>(knob.OnRotateRight);
        Assert.IsType<PagePreviousAction>(knob.OnRotateLeft);
        Assert.Null(knob.OnPress);
    }

    [Fact]
    public async Task Routine_BecomesSequenceWithDelaysBetweenSteps()
    {
        var steps = $"[ {Sd.Act("system.website", """{ "path": "https://example.org/a" }""")}, {Sd.Act("system.open", """{ "path": "/Applications/Ejemplo.app" }""")}, {Sd.Act("page.change")} ]";
        using var run = await SingleAsync("multiactions.routine", """{ "enablingCycle": false, "MultiActionDelays": [500, 1500, 0] }""".Replace("}", $", \"Actions\": {steps} }}"));

        var seq = Assert.IsType<SequenceAction>(run.Key("mi-perfil", "1,1").OnPress);
        Assert.Collection(seq.Steps!,
            s => Assert.IsType<UrlOpenAction>(s),
            s => Assert.Equal(500, Assert.IsType<DelayAction>(s).Milliseconds),
            s => Assert.IsType<AppOpenAction>(s),
            s => Assert.Equal(1500, Assert.IsType<DelayAction>(s).Milliseconds),
            s => Assert.IsType<PageNextAction>(s));
        Assert.Contains(run.Result.Messages, m => m.Code == "streamdock.delays");
    }

    [Fact]
    public async Task Routine_WithCycleAndUnsupportedStep_WarnsAndKeepsTheStep()
    {
        var steps = $"[ {Sd.Act("touchbar.screen.brightness")}, {Sd.Act("touchbar.mute")} ]";
        using var run = await SingleAsync("multiactions.routine", """{ "enablingCycle": true, "Actions": __ }""".Replace("__", steps));

        var seq = Assert.IsType<SequenceAction>(run.Key("mi-perfil", "1,1").OnPress);
        Assert.IsType<UnknownAction>(seq.Steps![0]);
        Assert.IsType<AudioMuteAction>(seq.Steps[1]);
        Assert.Equal(ActionStatus.ConvertedWithWarning, run.Result.Actions.Single(a => a.SourceType.EndsWith("multiactions.routine")).Status);
        Assert.Contains(run.Result.Actions, a => a.SourceLocation.EndsWith("/Actions[0]") && a.TargetLocation!.EndsWith("/onPress/steps/0"));
    }

    [Fact]
    public async Task Open_AppAndFile_AreDistinguished()
    {
        using var run = await RunAsync(Sd.Actions(
            ("0,1", Sd.Act("system.open", """{ "path": "/Applications/Ejemplo.app" }""")),
            ("0,2", Sd.Act("system.open", """{ "path": "/Users/ficticio/notas.txt" }"""))));

        Assert.IsType<AppOpenAction>(run.Key("mi-perfil", "1,1").OnPress);
        Assert.IsType<FileOpenAction>(run.Key("mi-perfil", "2,1").OnPress);
    }

    private static string Catalog(int count) =>
        "[ " + string.Join(", ", Enumerable.Range(0, count).Select(i => $$"""{ "path": "/Applications/App{{i}}.app", "name": "App {{i}}" }""")) + " ]";

    [Fact]
    public async Task OpenApps_OpensOnlyTheChosenAppOfTheCatalog()
    {
        // Regression: the catalog lists every installed app and appId is the chosen one; it used to open all of them.
        using var run = await SingleAsync("system.openApps", $$"""{ "applications": {{Catalog(50)}}, "appId": 7 }""");

        var action = Assert.IsType<AppOpenAction>(run.Key("mi-perfil", "1,1").OnPress);
        Assert.Equal("/Applications/App7.app", action.Path);
        Assert.Null(action.Toggle);
        Assert.Equal(ActionStatus.Converted, run.Entry("system.openApps").Status);
    }

    [Fact]
    public async Task OpenApps_FirstAndLastIndexesAreValid()
    {
        using var run = await RunAsync(Sd.Actions(
            ("0,1", Sd.Act("system.openApps", $$"""{ "applications": {{Catalog(3)}}, "appId": 0 }""")),
            ("1,1", Sd.Act("system.openApps", $$"""{ "applications": {{Catalog(3)}}, "appId": 2 }"""))));

        Assert.Equal("/Applications/App0.app", Assert.IsType<AppOpenAction>(run.Key("mi-perfil", "1,1").OnPress).Path);
        Assert.Equal("/Applications/App2.app", Assert.IsType<AppOpenAction>(run.Key("mi-perfil", "1,2").OnPress).Path);
    }

    [Theory]
    [InlineData("""{ "applications": [ { "path": "/Applications/Uno.app" } ], "appId": 1 }""")]
    [InlineData("""{ "applications": [ { "path": "/Applications/Uno.app" } ], "appId": -1 }""")]
    [InlineData("""{ "applications": [ { "path": "/Applications/Uno.app" } ] }""")]
    [InlineData("""{ "applications": [], "appId": 0 }""")]
    [InlineData("""{ "applications": [ { "name": "Sin ruta" } ], "appId": 0 }""")]
    public async Task OpenApps_WithoutAValidChoice_IsUnsupported_AndNeverOpensAnything(string settings)
    {
        using var run = await SingleAsync("system.openApps", settings);

        Assert.IsType<UnknownAction>(run.Key("mi-perfil", "1,1").OnPress);
        Assert.Equal(ActionStatus.Unsupported, run.Entry("system.openApps").Status);
    }

    [Fact]
    public async Task Volume_OnKnob_IsPlusMinusTwo()
    {
        using var run = await SingleAsync("system.volume", """{ "actionIdx": 0 }""", controller: "Knob");

        var knob = run.Load("mi-perfil").Pages[0].Knobs!["1"];
        Assert.Equal(2, Assert.IsType<AudioVolumeAction>(knob.OnRotateRight).Step);
        Assert.Equal(-2, Assert.IsType<AudioVolumeAction>(knob.OnRotateLeft).Step);
    }

    [Fact]
    public async Task Volume_OnKey_UsesIndexTableWithWarning()
    {
        using var run = await SingleAsync("system.volume", """{ "actionIdx": 1 }""");

        Assert.Equal(-2, Assert.IsType<AudioVolumeAction>(run.Key("mi-perfil", "1,1").OnPress).Step);
        Assert.Equal(ActionStatus.ConvertedWithWarning, run.Entry("system.volume").Status);
        Assert.Contains("actionIdx", run.Entry("system.volume").Message);
    }

    [Fact]
    public async Task Brightness_OnKey_AndKnob()
    {
        using var key = await SingleAsync("device.brightness", """{ "actionIdx": 0 }""");
        using var knob = await SingleAsync("device.brightness", """{ "actionIdx": 0 }""", controller: "Knob");

        Assert.IsType<DeviceBrightnessAction>(key.Key("mi-perfil", "1,1").OnPress);
        Assert.Equal(ActionStatus.ConvertedWithWarning, key.Entry("device.brightness").Status);
        Assert.IsType<DeviceBrightnessAction>(knob.Load("mi-perfil").Pages[0].Knobs!["1"].OnRotateRight);
    }

    [Fact]
    public async Task Multimedia_KnownIndex_ConvertsAndUnknownIndex_DoesNot()
    {
        using var run = await RunAsync(Sd.Actions(
            ("0,1", Sd.Act("system.multimedia", """{ "actionIdx": 1 }""")),
            ("0,2", Sd.Act("system.multimedia", """{ "actionIdx": 18 }"""))));

        Assert.Equal("next", Assert.IsType<MediaAction>(run.Key("mi-perfil", "1,1").OnPress).Command);
        Assert.IsType<UnknownAction>(run.Key("mi-perfil", "2,1").OnPress);
        Assert.Contains(run.Result.Actions, a => a.Status == ActionStatus.Unsupported && a.Message.Contains("18"));
    }

    [Theory]
    [InlineData("touchbar.volumeup", "audio.volume")]
    [InlineData("touchbar.volumedown", "audio.volume")]
    [InlineData("touchbar.mute", "audio.mute")]
    [InlineData("touchbar.playpause", "media")]
    [InlineData("touchbar.nexttrack", "media")]
    [InlineData("touchbar.previoustrack", "media")]
    public async Task Touchbar_Simple_Actions(string kind, string expectedType)
    {
        using var run = await SingleAsync(kind);

        Assert.Equal(expectedType, run.Key("mi-perfil", "1,1").OnPress!.Type);
    }

    [Fact]
    public async Task Touchbar_VolumeSlider_OnKnob_Rotates()
    {
        using var run = await SingleAsync("touchbar.volume", controller: "Knob");

        Assert.Equal(2, Assert.IsType<AudioVolumeAction>(run.Load("mi-perfil").Pages[0].Knobs!["1"].OnRotateRight).Step);
    }

    [Theory]
    [InlineData("touchbar.screen.brightness")]
    [InlineData("quickcontrol.microphone")]
    public async Task Touchbar_WithoutEquivalent_KeepsOriginalJsonWithoutDeviceIds(string kind)
    {
        using var run = await SingleAsync(kind, """{ "DeviceUUID": "DISPOSITIVO-FICTICIO" }""");

        var unknown = Assert.IsType<UnknownAction>(run.Key("mi-perfil", "1,1").OnPress);
        Assert.Equal($"com.hotspot.streamdock.{kind}", unknown.Type);
        var text = unknown.Raw.GetRawText();
        Assert.Contains("\"original\"", text);
        Assert.DoesNotContain("DISPOSITIVO-FICTICIO", text);
        Assert.Equal(ActionStatus.Unsupported, run.Entry(kind).Status);
    }

    [Theory]
    [InlineData("touchbar.increasescreenbrightness", 12)]
    [InlineData("touchbar.decreasescreenbrightness", -12)]
    public async Task ScreenBrightnessKeys_BecomeScreenBrightnessSteps(string kind, int step)
    {
        using var run = await SingleAsync(kind);

        var action = Assert.IsType<ScreenBrightnessAction>(run.Key("mi-perfil", "1,1").OnPress);
        Assert.Equal(step, action.Step);
        Assert.Equal(ActionStatus.Converted, run.Entry(kind).Status);
    }

    [Fact]
    public async Task PageIndicator_IsIgnoredAndReported()
    {
        using var run = await SingleAsync("page.indicator");

        Assert.Null(run.Load("mi-perfil").Pages[0].Keys);
        Assert.Equal(ActionStatus.Ignored, run.Entry("page.indicator").Status);
    }

    [Fact]
    public async Task Plugin_IsUnsupported_ButKeepsTitleAndIcon()
    {
        using var run = await SingleAsync("time.clock", plugin: true);

        var key = run.Key("mi-perfil", "1,1");
        Assert.IsType<UnknownAction>(key.OnPress);
        Assert.Equal("Título", key.Title);
        Assert.Equal("assets/a.png", key.Icon!.File);
        Assert.Contains("Integración no soportada", run.Entry("time.clock").Message);
    }

    [Fact]
    public async Task Touchbar_Container_FillsZonesInOrder()
    {
        var children = $"[ {Sd.Act("touchbar.mute")}, {Sd.Act("touchbar.playpause")} ]";
        using var run = await RunAsync(Sd.Actions(("touchbar", Sd.Act("touchbar", extra: $", \"Actions\": {children}"))));

        var zones = run.Load("mi-perfil").Pages[0].Strip!.Zones!;
        Assert.IsType<AudioMuteAction>(zones["1"].OnTap);
        Assert.IsType<MediaAction>(zones["2"].OnTap);
        Assert.Contains(run.Result.Messages, m => m.Code == "streamdock.strip");
    }

    // ---------- structure, coordinates and pages ----------

    [Fact]
    public async Task Coordinates_N4Family_KnobsAreRowZero_KeysAreRowsOneAndTwo()
    {
        using var run = await RunAsync(Sd.Actions(
            ("0,1", Sd.Act("page.change", title: "A")),
            ("4,1", Sd.Act("page.change", title: "B")),
            ("0,2", Sd.Act("page.change", title: "C")),
            ("4,2", Sd.Act("page.change", title: "D")),
            ("2,0", Sd.Act("page.change", controller: "", title: "perilla 3"))));

        var page = run.Load("mi-perfil").Pages[0];
        Assert.Equal("A", page.Keys!["1,1"].Title);
        Assert.Equal("B", page.Keys["1,5"].Title);
        Assert.Equal("C", page.Keys["2,1"].Title);
        Assert.Equal("D", page.Keys["2,5"].Title);
        Assert.Equal("perilla 3", page.Knobs!["3"].Title);
    }

    [Fact]
    public async Task Coordinates_OutsideThePanel_AreReportedNotDropped()
    {
        using var run = await RunAsync(Sd.Actions(
            ("0,1", Sd.Act("page.change")),
            ("4,0", Sd.Act("page.change", controller: "Knob")),
            ("7,5", Sd.Act("system.website", """{ "path": "https://example.org" }""")),
            ("0,3", Sd.Act("system.website", """{ "path": "https://example.org" }"""))));

        Assert.Single(run.Load("mi-perfil").Pages[0].Keys!);
        var unmapped = run.Result.Actions.Where(a => a.Status == ActionStatus.Unsupported && a.TargetLocation is null).ToList();
        Assert.Equal(3, unmapped.Count);
        Assert.All(unmapped, a => Assert.Contains("no existe en el panel", a.Message));
        Assert.Contains(unmapped, a => a.SourceLocation.EndsWith("Actions[4,0]"));
        Assert.Contains(unmapped, a => a.SourceLocation.EndsWith("Actions[7,5]"));
    }

    [Fact]
    public async Task OtherDevices_KeepTheOldReading_ColumnRowFromZero_AndKnobsByController()
    {
        using var run = new SdRun();
        Sd.Profile(run.Source, "AA-1", "Otro", Sd.Actions(
            ("0,0", Sd.Act("page.change", title: "A")),
            ("4,1", Sd.Act("page.change", title: "B")),
            ("2,0", Sd.Act("page.change", controller: "Knob", title: "C"))), deviceType: "K1ProUS");

        await run.ImportAsync(options: Others(reflow: false));

        var page = run.Load("otro").Pages[0];
        Assert.Equal("A", page.Keys!["1,1"].Title);
        Assert.Equal("B", page.Keys["2,5"].Title);
        Assert.Equal("C", page.Knobs!["3"].Title);
    }

    [Fact]
    public async Task Pages_FollowTheListOrder_AndMainPageComesFirst()
    {
        using var run = await RunAsync(Sd.Actions(("0,1", Sd.Act("page.change", title: "Principal"))), pages: ["P-DOS.sdProfile", "P-UNO.sdProfile"], setup: (r, dir) =>
        {
            Sd.Page(dir, "P-UNO", Sd.Actions(("0,1", Sd.Act("page.change", title: "Uno"))));
            Sd.Page(dir, "P-DOS", Sd.Actions(("0,1", Sd.Act("page.change", title: "Dos"))));
        });

        var profile = run.Load("mi-perfil");
        Assert.Equal(["principal", "pagina-1", "pagina-2"], profile.Pages.Select(p => p.Id));
        Assert.Equal(["Principal", "Dos", "Uno"], profile.Pages.Select(p => p.Keys!["1,1"].Title));
    }

    [Fact]
    public async Task UnlistedFolders_AreLeftoversOfDeletedPages_AndAreCountedInOneMessage()
    {
        using var run = await RunAsync(Sd.Actions(("0,1", Sd.Act("page.change"))), setup: (r, dir) =>
        {
            Sd.Page(dir, "RESTO-1", Sd.Actions(("0,1", Sd.Act("page.change", title: "Dentro"))));
            Sd.Page(dir, "RESTO-2", Sd.Actions(("0,0", Sd.Act("page.change", controller: "Knob"))));
        });

        var profile = run.Load("mi-perfil");
        Assert.Equal(["principal"], profile.Pages.Select(p => p.Id));
        var message = Assert.Single(run.Result.Messages, m => m.Code == "streamdock.stale-folders");
        Assert.Equal(MessageSeverity.Info, message.Severity);
        Assert.Contains("2 carpeta", message.Text);
    }

    [Fact]
    public async Task ThePageListIncludesTheRootPage_ItIsNotAMissingPage_AndKeepsItsPositionInTheList()
    {
        using var run = new SdRun();
        var dir = Sd.Profile(run.Source, "ZK9X-0001", "Mi Perfil", Sd.Actions(("0,1", Sd.Act("page.change", title: "raiz"))),
            pages: Sd.PageList("ZK9X-0001", "P-EXTRA"));
        Sd.Page(dir, "P-EXTRA", Sd.Actions(("0,1", Sd.Act("page.change", title: "extra"))));

        await run.ImportAsync();

        Assert.True(run.Result.Success);
        Assert.DoesNotContain(run.Result.Messages, m => m.Code == "streamdock.page-missing");
        var profile = run.Load("mi-perfil");
        Assert.Equal(["principal", "pagina-1"], profile.Pages.Select(p => p.Id));
        Assert.Equal(["raiz", "extra"], profile.Pages.Select(p => p.Keys!["1,1"].Title));
    }

    [Fact]
    public async Task ListedPageWithoutFolder_IsWarnedAbout()
    {
        using var run = await RunAsync(Sd.Actions(("0,1", Sd.Act("page.change"))), pages: ["NO-ESTA.sdProfile"]);

        Assert.True(run.Result.Success);
        Assert.Contains(run.Result.Messages, m => m.Code == "streamdock.page-missing");
        Assert.Single(run.Load("mi-perfil").Pages);
    }

    [Fact]
    public async Task ProfilesFolder_ImportsEveryProfile_WithNonHexUuids()
    {
        using var run = new SdRun();
        var profiles = Path.Combine(run.Source, "profiles");
        Sd.Profile(profiles, "QZ-0001", "Uno", Sd.Actions(("0,0", Sd.Act("page.change"))));
        Sd.Profile(profiles, "ZZ-ÚLTIMO", "Dos", Sd.Actions(("0,0", Sd.Act("page.change"))));

        await run.ImportAsync(profiles);

        Assert.Equal(["dos", "uno"], run.Result.Profiles.Select(p => p.Id).Order());
        Assert.Equal(["dos", "uno"], await run.Store.ListProfilesAsync());
    }

    [Fact]
    public async Task ProfileNameCollidingWithExisting_GetsSuffix()
    {
        using var run = new SdRun();
        Sd.Profile(run.Source, "AA-1", "Mi Perfil", Sd.Actions(("0,0", Sd.Act("page.change"))));
        Samples.WriteProfile(run.Target, "mi-perfil");

        await run.ImportAsync();

        Assert.Equal("mi-perfil-2", Assert.Single(run.Result.Profiles).Id);
    }

    [Fact]
    public async Task NoProfilesFound_IsAnError()
    {
        using var run = new SdRun();

        var result = await run.ImportAsync();

        Assert.False(result.Success);
        Assert.Contains(result.Messages, m => m.Code == "streamdock.not-found");
    }

    [Fact]
    public async Task BrokenManifest_SkipsThatProfileOnly()
    {
        using var run = new SdRun();
        var bad = Sd.Profile(run.Source, "AA-MALO", "Malo", Sd.Actions());
        File.WriteAllText(Path.Combine(bad, "manifest.json"), "{ esto no es json");
        Sd.Profile(run.Source, "BB-BUENO", "Bueno", Sd.Actions(("0,0", Sd.Act("page.change"))));

        var result = await run.ImportAsync();

        Assert.False(result.Success);
        Assert.Equal("bueno", Assert.Single(result.Profiles).Id);
    }

    [Fact]
    public async Task AppIdentifier_AsPath_UsesAppNameAndWarns()
    {
        using var run = new SdRun();
        Sd.Profile(run.Source, "AA-1", "Con App", Sd.Actions(("0,0", Sd.Act("page.change"))));
        var manifest = Path.Combine(run.Source, "AA-1.sdProfile", "manifest.json");
        File.WriteAllText(manifest, File.ReadAllText(manifest).Replace("\"AppIdentifier\": \"\"", "\"AppIdentifier\": \"/Applications/Editor Ficticio.app\""));

        await run.ImportAsync();

        Assert.Equal(["Editor Ficticio"], run.Load("con-app").ActivateWhen!.Apps);
        Assert.Contains(run.Result.Messages, m => m.Code == "streamdock.app-identifier");
    }

    // ---------- look and images ----------

    [Fact]
    public async Task TitleAndStyle_AreConverted()
    {
        using var run = await SingleAsync("page.change");

        var key = run.Key("mi-perfil", "1,1");
        Assert.Equal("Título", key.Title);
        Assert.Equal("#ffffff", key.Style!.TitleColor);
        Assert.Equal(12, key.Style.TitleSize);
        Assert.Equal("bottom", key.Style.TitlePosition);
        Assert.True(key.Style.ShowTitle);
    }

    [Fact]
    public async Task Images_AreCopiedToAssets_IncludingGifAndImagesPrefix()
    {
        var gif = new byte[] { 0x47, 0x49, 0x46, 0x38, 9, 9 };
        using var run = await RunAsync(
            Sd.Actions(
                ("0,1", Sd.Act("page.change", image: "Images/anim.gif")),
                ("0,2", Sd.Act("page.change", image: "a.png"))),
            setup: (_, dir) => Sd.Image(dir, "anim.gif", gif));

        Assert.Equal("assets/anim.gif", run.Key("mi-perfil", "1,1").Icon!.File);
        Assert.Equal("assets/a.png", run.Key("mi-perfil", "2,1").Icon!.File);
        Assert.Equal(gif, File.ReadAllBytes(Path.Combine(run.Target, "mi-perfil", "assets", "anim.gif")));
        Assert.DoesNotContain(run.Result.Messages, m => m.Severity == MessageSeverity.Error);
    }

    [Fact]
    public async Task PageImages_AreReadFromThePageFolder()
    {
        using var run = await RunAsync(Sd.Actions(), pages: ["P-1.sdProfile"], setup: (_, dir) =>
        {
            var page = Sd.Page(dir, "P-1", Sd.Actions(("0,1", Sd.Act("page.change", image: "solo-pagina.png"))));
            Sd.Image(page, "solo-pagina.png", [7, 7, 7]);
        });

        Assert.Equal([7, 7, 7], File.ReadAllBytes(Path.Combine(run.Target, "mi-perfil", "assets", "solo-pagina.png")));
    }

    [Fact]
    public async Task MissingImage_ImportsKeyWithoutIcon_AndWarns()
    {
        using var run = await SingleAsync("page.change");
        using var other = await RunAsync(Sd.Actions(("0,1", Sd.Act("page.change", image: "falta.png"))));

        Assert.True(other.Result.Success);
        Assert.Null(other.Key("mi-perfil", "1,1").Icon);
        Assert.Contains(other.Result.Messages, m => m.Code == "streamdock.image-missing" && m.Location!.Contains("Actions[0,1]"));
        Assert.NotNull(run.Key("mi-perfil", "1,1").Icon);
    }

    [Fact]
    public async Task MbgImage_ThatIsNotARealMbg_WarnsAndTheKeyHasNoIcon()
    {
        using var run = await RunAsync(Sd.Actions(("0,1", Sd.Act("page.change", image: "fondo.mbg"))),
            setup: (_, dir) => Sd.Image(dir, "fondo.mbg", [1, 2, 3]));

        Assert.Null(run.Key("mi-perfil", "1,1").Icon);
        var warning = Assert.Single(run.Result.Messages, m => m.Code == "streamdock.mbg");
        Assert.Equal(MessageSeverity.Warning, warning.Severity);
        Assert.False(Directory.EnumerateFiles(run.Target, "*.mbg", SearchOption.AllDirectories).Any());
    }

    [Fact]
    public async Task ImageNameWithTraversal_IsRejected()
    {
        using var run = await RunAsync(Sd.Actions(("0,1", Sd.Act("page.change", image: "../../secreto.png"))));

        Assert.Null(run.Key("mi-perfil", "1,1").Icon);
        Assert.Contains(run.Result.Messages, m => m.Code == "streamdock.image-path");
    }

    [Fact]
    public async Task StripBackgroundFields_AreIgnoredAndReported()
    {
        using var run = await RunAsync(Sd.Actions(("0,0", Sd.Act("page.change"))),
            setup: (_, dir) =>
            {
                var file = Path.Combine(dir, "manifest.json");
                File.WriteAllText(file, File.ReadAllText(file).Replace("\"Actions\"", "\"TopPixMap_0\": \"x\", \"Actions\""));
            });

        Assert.Contains(run.Result.Messages, m => m.Code == "streamdock.strip-background");
    }

    // ---------- guarantees ----------

    [Fact]
    public async Task Import_NeverModifiesTheSource()
    {
        using var run = new SdRun();
        var dir = Sd.Profile(run.Source, "AA-1", "Mi Perfil", Sd.Actions(("0,0", Sd.Act("page.change", image: "a.png"))));
        Sd.Image(dir, "a.png");
        Sd.Page(dir, "SUELTA", Sd.Actions());

        var before = Fingerprint(run.Source);
        await run.ImportAsync();

        Assert.Equal(before, Fingerprint(run.Source));
    }

    [Fact]
    public async Task Import_IgnoresDeviceIdentifiers()
    {
        using var run = await SingleAsync("page.change");

        var json = File.ReadAllText(Path.Combine(run.Target, "mi-perfil", "profile.json"));
        Assert.DoesNotContain("SERIE-0000", json);
        Assert.DoesNotContain("DeviceUUID", json);
        Assert.DoesNotContain("MBox-N4E", json);
    }

    [Fact]
    public async Task ImportedProfiles_PassTheValidator_WithZeroErrors()
    {
        using var run = await RunAsync(Sd.Actions(
            ("0,1", Sd.Act("system.website", """{ "path": "https://example.org" }""")),
            ("0,2", Sd.Act("touchbar.siri")),
            ("2,1", Sd.Act("system.hotkey", $$"""{ "Hotkeys": [ {{Sd.Hotkey(0, ctrl: true)}} ] }""")),
            ("3,0", Sd.Act("page.change", controller: "Knob"))));

        var issues = ProfileValidator.Validate(run.Load("mi-perfil"),
            new ValidationOptions { AssetExists = p => File.Exists(Path.Combine(run.Target, "mi-perfil", p)) });
        Assert.DoesNotContain(issues, i => i.Severity == IssueSeverity.Error);
    }

    [Fact]
    public async Task Report_SummaryCountsByStatus_AndMentionsSensitiveActions()
    {
        using var run = await RunAsync(Sd.Actions(
            ("0,1", Sd.Act("system.website", """{ "path": "https://example.org" }""")),
            ("0,2", Sd.Act("touchbar.screen.brightness")),
            ("2,1", Sd.Act("system.hotkey", $$"""{ "Hotkeys": [ {{Sd.Hotkey(0, cmd: true)}} ] }""")),
            ("3,1", Sd.Act("page.indicator"))));

        var summary = run.Result.ToSummaryText();
        Assert.Equal(1, run.Result.Count(ActionStatus.Unsupported));
        Assert.Equal(1, run.Result.Count(ActionStatus.Ignored));
        Assert.Contains("2 convertidas", summary);
        Assert.Contains("touchbar.screen.brightness", summary);
        Assert.Equal(2, run.Result.SensitiveActionCount); // hotkey + the unknown action
        Assert.Contains("sin aprobar", summary);
        Assert.Contains("->", run.Result.ToDetailedText());
    }

    [Fact]
    public void Slug_StripsAccentsAndSymbols()
    {
        Assert.Equal("musica-y-video", StreamDockImporter.Slug("  Música y Vídeo!! "));
        Assert.Equal("perfil", StreamDockImporter.Slug("???"));
    }

    [Fact]
    public void Mapping_N4Grid_AndFallbackStayInsideThePanel()
    {
        Assert.Equal(new MappedSlot(TargetKind.Knob, "1"), StreamDockMapping.MapN4(0, 0, false));
        Assert.Equal(new MappedSlot(TargetKind.Knob, "4"), StreamDockMapping.MapN4(3, 0, false));
        Assert.Null(StreamDockMapping.MapN4(4, 0, false));
        Assert.Equal(new MappedSlot(TargetKind.Key, "1,1"), StreamDockMapping.MapN4(0, 1, false));
        Assert.Equal(new MappedSlot(TargetKind.Key, "2,5"), StreamDockMapping.MapN4(4, 2, false));
        Assert.Null(StreamDockMapping.MapN4(0, 3, false));
        Assert.Equal(TargetKind.Strip, StreamDockMapping.MapN4(-1, -1, false)!.Value.Kind);
        Assert.Equal(TargetKind.Strip, StreamDockMapping.MapN4(0, 0, isTouchbar: true)!.Value.Kind);

        Assert.Null(StreamDockMapping.Map(StreamDockMapping.Fallback, "Keypad", 5, 0, false));
        Assert.Equal(new MappedSlot(TargetKind.Key, "2,5"), StreamDockMapping.Map(StreamDockMapping.Fallback, "", 4, 1, false));
        Assert.Equal(TargetKind.Strip, StreamDockMapping.Map(StreamDockMapping.Fallback, "", -1, -1, false)!.Value.Kind);
    }

    private static string Fingerprint(string root) =>
        string.Join("|", Directory.EnumerateFileSystemEntries(root, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal)
            .Select(p => File.Exists(p) ? $"{p}:{Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(p)))}" : p));

    [Fact]
    public async Task UnknownActionJson_RoundTripsThroughTheStore()
    {
        using var run = await SingleAsync("touchbar.screen.brightness");

        var text = File.ReadAllText(Path.Combine(run.Target, "mi-perfil", "profile.json"));
        using var doc = JsonDocument.Parse(text);
        var press = doc.RootElement.GetProperty("pages")[0].GetProperty("keys").GetProperty("1,1").GetProperty("onPress");
        Assert.Equal("streamdock", press.GetProperty("source").GetString());
    }
}
