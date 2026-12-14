using ReN4.Core.Actions;
using ReN4.Core.Model;
using ReN4.Interchange.StreamDock;

namespace ReN4.Interchange.Tests;

/// <summary>What the real folder showed: empty settings, the connected device, Spanish titles, copied folders.</summary>
public sealed class StreamDockFidelityTests
{
    private static StreamDockImportOptions NoApp() => SdRun.Hermetic();

    private static void Config(SdRun run, string content)
    {
        Directory.CreateDirectory(Path.Combine(run.Data, "config"));
        File.WriteAllText(Path.Combine(run.Data, "config", "StreamDockConfig.plist"), content);
    }

    // ---------------- profile.rotate with an empty ProfileUUID ----------------

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task ProfileRotate_WithAnEmptyProfileUuid_IsTheNextProfile_OnAKey(string uuid)
    {
        using var run = new SdRun();
        Sd.Profile(run.Source, "N4E-0001", "Mi N4E", Sd.Actions(("0,1", Sd.Act("profile.rotate", $$"""{ "ProfileUUID": "{{uuid}}" }"""))));

        await run.ImportAsync();

        Assert.IsType<ProfileNextAction>(run.Key("mi-n4e", "1,1").OnPress);
        Assert.Equal(ActionStatus.Converted, run.Entry("profile.rotate").Status);
        Assert.Equal(0, run.Result.Actions.Count(a => a.Status == ActionStatus.Unsupported));
    }

    [Fact]
    public async Task ProfileRotate_WithAnEmptyProfileUuid_OnAKnob_TurnsToThePreviousAndNextProfile()
    {
        using var run = new SdRun();
        Sd.Profile(run.Source, "N4E-0001", "Mi N4E", Sd.Actions(("0,0", Sd.Act("profile.rotate", """{ "ProfileUUID": "" }""", controller: "Knob"))));

        await run.ImportAsync();

        var knob = run.Load("mi-n4e").Pages[0].Knobs!["1"];
        Assert.IsType<ProfilePreviousAction>(knob.OnRotateLeft);
        Assert.IsType<ProfileNextAction>(knob.OnRotateRight);
        Assert.Equal(0, run.Result.Actions.Count(a => a.Status == ActionStatus.Unsupported));
    }

    [Fact]
    public async Task ProfileRotate_WithATargetThatWasNotImported_StillCannotBeConverted()
    {
        using var run = new SdRun();
        Sd.Profile(run.Source, "N4E-0001", "Mi N4E", Sd.Actions(("0,1", Sd.Act("profile.rotate", """{ "ProfileUUID": "OTRO-9.sdProfile" }"""))));

        await run.ImportAsync();

        Assert.Equal(ActionStatus.Unsupported, run.Entry("profile.rotate").Status);
    }

    // ---------------- which profiles are for the connected device ----------------

    private const string N4eConfig = """
        [MBox-N4E%20SERIE-0000DeviceConfig]
        DeviceUUID=MBox-N4E
        sdProfileName=N4E-0001.sdProfile
        """;

    private static void ThreeDevices(SdRun run)
    {
        Sd.Profile(run.Source, "N4E-0001", "Mío", Sd.Actions(("0,1", Sd.Act("page.change"))));
        Sd.Profile(run.Source, "SUB-0001", "Con tipo N4", Sd.Actions(("0,1", Sd.Act("page.change"))), deviceType: "MBox-N4");
        Sd.Profile(run.Source, "PRO-0001", "De fábrica Pro", Sd.Actions(("0,1", Sd.Act("page.change"))), deviceType: "N4Pro");
        Sd.Profile(run.Source, "K1-0001", "De fábrica K1", Sd.Actions(("0,0", Sd.Act("page.change"))), deviceType: "K1ProUS");
    }

    [Fact]
    public async Task ByDefault_OnlyTheProfilesOfTheConnectedDeviceAreImported_AndAnMBoxN4CountsAsAnN4E()
    {
        using var run = new SdRun(dataLayout: true);
        ThreeDevices(run);
        Config(run, N4eConfig);

        var result = await run.ImportAsync();

        Assert.Equal(["con-tipo-n4", "mio"], result.Profiles.Select(p => p.Id).Order(StringComparer.Ordinal));
        var omitted = Assert.Single(result.Messages, m => m.Code == "streamdock.omitted");
        Assert.Contains("2 perfiles de otros equipos", omitted.Text);
        Assert.Contains("N4 Pro: 1", omitted.Text);
        Assert.Contains("K1 Pro: 1", omitted.Text);
        Assert.Contains("misma rejilla", omitted.Text);
    }

    [Fact]
    public async Task Analyze_MarksAsConnectedOnlyTheTypesTheConfigListsOrTheirAlias()
    {
        using var run = new SdRun(dataLayout: true);
        ThreeDevices(run);
        Config(run, N4eConfig);

        var analysis = await StreamDockImporter.AnalyzeAsync(run.Source, NoApp());

        Assert.Equal(["Con tipo N4", "Mío"], analysis.Candidates.Where(c => c.Connected).Select(c => c.Name).Order(StringComparer.CurrentCulture));
        var pro = analysis.Candidates.Single(c => c.SourceId == "PRO-0001");
        Assert.False(pro.Connected);
        Assert.True(pro.IsN4Family);     // compatible: same grid
        Assert.False(analysis.Candidates.Single(c => c.SourceId == "K1-0001").IsN4Family);
        Assert.All(analysis.Candidates.Take(2), c => Assert.True(c.Connected));   // the connected ones go first
    }

    [Fact]
    public async Task AnN4ProTheUserConnected_IsImportedByDefault()
    {
        using var run = new SdRun(dataLayout: true);
        ThreeDevices(run);
        Config(run, N4eConfig + "\n[N4Pro%20SERIE-0007DeviceConfig]\nDeviceUUID=N4Pro\n");

        var result = await run.ImportAsync();

        Assert.Contains("de-fabrica-pro", result.Profiles.Select(p => p.Id));
        Assert.DoesNotContain("de-fabrica-k1", result.Profiles.Select(p => p.Id));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("esto no se entiende\n[[[\n=== ")]
    [InlineData("[Seccion]\nDeviceUUID=K1ProUS\n")]   // not a DeviceConfig section
    public async Task WithoutAReadableConfig_TheN4EAndN4AreAssumed(string? content)
    {
        using var run = new SdRun(dataLayout: true);
        ThreeDevices(run);
        if (content is not null) Config(run, content);

        var result = await run.ImportAsync();

        Assert.Equal(["con-tipo-n4", "mio"], result.Profiles.Select(p => p.Id).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task AnN4ProChosenByHand_IsImportedWithTheN4Grid_WithoutReflow()
    {
        using var run = new SdRun(dataLayout: true);
        Sd.Profile(run.Source, "N4E-0001", "Mío", Sd.Actions());
        Sd.Profile(run.Source, "PRO-0001", "Pro", Sd.Actions(
            ("0,0", Sd.Act("page.change", controller: "", title: "perilla")),
            ("4,2", Sd.Act("page.change", title: "abajo"))), deviceType: "N4Pro");
        Config(run, N4eConfig);

        var result = await run.ImportAsync(options: new StreamDockImportOptions { SourceIds = ["PRO-0001"] });

        var page = run.Load("pro").Pages.Single();
        Assert.Equal("perilla", page.Knobs!["1"].Title);
        Assert.Equal("abajo", page.Keys!["2,5"].Title);
        Assert.DoesNotContain(result.Messages, m => m.Code == "streamdock.reflow");
        Assert.DoesNotContain(result.Messages, m => m.Code == "streamdock.omitted" && m.Text.Contains("Pro"));
    }

    [Fact]
    public async Task All_IncludesEveryDevice()
    {
        using var run = new SdRun(dataLayout: true);
        ThreeDevices(run);
        Config(run, N4eConfig);

        var result = await run.ImportAsync(options: new StreamDockImportOptions { IncludeOtherDevices = true });

        Assert.Equal(4, result.Profiles.Count);
        Assert.DoesNotContain(result.Messages, m => m.Code == "streamdock.omitted");
    }

    // ---------------- Spanish fallback titles ----------------

    private static async Task<SdRun> WithPlugin(string pluginActions, string? spanish, string actions, params (string Relative, byte[] Bytes)[] files)
    {
        var run = new SdRun();
        var app = new TempDir();
        var plugin = SdPlugins.Create(app.Path, "com.hotspot.streamdock.touchbar", pluginActions, files);
        if (spanish is not null) File.WriteAllText(Path.Combine(plugin, "es.json"), spanish);
        Sd.Profile(run.Source, "N4E-0001", "Mi N4E", actions);
        await run.ImportAsync(options: new StreamDockImportOptions { AppResourcesPath = app.Path });
        app.Dispose();
        return run;
    }

    [Fact]
    public async Task WithoutImageOrTitle_TheKeyIsCalledWhatEsJsonSays()
    {
        using var run = await WithPlugin(
            $"[ {SdPlugins.Named("touchbar.siri", "Siri (inglés)")} ]",
            """{ "com.hotspot.streamdock.touchbar.siri": { "Name": "Siri en español" } }""",
            Sd.Actions(("0,1", Sd.Act("touchbar.siri", image: null, title: ""))));

        Assert.Equal("Siri en español", run.Key("mi-n4e", "1,1").Title);
    }

    [Fact]
    public async Task WithoutEsJson_TheNameInThePluginManifestIsUsed_BeforeTheOneOfTheAction()
    {
        using var run = await WithPlugin(
            $"[ {SdPlugins.Named("touchbar.siri", "Nombre del manifiesto")} ]",
            null,
            Sd.Actions(("0,1", Sd.Act("touchbar.siri", image: null, title: ""))));

        Assert.Equal("Nombre del manifiesto", run.Key("mi-n4e", "1,1").Title);
    }

    [Fact]
    public async Task WithoutPlugins_TheNameOfTheActionIsTheLastResort()
    {
        using var run = new SdRun();
        Sd.Profile(run.Source, "N4E-0001", "Mi N4E", Sd.Actions(("0,1", Sd.Act("touchbar.siri", image: null, title: ""))));

        await run.ImportAsync();

        Assert.Equal("Accion", run.Key("mi-n4e", "1,1").Title);
    }

    [Fact]
    public async Task AKnobWithoutImageOrTitle_GetsTheSameFallbackTitle()
    {
        using var run = await WithPlugin(
            $"[ {SdPlugins.Named("touchbar.volume", "Volumen (inglés)")} ]",
            """{ "com.hotspot.streamdock.touchbar.volume": { "Name": "Volumen" } }""",
            Sd.Actions(("0,0", Sd.Act("touchbar.volume", controller: "Knob", image: null, title: ""))));

        Assert.Equal("Volumen", run.Load("mi-n4e").Pages[0].Knobs!["1"].Title);
    }

    [Fact]
    public async Task AKnobThatHasAnIcon_OrATitle_KeepsThemAndGetsNoFallback()
    {
        using var run = new SdRun();
        var dir = Sd.Profile(run.Source, "N4E-0001", "Mi N4E", Sd.Actions(
            ("0,0", Sd.Act("touchbar.volume", controller: "Knob", image: "a.png", title: "")),
            ("1,0", Sd.Act("touchbar.volume", controller: "Knob", image: null, title: "Mío"))));
        Sd.Image(dir, "a.png");

        await run.ImportAsync();

        var knobs = run.Load("mi-n4e").Pages[0].Knobs!;
        Assert.NotNull(knobs["1"].Icon);
        Assert.Null(knobs["1"].Title);
        Assert.Equal("Mío", knobs["2"].Title);
    }

    [Fact]
    public async Task OpenApps_WithoutImage_IsCalledByTheNameOfTheChosenApp()
    {
        using var run = new SdRun();
        Sd.Profile(run.Source, "N4E-0001", "Mi N4E", Sd.Actions(("0,1", Sd.Act("system.openApps",
            """{ "appId": 1, "applications": [ { "path": "/Applications/Cero.app", "name": "Cero" }, { "path": "/Applications/Uno.app", "name": "Uno" } ] }""",
            image: null, title: ""))));

        await run.ImportAsync();

        var key = run.Key("mi-n4e", "1,1");
        Assert.Equal("Uno", key.Title);
        Assert.Equal("/Applications/Uno.app", Assert.IsType<AppOpenAction>(key.OnPress).Path);
    }

    // ---------------- absolute paths from another copy of the folder ----------------

    [Fact]
    public async Task AnAbsolutePathFromAnotherCopy_IsLookedUpInsideTheDataFolder_ByWhatFollowsTheHotSpotSegment()
    {
        using var run = new SdRun(dataLayout: true);
        var images = Directory.CreateDirectory(Path.Combine(run.Data, "images", "appsImage")).FullName;
        File.WriteAllBytes(Path.Combine(images, "x.jpg"), [0xFF, 0xD8, 0xFF, 5]);
        Sd.Profile(run.Source, "N4E-0001", "Mi N4E", Sd.Actions(
            ("0,1", Sd.Act("page.change", image: "/Users/otra-persona/Library/Application Support/HotSpot/StreamDock/images/appsImage/x.jpg")),
            ("1,1", Sd.Act("page.change", image: "/Users/otra-persona/Library/Application Support/HotSpot/StreamDock/images/appsImage/falta.jpg"))));

        var result = await run.ImportAsync();

        var key = run.Key("mi-n4e", "1,1");
        Assert.Equal([0xFF, 0xD8, 0xFF, 5], File.ReadAllBytes(Path.Combine(run.Target, "mi-n4e", key.Icon!.File!)));
        Assert.Equal(1, result.Messages.Count(m => m.Code == "streamdock.image-missing"));   // a missing one is just missing
        Assert.DoesNotContain(result.Messages, m => m.Code == "streamdock.image-path");
    }

    [Fact]
    public async Task AnAbsolutePathFromAnotherCopy_FollowsTheSameLinkAndFileRules()
    {
        using var run = new SdRun(dataLayout: true);
        using var outside = new TempDir();
        File.WriteAllBytes(outside.Combine("secreto.jpg"), [0xFF, 0xD8, 0xFF, 5]);
        Directory.CreateSymbolicLink(Path.Combine(run.Data, "images"), outside.Path);
        File.WriteAllBytes(Path.Combine(run.Data, "vacia.jpg"), []);
        Sd.Profile(run.Source, "N4E-0001", "Mi N4E", Sd.Actions(
            ("0,1", Sd.Act("page.change", image: "/Users/otra-persona/Library/Application Support/HotSpot/StreamDock/images/secreto.jpg")),
            ("1,1", Sd.Act("page.change", image: "/Users/otra-persona/Library/Application Support/HotSpot/StreamDock/vacia.jpg"))));

        var result = await run.ImportAsync();

        Assert.Null(run.Key("mi-n4e", "1,1").Icon);
        Assert.Null(run.Key("mi-n4e", "1,2").Icon);
        Assert.Equal(2, result.Messages.Count(m => m.Code == "streamdock.image-rejected"));
    }

    [Fact]
    public async Task AnAbsolutePathWithTheMarkerButEscaping_IsStillRejected()
    {
        using var run = new SdRun(dataLayout: true);
        Sd.Profile(run.Source, "N4E-0001", "Mi N4E", Sd.Actions(
            ("0,1", Sd.Act("page.change", image: "/x/HotSpot/StreamDock/../../etc/passwd.png")),
            ("1,1", Sd.Act("page.change", image: "/x/HotSpot/StreamDock/"))));

        var result = await run.ImportAsync();

        Assert.Null(run.Key("mi-n4e", "1,1").Icon);
        Assert.Contains(result.Messages, m => m.Code == "streamdock.image-path");
    }

    // ---------------- the touchbar container ----------------

    [Fact]
    public async Task ATouchbarContainerWithoutChildren_IsIgnored_NotUnsupported()
    {
        using var run = new SdRun();
        Sd.Profile(run.Source, "N4E-0001", "Mi N4E", Sd.Actions(("touchbar", Sd.Act("touchbar", extra: """, "Actions": []""", image: null, title: ""))),
            deviceType: "N4Pro");

        await run.ImportAsync(options: new StreamDockImportOptions { SourceIds = ["N4E-0001"] });

        var entry = run.Entry("touchbar");
        Assert.Equal(ActionStatus.Ignored, entry.Status);
        Assert.Contains("sin acciones", entry.Message);
        Assert.Equal(0, run.Result.Actions.Count(a => a.Status == ActionStatus.Unsupported));
    }
}
