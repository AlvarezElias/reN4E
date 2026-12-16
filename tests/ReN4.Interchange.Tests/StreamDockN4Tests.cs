using System.Security.Cryptography;
using System.Text.Json.Nodes;
using ReN4.Core.Actions;
using ReN4.Core.Model;
using ReN4.Interchange.StreamDock;

namespace ReN4.Interchange.Tests;

/// <summary>
/// The StreamDock 2 import (T23): N4E family filter, analysis, images from plugins and .mbg, macOS system actions,
/// knobs, replace. Every folder is a temporary one; nothing reads /Applications or the real StreamDock data.
/// </summary>
public sealed class StreamDockN4Tests
{
    private const string Web = """{ "path": "https://example.org" }""";

    private static string Fingerprint(string root) =>
        string.Join("|", Directory.EnumerateFileSystemEntries(root, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal)
            .Select(p => File.Exists(p) ? $"{p}:{Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(p)))}" : p));

    private static string Path(SdRun run, string profile, string relative) => System.IO.Path.Combine(run.Target, profile, relative);

    // ================= the N4E fixture of the acceptance criteria =================

    [Fact]
    public async Task N4eFixture_HasFourKnobsWithIcon_TenKeysOnOnePage_AndTheExtraPage_WithoutFalseWarnings()
    {
        using var run = new SdRun();
        var gif = Mbg.Gif();
        var knobs = Enumerable.Range(0, 4).Select(x => ($"{x},0", Sd.Act("page.change", controller: "", image: $"perilla{x}.mbg", title: $"P{x}")));
        var keys = Enumerable.Range(1, 2).SelectMany(y => Enumerable.Range(0, 5).Select(x => ($"{x},{y}", Sd.Act("system.website", Web, title: $"T{x}-{y}"))));
        var dir = Sd.Profile(run.Source, "ROOT-0001", "Mi N4E", Sd.Actions([.. knobs, .. keys]), pages: Sd.PageList("ROOT-0001", "EXTRA-0001"));
        for (var x = 0; x < 4; x++) Sd.Image(dir, $"perilla{x}.mbg", Mbg.Encode(gif));
        Sd.Image(dir, "a.png");
        Sd.Page(dir, "EXTRA-0001", Sd.Actions(("0,1", Sd.Act("system.website", Web, title: "extra"))));
        Sd.Page(dir, "SUELTA-0001", Sd.Actions(("0,1", Sd.Act("page.change"))));
        Sd.Page(dir, "SUELTA-0002", Sd.Actions(("0,0", Sd.Act("page.change", controller: "Knob"))));

        await run.ImportAsync();

        Assert.True(run.Result.Success, run.Result.ToDetailedText());
        var profile = run.Load("mi-n4e");
        Assert.Equal(["principal", "pagina-1"], profile.Pages.Select(p => p.Id));
        Assert.Equal(4, profile.Pages[0].Knobs!.Count);
        Assert.All(profile.Pages[0].Knobs!.Values, k =>
        {
            Assert.EndsWith(".gif", k.Icon!.File);
            Assert.Equal(gif, File.ReadAllBytes(Path(run, "mi-n4e", k.Icon.File!)));
        });
        Assert.Equal(10, profile.Pages[0].Keys!.Count);
        Assert.Single(profile.Pages[1].Keys!);
        Assert.DoesNotContain(run.Result.Messages, m => m.Code is "streamdock.reflow" or "streamdock.page-missing" or "streamdock.folder-page");
        Assert.Equal(0, run.Result.Count(ActionStatus.Unsupported));
        Assert.Contains(run.Result.Messages, m => m.Code == "streamdock.stale-folders" && m.Text.Contains("2 carpeta"));
    }

    // ================= which profiles are imported =================

    private static SdRun Folder()
    {
        var run = new SdRun();
        Sd.Profile(run.Source, "N4E-0001", "Mi N4E", Sd.Actions(("0,1", Sd.Act("page.change"))));
        Sd.Profile(run.Source, "N4-0002", "Mi N4", Sd.Actions(("0,1", Sd.Act("page.change"))), deviceType: "MBox-N4 ");
        Sd.Profile(run.Source, "K1-0001", "Favoritos K1", Sd.Actions(("0,1", Sd.Act("page.change"))), deviceType: "K1ProUS");
        Sd.Profile(run.Source, "K1-0002", "Panel K1", Sd.Actions(("0,1", Sd.Act("page.change"))), deviceType: "K1ProUS ");
        Sd.Profile(run.Source, "XL-0001", "Panel XL", Sd.Actions(("0,1", Sd.Act("page.change"))), deviceType: "XL");
        return run;
    }

    [Fact]
    public async Task ByDefault_OnlyTheN4Family_IsImported_AndTheOthersAreOmittedInOneMessageGroupedByDevice()
    {
        using var run = Folder();

        await run.ImportAsync();

        Assert.Equal(["mi-n4", "mi-n4e"], run.Result.Profiles.Select(p => p.Id).Order());
        var omitted = Assert.Single(run.Result.Messages, m => m.Code == "streamdock.omitted");
        Assert.Equal(MessageSeverity.Info, omitted.Severity);
        Assert.Equal("Se omitieron 3 perfiles de otros equipos (K1 Pro: 2, XL: 1).", omitted.Text);
        Assert.DoesNotContain(run.Result.Actions, a => a.SourceLocation.Contains("K1-0001"));
    }

    [Fact]
    public async Task WithTheList_ExactlyThoseProfilesAreImported_EvenFromOtherDevices()
    {
        using var run = Folder();

        await run.ImportAsync(options: new StreamDockImportOptions { SourceIds = ["K1-0001", "N4E-0001.sdProfile"] });

        Assert.Equal(["favoritos-k1", "mi-n4e"], run.Result.Profiles.Select(p => p.Id).Order());
        var omitted = Assert.Single(run.Result.Messages, m => m.Code == "streamdock.omitted");
        Assert.Contains("3 perfiles que no se eligieron", omitted.Text);
    }

    [Fact]
    public async Task IncludeOtherDevices_ImportsEverything()
    {
        using var run = Folder();

        await run.ImportAsync(options: Others());

        Assert.Equal(5, run.Result.Profiles.Count);
        Assert.DoesNotContain(run.Result.Messages, m => m.Code == "streamdock.omitted");
    }

    private static StreamDockImportOptions Others() => new() { IncludeOtherDevices = true };

    [Fact]
    public async Task AnId_ThatIsNotInTheFolder_IsWarnedAbout()
    {
        using var run = Folder();

        await run.ImportAsync(options: new StreamDockImportOptions { SourceIds = ["N4E-0001", "NO-EXISTE"] });

        Assert.Single(run.Result.Profiles);
        Assert.Contains(run.Result.Messages, m => m.Code == "streamdock.unknown-source" && m.Text.Contains("NO-EXISTE"));
    }

    [Fact]
    public async Task ProfilesWithoutDeviceType_AreTreatedAsAnotherDevice()
    {
        using var run = new SdRun();
        var dir = Sd.Profile(run.Source, "SIN-TIPO", "Sin tipo", Sd.Actions(("0,1", Sd.Act("page.change"))));
        File.WriteAllText(System.IO.Path.Combine(dir, "manifest.json"),
            File.ReadAllText(System.IO.Path.Combine(dir, "manifest.json")).Replace("\"DeviceUUID\": \"MBox-N4E\",", ""));

        await run.ImportAsync();

        Assert.Empty(run.Result.Profiles);
        Assert.Contains(run.Result.Messages, m => m.Code == "streamdock.omitted" && m.Text.Contains("Equipo sin tipo: 1"));
    }

    [Fact]
    public async Task WhenNothingIsSelected_NothingIsWritten_AndTheUserIsTold()
    {
        using var run = new SdRun();
        Sd.Profile(run.Source, "K1-0001", "Solo K1", Sd.Actions(), deviceType: "K1ProUS");

        await run.ImportAsync();

        Assert.True(run.Result.Success);
        Assert.Empty(run.Result.Profiles);
        Assert.Contains(run.Result.Messages, m => m.Code == "streamdock.nothing-selected");
        Assert.Empty(await run.Store.ListProfilesAsync());
    }

    [Fact]
    public async Task ReferencesToProfilesThatWereNotImported_AreReported()
    {
        using var run = new SdRun();
        Sd.Profile(run.Source, "N4E-0001", "Mi N4E", Sd.Actions(("0,1", Sd.Act("profile.rotate", """{ "ProfileUUID": "K1-0001" }"""))));
        Sd.Profile(run.Source, "K1-0001", "Panel K1", Sd.Actions(), deviceType: "K1ProUS");

        await run.ImportAsync();

        Assert.IsType<UnknownAction>(run.Key("mi-n4e", "1,1").OnPress);
        Assert.Contains("no se importó", run.Entry("profile.rotate").Message);
    }

    // ================= analysis =================

    private static SdRun DataFolder() => new(dataLayout: true);

    private static StreamDockImportOptions NoApp() => SdRun.Hermetic();

    [Fact]
    public async Task Analyze_DescribesEachProfile_AndPutsTheN4FamilyFirst()
    {
        using var run = DataFolder();
        var dir = Sd.Profile(run.Source, "N4E-0001", "Mi N4E", Sd.Actions(
            ("0,0", Sd.Act("page.change", controller: "")),
            ("1,0", Sd.Act("page.change", controller: "")),
            ("0,1", Sd.Act("system.website", Web)),
            ("1,1", Sd.Act("system.website", Web)),
            ("2,2", Sd.Act("system.website", Web)),
            ("3,2", Sd.Act("page.indicator"))), pages: Sd.PageList("N4E-0001", "P-2"));
        Sd.Page(dir, "P-2", Sd.Actions(("0,1", Sd.Act("system.website", Web))));
        File.WriteAllText(System.IO.Path.Combine(dir, "manifest.json"),
            File.ReadAllText(System.IO.Path.Combine(dir, "manifest.json")).Replace("\"AppIdentifier\": \"\"", "\"AppIdentifier\": \"/Applications/Editor Ficticio.app\""));
        Sd.Profile(run.Source, "K1-0001", "Favoritos", Sd.Actions(("0,0", Sd.Act("system.website", Web))), deviceType: "K1ProUS ");

        var analysis = await StreamDockImporter.AnalyzeAsync(run.Source, NoApp());

        Assert.True(analysis.Success);
        Assert.Equal(["N4E-0001", "K1-0001"], analysis.Candidates.Select(c => c.SourceId));
        var n4e = analysis.Candidates[0];
        Assert.Equal("Mi N4E", n4e.Name);
        Assert.Equal("MBox-N4E", n4e.DeviceType);
        Assert.True(n4e.IsN4Family);
        Assert.Equal(2, n4e.Pages);
        Assert.Equal(4, n4e.Keys);   // 3 on the root page (the indicator does not count) + 1 on the extra page
        Assert.Equal(2, n4e.Knobs);
        Assert.Equal(["Editor Ficticio"], n4e.Apps);
        var k1 = analysis.Candidates[1];
        Assert.Equal("K1ProUS", k1.DeviceType);     // trimmed
        Assert.Equal("K1 Pro", k1.DeviceName);
        Assert.False(k1.IsN4Family);
        Assert.Equal(1, k1.Keys);
    }

    [Fact]
    public async Task Analyze_MarksTheProfileStreamDockAssignedToTheN4E_FromTheConfigFile()
    {
        using var run = DataFolder();
        Sd.Profile(run.Source, "N4E-0001", "Uno", Sd.Actions());
        Sd.Profile(run.Source, "N4E-0002", "Asignado", Sd.Actions());
        Sd.Profile(run.Source, "K1-0001", "De otro", Sd.Actions(), deviceType: "K1ProUS");
        Directory.CreateDirectory(System.IO.Path.Combine(run.Data, "config"));
        File.WriteAllText(System.IO.Path.Combine(run.Data, "config", "StreamDockConfig.plist"), """
            [MBox-N4E%20SERIE-0000DeviceConfig]
            DeviceUUID=MBox-N4E
            sdProfileName=N4E-0002.sdProfile
            sdProfilePath=/ruta/ficticia/N4E-0002.sdProfile
            [K1ProUS%20SERIE-0001DeviceConfig]
            DeviceUUID=K1ProUS
            sdProfileName=K1-0001.sdProfile
            """);

        var analysis = await StreamDockImporter.AnalyzeAsync(run.Source, NoApp());

        Assert.Equal(["Asignado"], analysis.Candidates.Where(c => c.AssignedToN4E).Select(c => c.Name));
        Assert.Equal("N4E-0002", analysis.Candidates[0].SourceId);   // the assigned one goes first
        Assert.False(analysis.Candidates.Single(c => c.SourceId == "K1-0001").AssignedToN4E);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("esto no se entiende\n[[[\n=== \x00 ")]
    [InlineData("[Seccion]\nDeviceUUID=MBox-N4E\n")]
    public async Task Analyze_ASettingsFileThatIsMissingOrNotUnderstood_IsNotAnError(string? content)
    {
        using var run = DataFolder();
        Sd.Profile(run.Source, "N4E-0001", "Uno", Sd.Actions());
        if (content is not null)
        {
            Directory.CreateDirectory(System.IO.Path.Combine(run.Data, "config"));
            File.WriteAllText(System.IO.Path.Combine(run.Data, "config", "StreamDockConfig.plist"), content);
        }

        var analysis = await StreamDockImporter.AnalyzeAsync(run.Source, NoApp());

        Assert.True(analysis.Success);
        Assert.DoesNotContain(analysis.Messages, m => m.Severity == MessageSeverity.Error);
        Assert.All(analysis.Candidates, c => Assert.False(c.AssignedToN4E));
    }

    [Fact]
    public async Task Analyze_WritesNothing_AndNeverModifiesTheSource()
    {
        using var run = DataFolder();
        var dir = Sd.Profile(run.Source, "N4E-0001", "Uno", Sd.Actions(("0,1", Sd.Act("page.change", image: "a.png"))));
        Sd.Image(dir, "a.png");
        var before = Fingerprint(run.Data);

        await StreamDockImporter.AnalyzeAsync(run.Source, NoApp());

        Assert.Equal(before, Fingerprint(run.Data));
        Assert.Empty(Directory.GetFileSystemEntries(run.Target));
    }

    [Fact]
    public async Task Analyze_OfAFolderWithoutProfiles_FailsWithAClearMessage()
    {
        using var run = new SdRun();

        var analysis = await StreamDockImporter.AnalyzeAsync(run.Source, NoApp());

        Assert.False(analysis.Success);
        Assert.Empty(analysis.Candidates);
        Assert.Contains(analysis.Messages, m => m.Code == "streamdock.not-found");
    }

    [Fact]
    public async Task Analyze_DoesNotListTheSerialNumber()
    {
        using var run = new SdRun();
        Sd.Profile(run.Source, "N4E-0001", "Uno", Sd.Actions());

        var analysis = await StreamDockImporter.AnalyzeAsync(run.Source, NoApp());

        Assert.DoesNotContain("SERIE-0000", string.Join("|", analysis.Candidates.Select(c => $"{c.SourceId}{c.Name}{c.DeviceType}{c.DeviceName}")));
    }

    // ================= images: plugins, defaults, security =================

    private static async Task<(SdRun Run, TempDir App)> WithPluginAsync(string actions, string actionsJson, params (string Relative, byte[] Bytes)[] files)
    {
        var run = new SdRun();
        var app = new TempDir();
        SdPlugins.Create(app.Path, "com.hotspot.streamdock.touchbar", actionsJson, files);
        Sd.Profile(run.Source, "N4E-0001", "Mi N4E", actions);
        await run.ImportAsync(options: new StreamDockImportOptions { AppResourcesPath = app.Path });
        return (run, app);
    }

    private static readonly byte[] SiriJpg = [0xFF, 0xD8, 0xFF, 9, 9, 9];

    [Fact]
    public async Task PluginImage_WithoutExtension_IsFoundInThePluginFolder_AndCopiedToAssets()
    {
        var (run, app) = await WithPluginAsync(
            Sd.Actions(("0,1", Sd.Act("touchbar.siri", image: "Images/siri/action"))),
            $"[ {SdPlugins.Action("touchbar.siri", "Images/siri/default")} ]",
            ("Images/siri/action.jpg", SiriJpg));
        using (run) using (app)
        {
            var key = run.Key("mi-n4e", "1,1");
            Assert.NotNull(key.Icon);
            Assert.Equal(SiriJpg, File.ReadAllBytes(Path(run, "mi-n4e", key.Icon.File!)));
            Assert.DoesNotContain(run.Result.Messages, m => m.Code.StartsWith("streamdock.image", StringComparison.Ordinal));
            Assert.Equal("/System/Applications/Siri.app", Assert.IsType<AppOpenAction>(key.OnPress).Path);
        }
    }

    [Fact]
    public async Task PluginImage_IsMatchedIgnoringCase_AndPngWinsOverJpg()
    {
        var (run, app) = await WithPluginAsync(
            Sd.Actions(("0,1", Sd.Act("touchbar.siri", image: "images/SIRI/Action"))),
            $"[ {SdPlugins.Action("touchbar.siri")} ]",
            ("Images/siri/action.JPG", SiriJpg),
            ("Images/siri/ACTION.png", Samples.Png));
        using (run) using (app)
        {
            Assert.Equal(Samples.Png, File.ReadAllBytes(Path(run, "mi-n4e", run.Key("mi-n4e", "1,1").Icon!.File!)));
        }
    }

    [Fact]
    public async Task PluginImage_WithAnExtensionAndANestedPath_IsRelativeToThePlugin_WithoutFalseWarnings()
    {
        // "static/img/default.jpg" used to be reported as a path that is not allowed.
        var (run, app) = await WithPluginAsync(
            Sd.Actions(("0,1", Sd.Act("touchbar.siri", image: "static/img/default.jpg"))),
            $"[ {SdPlugins.Action("touchbar.siri")} ]",
            ("static/img/default.jpg", SiriJpg));
        using (run) using (app)
        {
            Assert.Equal(SiriJpg, File.ReadAllBytes(Path(run, "mi-n4e", run.Key("mi-n4e", "1,1").Icon!.File!)));
            Assert.DoesNotContain(run.Result.Messages, m => m.Code == "streamdock.image-path");
        }
    }

    [Fact]
    public async Task EmptyStateImage_UsesTheDefaultImageOfTheActionInThePluginManifest()
    {
        var (run, app) = await WithPluginAsync(
            Sd.Actions(("0,1", Sd.Act("touchbar.siri", image: "", title: "Siri"))),
            $"[ {SdPlugins.Action("touchbar.siri", "Images/siri/default")} ]",
            ("Images/siri/default.png", Samples.Png));
        using (run) using (app)
        {
            Assert.Equal(Samples.Png, File.ReadAllBytes(Path(run, "mi-n4e", run.Key("mi-n4e", "1,1").Icon!.File!)));
            Assert.DoesNotContain(run.Result.Messages, m => m.Code.StartsWith("streamdock.image", StringComparison.Ordinal));
        }
    }

    [Fact]
    public void TheDefaultImageOfAnAction_IsTheOneOfItsState_OrTheFirstStates()
    {
        var action = (JsonObject)JsonNode.Parse("""{ "UUID": "x", "States": [ { "Image": "uno" }, { "Image": "dos" }, { "Image": "" } ] }""")!;
        var plugin = new PluginAction("/plugin", action);

        Assert.Equal("uno", plugin.DefaultImage(0));
        Assert.Equal("dos", plugin.DefaultImage(1));
        Assert.Equal("uno", plugin.DefaultImage(2));   // the state has no image: the first state's
        Assert.Equal("dos", plugin.DefaultImage(1));
        Assert.Null(new PluginAction("/plugin", (JsonObject)JsonNode.Parse("""{ "UUID": "x" }""")!).DefaultImage(0));
    }

    [Fact]
    public async Task WithoutAnyImage_AndWithoutTitle_TheKeyUsesTheNameOfTheAction()
    {
        var (run, app) = await WithPluginAsync(
            Sd.Actions(("0,1", Sd.Act("touchbar.siri", image: null, title: ""))),
            $"[ {SdPlugins.Action("touchbar.siri")} ]");
        using (run) using (app)
        {
            var key = run.Key("mi-n4e", "1,1");
            Assert.Null(key.Icon);
            Assert.Equal("touchbar.siri", key.Title);   // the name the plugin's manifest gives the action
        }
    }

    [Fact]
    public async Task AKeyThatHasATitle_KeepsIt_EvenWithoutImage()
    {
        var (run, app) = await WithPluginAsync(
            Sd.Actions(("0,1", Sd.Act("touchbar.siri", image: null, title: "Mi título"))),
            $"[ {SdPlugins.Action("touchbar.siri")} ]");
        using (run) using (app)
        {
            Assert.Equal("Mi título", run.Key("mi-n4e", "1,1").Title);
        }
    }

    [Fact]
    public async Task PluginsInTheDataFolder_AreSearchedToo()
    {
        using var run = new SdRun(dataLayout: true);
        SdPlugins.Create(run.Data, "com.hotspot.streamdock.touchbar", $"[ {SdPlugins.Action("touchbar.siri")} ]", ("Images/siri/action.png", Samples.Png));
        Sd.Profile(run.Source, "N4E-0001", "Mi N4E", Sd.Actions(("0,1", Sd.Act("touchbar.siri", image: "Images/siri/action"))));

        await run.ImportAsync();

        Assert.Equal(Samples.Png, File.ReadAllBytes(Path(run, "mi-n4e", run.Key("mi-n4e", "1,1").Icon!.File!)));
    }

    [Fact]
    public async Task ThePagesOwnImages_AreSearchedBeforeThePlugin()
    {
        using var run = new SdRun();
        using var app = new TempDir();
        SdPlugins.Create(app.Path, "com.hotspot.streamdock.touchbar", $"[ {SdPlugins.Action("touchbar.siri")} ]", ("a.png", SiriJpg));
        var dir = Sd.Profile(run.Source, "N4E-0001", "Mi N4E", Sd.Actions(("0,1", Sd.Act("touchbar.siri", image: "a.png"))));
        Sd.Image(dir, "a.png", Samples.Png);

        await run.ImportAsync(options: new StreamDockImportOptions { AppResourcesPath = app.Path });

        Assert.Equal(Samples.Png, File.ReadAllBytes(Path(run, "mi-n4e", run.Key("mi-n4e", "1,1").Icon!.File!)));
    }

    [Fact]
    public async Task WithoutStreamDockApp_ThePluginImagesAreMissing_WithOneNote_NotOneWarningPerKey()
    {
        using var run = new SdRun();
        Sd.Profile(run.Source, "N4E-0001", "Uno", Sd.Actions(("0,1", Sd.Act("touchbar.siri", image: "", title: "S")), ("1,1", Sd.Act("touchbar.mute", image: "", title: "M"))));
        Sd.Profile(run.Source, "N4E-0002", "Dos", Sd.Actions(("0,1", Sd.Act("touchbar.siri", image: "", title: "S"))));

        await run.ImportAsync();

        Assert.True(run.Result.Success);
        Assert.Single(run.Result.Messages, m => m.Code == "streamdock.no-plugins");
        Assert.Null(run.Key("uno", "1,1").Icon);
        Assert.Equal("S", run.Key("uno", "1,1").Title);
    }

    [Fact]
    public async Task APathThatEscapesFromThePluginFolder_IsRejected()
    {
        var (run, app) = await WithPluginAsync(
            Sd.Actions(("0,1", Sd.Act("touchbar.siri", image: "Images/../../fuera.png"))),
            $"[ {SdPlugins.Action("touchbar.siri")} ]");
        using (run) using (app)
        {
            File.WriteAllBytes(System.IO.Path.Combine(app.Path, "fuera.png"), Samples.Png);
            Assert.Null(run.Key("mi-n4e", "1,1").Icon);
            Assert.Contains(run.Result.Messages, m => m.Code == "streamdock.image-path");
        }
    }

    [Fact]
    public async Task ASymbolicLinkInsideThePlugin_IsRejected_EvenIfItPointsToARealImage()
    {
        using var run = new SdRun();
        using var app = new TempDir();
        using var outside = new TempDir();
        var plugin = SdPlugins.Create(app.Path, "com.hotspot.streamdock.touchbar", $"[ {SdPlugins.Action("touchbar.siri")} ]");
        File.WriteAllBytes(outside.Combine("secreto.png"), Samples.Png);
        Directory.CreateDirectory(System.IO.Path.Combine(plugin, "Images"));
        File.CreateSymbolicLink(System.IO.Path.Combine(plugin, "Images", "enlace.png"), outside.Combine("secreto.png"));
        Directory.CreateSymbolicLink(System.IO.Path.Combine(plugin, "Images", "carpeta"), outside.Path);
        Sd.Profile(run.Source, "N4E-0001", "Mi N4E", Sd.Actions(
            ("0,1", Sd.Act("touchbar.siri", image: "Images/enlace.png")),
            ("1,1", Sd.Act("touchbar.siri", image: "Images/carpeta/secreto.png"))));

        await run.ImportAsync(options: new StreamDockImportOptions { AppResourcesPath = app.Path });

        Assert.Null(run.Key("mi-n4e", "1,1").Icon);
        Assert.Null(run.Key("mi-n4e", "1,2").Icon);
        Assert.Equal(2, run.Result.Messages.Count(m => m.Code == "streamdock.image-rejected"));
    }

    [Fact]
    public async Task ASymbolicLinkInTheProfilesImages_IsRejected()
    {
        using var run = new SdRun();
        using var outside = new TempDir();
        File.WriteAllBytes(outside.Combine("real.png"), Samples.Png);
        var dir = Sd.Profile(run.Source, "N4E-0001", "Mi N4E", Sd.Actions(("0,1", Sd.Act("page.change", image: "enlace.png"))));
        File.CreateSymbolicLink(System.IO.Path.Combine(dir, "Images", "enlace.png"), outside.Combine("real.png"));

        await run.ImportAsync();

        Assert.Null(run.Key("mi-n4e", "1,1").Icon);
        Assert.Contains(run.Result.Messages, m => m.Code == "streamdock.image-rejected");
    }

    [Fact]
    public async Task AnImageOver32Mb_IsRejected_WithoutReadingIt()
    {
        using var run = new SdRun();
        var dir = Sd.Profile(run.Source, "N4E-0001", "Mi N4E", Sd.Actions(("0,1", Sd.Act("page.change", image: "enorme.png"))));
        using (var file = File.Create(System.IO.Path.Combine(dir, "Images", "enorme.png"))) file.SetLength(33L * 1024 * 1024);

        await run.ImportAsync();

        Assert.Null(run.Key("mi-n4e", "1,1").Icon);
        Assert.Contains(run.Result.Messages, m => m.Code == "streamdock.image-rejected" && m.Text.Contains("32 MB"));
    }

    [Fact]
    public async Task SvgImages_AreWarnedAbout_AndNotImported()
    {
        using var run = new SdRun();
        var dir = Sd.Profile(run.Source, "N4E-0001", "Mi N4E", Sd.Actions(("0,1", Sd.Act("page.change", image: "icono.svg"))));
        File.WriteAllText(System.IO.Path.Combine(dir, "Images", "icono.svg"), "<svg/>");

        await run.ImportAsync();

        Assert.Null(run.Key("mi-n4e", "1,1").Icon);
        Assert.Contains(run.Result.Messages, m => m.Code == "streamdock.image-svg");
        Assert.False(Directory.EnumerateFiles(run.Target, "*.svg", SearchOption.AllDirectories).Any());
    }

    // ================= absolute paths (the apps of openApps) =================

    private static string Catalog(string image) =>
        $$"""{ "appId": 1, "applications": [ { "path": "/Applications/Cero.app", "name": "Cero", "image": "/otra/cero.jpg" }, { "path": "/Applications/Uno.app", "name": "Uno", "image": "{{image}}" } ] }""";

    [Fact]
    public async Task OpenApps_WithoutStateImage_UsesTheImageOfTheChosenApp_WhenItIsInsideTheDataFolder()
    {
        using var run = new SdRun(dataLayout: true);
        var images = Directory.CreateDirectory(System.IO.Path.Combine(run.Data, "images", "appsImage")).FullName;
        File.WriteAllBytes(System.IO.Path.Combine(images, "uno.jpg"), SiriJpg);
        Sd.Profile(run.Source, "N4E-0001", "Mi N4E", Sd.Actions(("0,1", Sd.Act("system.openApps", Catalog(System.IO.Path.Combine(images, "uno.jpg")), image: "", title: "Uno"))));

        await run.ImportAsync();

        var key = run.Key("mi-n4e", "1,1");
        Assert.Equal("/Applications/Uno.app", Assert.IsType<AppOpenAction>(key.OnPress).Path);
        Assert.Equal(SiriJpg, File.ReadAllBytes(Path(run, "mi-n4e", key.Icon!.File!)));
    }

    [Fact]
    public async Task OpenApps_StateImageWins_OverTheImageOfTheApp()
    {
        using var run = new SdRun(dataLayout: true);
        var images = Directory.CreateDirectory(System.IO.Path.Combine(run.Data, "images", "appsImage")).FullName;
        File.WriteAllBytes(System.IO.Path.Combine(images, "uno.jpg"), SiriJpg);
        var dir = Sd.Profile(run.Source, "N4E-0001", "Mi N4E", Sd.Actions(("0,1", Sd.Act("system.openApps", Catalog(System.IO.Path.Combine(images, "uno.jpg")), image: "propia.png"))));
        Sd.Image(dir, "propia.png", Samples.Png);

        await run.ImportAsync();

        Assert.Equal(Samples.Png, File.ReadAllBytes(Path(run, "mi-n4e", run.Key("mi-n4e", "1,1").Icon!.File!)));
    }

    [Fact]
    public async Task AnAbsolutePath_OutsideTheDataFolder_IsWarnedAbout_AndNeverRead()
    {
        using var run = new SdRun(dataLayout: true);
        using var outside = new TempDir();
        File.WriteAllBytes(outside.Combine("ajena.jpg"), SiriJpg);
        Sd.Profile(run.Source, "N4E-0001", "Mi N4E", Sd.Actions(
            ("0,1", Sd.Act("system.openApps", Catalog(outside.Combine("ajena.jpg")), image: "", title: "Uno")),
            ("1,1", Sd.Act("page.change", image: outside.Combine("ajena.jpg"))),
            ("2,1", Sd.Act("page.change", image: System.IO.Path.Combine(run.Data, "images", "..", "..", "ajena.jpg")))));

        await run.ImportAsync();

        Assert.Null(run.Key("mi-n4e", "1,1").Icon);
        Assert.Null(run.Key("mi-n4e", "1,2").Icon);
        Assert.Null(run.Key("mi-n4e", "1,3").Icon);
        Assert.Equal(3, run.Result.Messages.Count(m => m.Code == "streamdock.image-path"));
        Assert.False(Directory.EnumerateFiles(run.Target, "*.jpg", SearchOption.AllDirectories).Any());
    }

    [Fact]
    public async Task AnAbsolutePath_WithoutKnowingTheDataFolder_IsNotAllowed()
    {
        using var run = new SdRun();   // the source is not called "profiles": the data folder cannot be told
        using var elsewhere = new TempDir();
        File.WriteAllBytes(elsewhere.Combine("x.jpg"), SiriJpg);
        Sd.Profile(run.Source, "N4E-0001", "Mi N4E", Sd.Actions(("0,1", Sd.Act("page.change", image: elsewhere.Combine("x.jpg")))));

        await run.ImportAsync();

        Assert.Null(run.Key("mi-n4e", "1,1").Icon);
        Assert.Contains(run.Result.Messages, m => m.Code == "streamdock.image-path");
    }

    // ================= .mbg in the profile =================

    [Fact]
    public async Task MbgImage_OfAKey_IsDecodedToTheExactGif()
    {
        using var run = new SdRun();
        var gif = Mbg.Gif(1200);
        var dir = Sd.Profile(run.Source, "N4E-0001", "Mi N4E", Sd.Actions(("0,1", Sd.Act("page.change", image: "Images/animada.mbg"))));
        Sd.Image(dir, "animada.mbg", Mbg.Encode(gif));

        await run.ImportAsync();

        var icon = run.Key("mi-n4e", "1,1").Icon!;
        Assert.Equal("assets/animada.gif", icon.File);
        Assert.Equal(gif, File.ReadAllBytes(Path(run, "mi-n4e", icon.File!)));
        Assert.DoesNotContain(run.Result.Messages, m => m.Code == "streamdock.mbg");
        Assert.False(Directory.EnumerateFiles(run.Target, "*.mbg", SearchOption.AllDirectories).Any());
    }

    [Fact]
    public async Task MbgImage_ThatDecodesToABrokenGif_IsWarnedAbout()
    {
        using var run = new SdRun();
        var dir = Sd.Profile(run.Source, "N4E-0001", "Mi N4E", Sd.Actions(("0,1", Sd.Act("page.change", image: "rota.mbg", title: "T"))));
        Sd.Image(dir, "rota.mbg", Mbg.Encode(Mbg.Gif()[..^1]));

        await run.ImportAsync();

        Assert.Null(run.Key("mi-n4e", "1,1").Icon);
        Assert.Equal("T", run.Key("mi-n4e", "1,1").Title);
        Assert.Contains(run.Result.Messages, m => m.Code == "streamdock.mbg" && m.Severity == MessageSeverity.Warning);
    }

    // ================= macOS actions =================

    [Theory]
    [InlineData("touchbar.dispatchcenter", "/System/Applications/Mission Control.app")]
    [InlineData("touchbar.siri", "/System/Applications/Siri.app")]
    [InlineData("touchbar.desktopsaver", "/System/Library/CoreServices/ScreenSaverEngine.app")]
    [InlineData("quicktool.calculator", "/System/Applications/Calculator.app")]
    [InlineData("quicktool.mail", "/System/Applications/Mail.app")]
    [InlineData("quicktool.music", "/System/Applications/Music.app")]
    [InlineData("hotkey.quicktool.mail", "/System/Applications/Mail.app")]
    public async Task SystemActions_OpenTheirApp(string kind, string app)
    {
        using var run = await SingleAsync(kind);

        Assert.Equal(app, Assert.IsType<AppOpenAction>(run.Key("mi-n4e", "1,1").OnPress).Path);
        Assert.Equal(ActionStatus.Converted, run.Entry(kind).Status);
    }

    [Theory]
    [InlineData(true, "/System/Applications/Apps.app")]
    [InlineData(false, "/System/Applications/Launchpad.app")]
    public async Task Launchpad_OpensApps_OnMacOs26OrLater_AndLaunchpadBefore(bool appsExists, string expected)
    {
        using var run = new SdRun();
        Sd.Profile(run.Source, "N4E-0001", "Mi N4E", Sd.Actions(("0,1", Sd.Act("touchbar.launchpad"))));

        await run.ImportAsync(options: new StreamDockImportOptions { AppExists = p => appsExists && p == "/System/Applications/Apps.app" });

        Assert.Equal(expected, Assert.IsType<AppOpenAction>(run.Key("mi-n4e", "1,1").OnPress).Path);
    }

    [Fact]
    public async Task Screenshot_IsCmdShiftFive_WithAWarning()
    {
        using var run = await SingleAsync("touchbar.screenshot");

        Assert.Equal("cmd+shift+5", Assert.IsType<HotkeyAction>(run.Key("mi-n4e", "1,1").OnPress).Keys);
        Assert.Equal(ActionStatus.ConvertedWithWarning, run.Entry("touchbar.screenshot").Status);
    }

    [Theory]
    [InlineData("touchbar.sleep")]
    [InlineData("quickcontrol.sleep")]
    public async Task Sleep_IsAnAppleScript_AndSensitive(string kind)
    {
        using var run = await SingleAsync(kind);

        var action = Assert.IsType<AppleScriptAction>(run.Key("mi-n4e", "1,1").OnPress);
        Assert.Equal("tell application \"System Events\" to sleep", action.Script);
        Assert.True(action.IsSensitive);
    }

    [Theory]
    [InlineData("hotkey.quickcontrol.mute", "audio.mute", null)]
    [InlineData("hotkey.quickcontrol.volumeup", "audio.volume", 2)]
    [InlineData("hotkey.quickcontrol.volumedown", "audio.volume", -2)]
    public async Task QuickControlAudio_IsAudio(string kind, string type, int? step)
    {
        using var run = await SingleAsync(kind);

        var action = run.Key("mi-n4e", "1,1").OnPress!;
        Assert.Equal(type, action.Type);
        if (step is { } s) Assert.Equal(s, Assert.IsType<AudioVolumeAction>(action).Step);
    }

    [Theory]
    [InlineData("hotkey.browser.back", "cmd+[")]
    [InlineData("hotkey.browser.forward", "cmd+]")]
    [InlineData("hotkey.browser.refresh", "cmd+r")]
    public async Task BrowserButtons_AreShortcuts(string kind, string keys)
    {
        using var run = await SingleAsync(kind);

        Assert.Equal(keys, Assert.IsType<HotkeyAction>(run.Key("mi-n4e", "1,1").OnPress).Keys);
    }

    [Fact]
    public async Task PageNextAndPrevious_AreTheSameInReN4()
    {
        using var run = await RunAsync(Sd.Actions(("0,1", Sd.Act("page.next")), ("1,1", Sd.Act("page.previous"))));

        Assert.IsType<PageNextAction>(run.Key("mi-n4e", "1,1").OnPress);
        Assert.IsType<PagePreviousAction>(run.Key("mi-n4e", "1,2").OnPress);
    }

    [Fact]
    public async Task SystemOpen_WithoutAPath_KeepsTheKeyWithItsIconAndTitle_AsIgnoredNotConfigured()
    {
        using var run = new SdRun();
        var dir = Sd.Profile(run.Source, "N4E-0001", "Mi N4E", Sd.Actions(("0,1", Sd.Act("system.open", """{ "path": "" }""", image: "a.png", title: "Abrir"))));
        Sd.Image(dir, "a.png");

        await run.ImportAsync();

        var key = run.Key("mi-n4e", "1,1");
        Assert.Null(key.OnPress);
        Assert.Equal("Abrir", key.Title);
        Assert.NotNull(key.Icon);
        var entry = run.Entry("system.open");
        Assert.Equal(ActionStatus.Ignored, entry.Status);
        Assert.Contains("Sin configurar", entry.Message);
        Assert.Equal(0, run.Result.Count(ActionStatus.Unsupported));
    }

    // ================= integrations =================

    [Fact]
    public async Task Integrations_AreUnsupported_KeepTheirIconAndName_AndAreGroupedByIntegration()
    {
        using var run = new SdRun();
        var dir = Sd.Profile(run.Source, "N4E-0001", "Mi N4E", Sd.Actions(
            ("0,1", Sd.Act("obsstudio.record", image: "a.png", title: "")),
            ("1,1", Sd.Act("obsstudio.scene", image: "a.png", title: "Escena")),
            ("2,1", Sd.Act("time.clock", plugin: true, image: "a.png"))));
        Sd.Image(dir, "a.png");

        await run.ImportAsync();

        Assert.Equal(3, run.Result.Count(ActionStatus.Unsupported));
        Assert.Null(run.Key("mi-n4e", "1,1").Title); // the Name only fills in when there is neither title nor icon
        Assert.NotNull(run.Key("mi-n4e", "1,1").Icon);
        Assert.Equal("Escena", run.Key("mi-n4e", "1,2").Title);
        Assert.Equal(2, run.Result.Actions.Count(a => a.Group == "Integración no soportada: OBS"));
        Assert.Contains(run.Result.Actions, a => a.Group == "Integración no soportada: Hora");
        var summary = run.Result.ToSummaryText();
        Assert.Contains("No soportada: Integración no soportada: OBS (2)", summary);
    }

    // ================= knobs =================

    private static async Task<SdRun> RunAsync(string actions)
    {
        var run = new SdRun();
        var dir = Sd.Profile(run.Source, "N4E-0001", "Mi N4E", actions);
        Sd.Image(dir, "a.png");
        await run.ImportAsync();
        return run;
    }

    private static async Task<SdRun> SingleAsync(string kind, string settings = "{}", string controller = "Keypad")
    {
        var run = await RunAsync(Sd.Actions((controller == "Knob" ? "0,0" : "0,1", Sd.Act(kind, settings, controller))));
        Assert.True(run.Result.Success, run.Result.ToDetailedText());
        return run;
    }

    private static KnobSpec Knob(SdRun run) => run.Load("mi-n4e").Pages[0].Knobs!["1"];

    [Theory]
    [InlineData("touchbar.volume")]
    [InlineData("system.volume")]
    public async Task VolumeKnob_TurnsByTwo_AndPressMutes(string kind)
    {
        using var run = await SingleAsync(kind, """{ "actionIdx": 0 }""", "Knob");

        var knob = Knob(run);
        Assert.Equal(-2, Assert.IsType<AudioVolumeAction>(knob.OnRotateLeft).Step);
        Assert.Equal(2, Assert.IsType<AudioVolumeAction>(knob.OnRotateRight).Step);
        Assert.Equal("toggle", Assert.IsType<AudioMuteAction>(knob.OnPress).Mode);
        Assert.Equal(ActionStatus.Converted, run.Entry(kind).Status);
    }

    [Fact]
    public async Task BrightnessKnob_TurnsByTen_OnTheN4e()
    {
        using var run = await SingleAsync("device.brightness", "{}", "Knob");

        var knob = Knob(run);
        Assert.Equal(-10, Assert.IsType<DeviceBrightnessAction>(knob.OnRotateLeft).Step);
        Assert.Equal(10, Assert.IsType<DeviceBrightnessAction>(knob.OnRotateRight).Step);
        Assert.Null(knob.OnPress);
    }

    [Fact]
    public async Task PageChangeKnob_GoesToThePreviousAndNextPage()
    {
        using var run = await RunAsync(Sd.Actions(("0,0", Sd.Act("page.change", controller: ""))));

        // Knob row with an empty Controller: the position decides, not the Controller field.
        var knob = Knob(run);
        Assert.IsType<PagePreviousAction>(knob.OnRotateLeft);
        Assert.IsType<PageNextAction>(knob.OnRotateRight);
    }

    [Fact]
    public async Task ProfileRotateKnob_GoesToThePreviousAndNextProfile()
    {
        using var run = await SingleAsync("profile.rotate", "{}", "Knob");

        var knob = Knob(run);
        Assert.IsType<ProfilePreviousAction>(knob.OnRotateLeft);
        Assert.IsType<ProfileNextAction>(knob.OnRotateRight);
    }

    [Fact]
    public async Task ScreenBrightnessKnob_BecomesAMacScreenBrightnessKnob_AndKeepsItsIcon()
    {
        using var run = new SdRun();
        var dir = Sd.Profile(run.Source, "N4E-0001", "Mi N4E", Sd.Actions(("0,0", Sd.Act("touchbar.screen.brightness", controller: "Knob", image: "zona.png"))));
        Sd.Image(dir, "zona.png");

        await run.ImportAsync();

        var knob = Knob(run);
        Assert.NotNull(knob.Icon);
        Assert.Equal(-6, Assert.IsType<ScreenBrightnessAction>(knob.OnRotateLeft).Step);
        Assert.Equal(6, Assert.IsType<ScreenBrightnessAction>(knob.OnRotateRight).Step);
        Assert.Null(knob.OnPress);
        var entry = run.Entry("touchbar.screen.brightness");
        Assert.Equal(ActionStatus.Converted, entry.Status);
        Assert.Contains("pantalla del Mac", entry.Message);
    }

    [Fact]
    public async Task KnobImage_GoesToKnobIcon_WhichTheEngineDrawsOnTheStrip()
    {
        using var run = new SdRun();
        var dir = Sd.Profile(run.Source, "N4E-0001", "Mi N4E", Sd.Actions(("3,0", Sd.Act("page.change", controller: "", image: "zona.gif", title: "Zona"))));
        Sd.Image(dir, "zona.gif", Mbg.Gif());

        await run.ImportAsync();

        var knob = run.Load("mi-n4e").Pages[0].Knobs!["4"];
        Assert.Equal("assets/zona.gif", knob.Icon!.File);
        Assert.Equal("Zona", knob.Title);
    }

    // ================= reimport: replace =================

    private static SdRun Reimport(string url = "https://example.org/nuevo")
    {
        var run = new SdRun();
        Sd.Profile(run.Source, "N4E-0001", "Mi N4E", Sd.Actions(("0,1", Sd.Act("system.website", $$"""{ "path": "{{url}}" }"""))));
        return run;
    }

    [Fact]
    public async Task Replace_OverwritesTheProfileWithTheSameId_AfterTheBackupHook_AndReportsIt()
    {
        using var run = Reimport();
        Samples.WriteProfile(run.Target, "mi-n4e", Samples.ProfileText("mi-n4e", "Antiguo"));
        var oldBytes = File.ReadAllBytes(Path(run, "mi-n4e", "profile.json"));
        IReadOnlyList<string>? backedUp = null;
        byte[]? seenByTheHook = null;

        await run.ImportAsync(options: new StreamDockImportOptions
        {
            Replace = true,
            BeforeReplace = (ids, _) =>
            {
                backedUp = ids;
                seenByTheHook = File.ReadAllBytes(Path(run, "mi-n4e", "profile.json"));
                return Task.FromResult<string?>(null);
            },
        });

        Assert.True(run.Result.Success, run.Result.ToDetailedText());
        Assert.Equal(["mi-n4e"], backedUp);
        Assert.Equal(oldBytes, seenByTheHook);                       // the old profile was still there when the hook ran
        Assert.Equal(["mi-n4e"], await run.Store.ListProfilesAsync()); // no mi-n4e-2
        Assert.Equal("Mi N4E", run.Load("mi-n4e").Name);
        var imported = Assert.Single(run.Result.Profiles);
        Assert.True(imported.Replaced);
        Assert.Equal("mi-n4e", imported.Id);
        Assert.Contains(run.Result.Messages, m => m.Code == "import.replaced" && m.Text.Contains("mi-n4e"));
        Assert.Contains("Perfiles reemplazados: 1", run.Result.ToSummaryText());
    }

    [Fact]
    public async Task WithoutReplace_AnExistingProfileIsNeverTouched_AndTheNewOneGetsASuffix()
    {
        using var run = Reimport();
        Samples.WriteProfile(run.Target, "mi-n4e", Samples.ProfileText("mi-n4e", "Antiguo"));
        var before = Fingerprint(System.IO.Path.Combine(run.Target, "mi-n4e"));

        await run.ImportAsync();

        Assert.Equal("mi-n4e-2", Assert.Single(run.Result.Profiles).Id);
        Assert.False(run.Result.Profiles[0].Replaced);
        Assert.Equal(before, Fingerprint(System.IO.Path.Combine(run.Target, "mi-n4e")));
    }

    [Fact]
    public async Task Replace_WhenTheConversionFails_TheExistingProfileIsLeftAlone_AndTheBackupIsNotMade()
    {
        // An undefined variable in the address makes the converted profile invalid.
        using var run = Reimport("https://example.org/${nodefinida}");
        Samples.WriteProfile(run.Target, "mi-n4e", Samples.ProfileText("mi-n4e", "Antiguo"));
        var before = Fingerprint(System.IO.Path.Combine(run.Target, "mi-n4e"));
        var hookCalled = false;

        await run.ImportAsync(options: new StreamDockImportOptions
        {
            Replace = true,
            BeforeReplace = (_, _) =>
            {
                hookCalled = true;
                return Task.FromResult<string?>(null);
            },
        });

        Assert.False(run.Result.Success);
        Assert.Empty(run.Result.Profiles);
        Assert.False(hookCalled);
        Assert.Contains(run.Result.Messages, m => m.Code == "streamdock.profile-skipped");
        Assert.Equal(before, Fingerprint(System.IO.Path.Combine(run.Target, "mi-n4e")));
        Assert.Equal(["mi-n4e"], await run.Store.ListProfilesAsync());
    }

    [Fact]
    public async Task Replace_WhenTheWriteFailsHalfWay_TheReportListsWhatWasWritten_AndPointsAtTheBackup()
    {
        using var run = new SdRun();
        Sd.Profile(run.Source, "N4E-0001", "Uno", Sd.Actions(("0,1", Sd.Act("system.website", Web))));
        Sd.Profile(run.Source, "N4E-0002", "Dos", Sd.Actions(("0,1", Sd.Act("system.website", Web))));
        Sd.Profile(run.Source, "N4E-0003", "Tres", Sd.Actions(("0,1", Sd.Act("system.website", Web))));
        Samples.WriteProfile(run.Target, "dos", Samples.ProfileText("dos", "Antiguo"));
        var store = new FailingStore(run.Store, (id, file) => id == "dos" && file == "profile.json");

        var result = await StreamDockImporter.ImportAsync(run.Source, store, SdRun.Hermetic(new StreamDockImportOptions
        {
            Replace = true,
            BeforeReplace = (_, _) => Task.FromResult<string?>(null),
        }));

        Assert.False(result.Success);
        Assert.Equal(["uno"], result.Profiles.Select(p => p.Id));      // only the one that made it
        var error = Assert.Single(result.Messages, m => m.Code == "import.write");
        Assert.Contains("\"dos\"", error.Text);
        Assert.Contains("uno", error.Text);
        Assert.Contains("respaldo", error.Text);
        Assert.True(File.Exists(System.IO.Path.Combine(run.Target, "uno", "profile.json")));
        Assert.False(File.Exists(System.IO.Path.Combine(run.Target, "tres", "profile.json")));   // it stops at the failure
    }

    [Fact]
    public async Task Replace_WhenTheBackupFails_NothingIsWritten()
    {
        using var run = Reimport();
        Samples.WriteProfile(run.Target, "mi-n4e", Samples.ProfileText("mi-n4e", "Antiguo"));
        var before = Fingerprint(run.Target);

        await run.ImportAsync(options: new StreamDockImportOptions
        {
            Replace = true,
            BeforeReplace = (_, _) => Task.FromResult<string?>("No se pudo guardar el respaldo."),
        });

        Assert.False(run.Result.Success);
        Assert.Contains(run.Result.Messages, m => m.Code == "import.backup");
        Assert.Equal(before, Fingerprint(run.Target));
    }

    [Fact]
    public async Task Replace_WithNothingToReplace_BehavesAsAnOrdinaryImport_WithoutCallingTheHook()
    {
        using var run = Reimport();
        var hookCalled = false;

        await run.ImportAsync(options: new StreamDockImportOptions
        {
            Replace = true,
            BeforeReplace = (_, _) =>
            {
                hookCalled = true;
                return Task.FromResult<string?>(null);
            },
        });

        Assert.False(hookCalled);
        Assert.False(Assert.Single(run.Result.Profiles).Replaced);
        Assert.DoesNotContain(run.Result.Messages, m => m.Code == "import.replaced");
    }

    [Fact]
    public async Task Replace_TwoProfilesWithTheSameName_OnlyTheFirstReplaces_TheOtherGetsASuffix()
    {
        using var run = new SdRun();
        Sd.Profile(run.Source, "A-0001", "Igual", Sd.Actions(("0,1", Sd.Act("page.change"))));
        Sd.Profile(run.Source, "B-0001", "Igual", Sd.Actions(("0,1", Sd.Act("page.change"))));
        Samples.WriteProfile(run.Target, "igual", Samples.ProfileText("igual", "Antiguo"));

        await run.ImportAsync(options: new StreamDockImportOptions { Replace = true });

        Assert.Equal(["igual", "igual-2"], run.Result.Profiles.Select(p => p.Id));
        Assert.Equal([true, false], run.Result.Profiles.Select(p => p.Replaced));
    }

    // ================= per-profile counts and the grouped CLI summary =================

    [Fact]
    public async Task EachImportedProfile_CarriesItsOwnActionCounts()
    {
        using var run = new SdRun();
        Sd.Profile(run.Source, "A-0001", "Uno", Sd.Actions(("0,1", Sd.Act("page.change")), ("1,1", Sd.Act("touchbar.screen.brightness"))));
        Sd.Profile(run.Source, "B-0001", "Dos", Sd.Actions(("0,1", Sd.Act("page.change"))));

        await run.ImportAsync();

        var uno = run.Result.Profiles.Single(p => p.Id == "uno").Actions!;
        Assert.Equal((1, 1), (uno.Converted, uno.Unsupported));
        var dos = run.Result.Profiles.Single(p => p.Id == "dos").Actions!;
        Assert.Equal((1, 0), (dos.Converted, dos.Unsupported));
    }

    [Fact]
    public void RepeatedWarnings_AreFoldedInTheSummary_ButNotErrors()
    {
        var messages = new List<ReportMessage>
        {
            new(MessageSeverity.Warning, "streamdock.image-missing", "No se encontró la imagen \"a\".", "x"),
            new(MessageSeverity.Info, "otro", "Otro."),
            new(MessageSeverity.Warning, "streamdock.image-missing", "No se encontró la imagen \"b\".", "y"),
            new(MessageSeverity.Warning, "streamdock.image-missing", "No se encontró la imagen \"c\".", "z"),
            new(MessageSeverity.Error, "e", "Falló uno."),
            new(MessageSeverity.Error, "e", "Falló otro."),
        };

        var folded = ReportText.Collapse(messages).ToList();

        Assert.Equal(4, folded.Count);
        Assert.Equal("No se encontró la imagen \"a\". (y 2 más del mismo tipo)", folded[0].Text);
        Assert.Equal("Otro.", folded[1].Text);
        Assert.Equal(["Falló uno.", "Falló otro."], folded.Skip(2).Select(m => m.Text));
    }
}
