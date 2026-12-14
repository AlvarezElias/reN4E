using System.Diagnostics;
using ReN4.Interchange.StreamDock;

namespace ReN4.Interchange.Tests;

/// <summary>
/// Hostile folders: FIFOs and empty files that would block or pass for assets, and links in the base folders
/// that would let the import read any file on the Mac.
/// </summary>
public sealed class StreamDockSecurityTests
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(30);
    private const string Mkfifo = "/usr/bin/mkfifo";

    /// <summary>Creates a FIFO; false (the test is skipped) when there is no <c>mkfifo</c> here.</summary>
    private static bool TryFifo(string path)
    {
        if (!File.Exists(Mkfifo)) return false;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var process = Process.Start(new ProcessStartInfo(Mkfifo, [path]) { UseShellExecute = false })!;
        process.WaitForExit();
        return process.ExitCode == 0;
    }

    /// <summary>Runs <paramref name="work"/> on its own thread so a blocked open fails the test instead of hanging the run.</summary>
    private static Task<T> WithinLimit<T>(Func<Task<T>> work) => Task.Run(work).WaitAsync(Limit);

    private static string Act(string image) => Sd.Act("page.change", image: image);

    // ---------------- FIFOs and empty files ----------------

    [Fact]
    public async Task AFifoWhereAnImageShouldBe_IsRefusedWithoutBlocking()
    {
        using var run = new SdRun();
        var dir = Sd.Profile(run.Source, "N4E-0001", "Mi N4E", Sd.Actions(("0,1", Act("a.png"))));
        if (!TryFifo(Path.Combine(dir, "Images", "a.png"))) return;

        var result = await WithinLimit(() => run.ImportAsync());

        Assert.Null(run.Key("mi-n4e", "1,1").Icon);
        Assert.Contains(result.Messages, m => m.Code == "streamdock.image-rejected" && m.Text.Contains("a.png"));
        Assert.False(Directory.Exists(Path.Combine(run.Target, "mi-n4e", "assets")) && Directory.GetFiles(Path.Combine(run.Target, "mi-n4e", "assets")).Length > 0);
    }

    [Fact]
    public async Task AFifoWhereAnMbgImageShouldBe_IsRefusedWithoutBlocking()
    {
        using var run = new SdRun();
        var dir = Sd.Profile(run.Source, "N4E-0001", "Mi N4E", Sd.Actions(("0,1", Act("a.mbg"))));
        if (!TryFifo(Path.Combine(dir, "Images", "a.mbg"))) return;

        var result = await WithinLimit(() => run.ImportAsync());

        Assert.Null(run.Key("mi-n4e", "1,1").Icon);
        Assert.Contains(result.Messages, m => m.Code == "streamdock.image-rejected");
    }

    [Fact]
    public async Task AFifoAsTheRootManifest_IsAnErrorAndNeitherImportNorAnalysisBlock()
    {
        using var run = new SdRun();
        var dir = Path.Combine(run.Source, "N4E-0001.sdProfile");
        if (!TryFifo(Path.Combine(dir, "manifest.json"))) return;

        var imported = await WithinLimit(() => run.ImportAsync());
        var analysis = await WithinLimit(() => StreamDockImporter.AnalyzeAsync(run.Source));

        Assert.False(imported.Success);
        Assert.Empty(imported.Profiles);
        Assert.False(analysis.Success);
        Assert.Empty(analysis.Candidates);
    }

    [Fact]
    public async Task AFifoAsAPageManifest_SkipsThePageWithAWarning()
    {
        using var run = new SdRun();
        var dir = Sd.Profile(run.Source, "N4E-0001", "Mi N4E", Sd.Actions(("0,1", Act("a.png"))), pages: ["N4E-0001.sdProfile", "PAG-2.sdProfile"]);
        if (!TryFifo(Path.Combine(dir, "profiles", "PAG-2.sdProfile", "manifest.json"))) return;

        var result = await WithinLimit(() => run.ImportAsync());

        Assert.True(result.Success);
        Assert.Contains(result.Messages, m => m.Code == "streamdock.page-unreadable");
        Assert.Single(run.Load("mi-n4e").Pages);
    }

    [Fact]
    public async Task AFifoAsTheConfigPlist_JustMeansNoAssignedProfile()
    {
        using var run = new SdRun(dataLayout: true);
        Sd.Profile(run.Source, "N4E-0001", "Mi N4E", Sd.Actions(("0,1", Act("a.png"))));
        if (!TryFifo(Path.Combine(run.Data, "config", "StreamDockConfig.plist"))) return;

        var analysis = await WithinLimit(() => StreamDockImporter.AnalyzeAsync(run.Source, SdRun.Hermetic()));

        Assert.True(analysis.Success);
        Assert.False(analysis.Candidates.Single().AssignedToN4E);
    }

    [Fact]
    public async Task AFifoAsAPluginManifest_IsIgnored()
    {
        using var run = new SdRun();
        using var app = new TempDir();
        var plugin = Path.Combine(app.Path, "plugins", "com.hotspot.streamdock.touchbar.sdPlugin");
        if (!TryFifo(Path.Combine(plugin, "manifest.json"))) return;
        Sd.Profile(run.Source, "N4E-0001", "Mi N4E", Sd.Actions(("0,1", Sd.Act("touchbar.siri", image: null))));

        var result = await WithinLimit(() => run.ImportAsync(options: new StreamDockImportOptions { AppResourcesPath = app.Path }));

        Assert.True(result.Success);
    }

    [Fact]
    public async Task AnEmptyImage_IsNotImportedAsAnAsset()
    {
        using var run = new SdRun();
        var dir = Sd.Profile(run.Source, "N4E-0001", "Mi N4E", Sd.Actions(("0,1", Act("vacia.png"))));
        File.WriteAllBytes(Path.Combine(dir, "Images", "vacia.png"), []);

        var result = await run.ImportAsync();

        Assert.Null(run.Key("mi-n4e", "1,1").Icon);
        Assert.Contains(result.Messages, m => m.Code == "streamdock.image-rejected" && m.Text.Contains("vacía"));
        Assert.False(Directory.Exists(Path.Combine(run.Target, "mi-n4e", "assets")) && Directory.GetFiles(Path.Combine(run.Target, "mi-n4e", "assets")).Length > 0);
    }

    [Fact]
    public async Task AnEmptyManifest_IsAnErrorNotACrash()
    {
        using var run = new SdRun();
        var dir = Sd.Profile(run.Source, "N4E-0001", "Mi N4E", Sd.Actions(("0,1", Act("a.png"))));
        File.WriteAllBytes(Path.Combine(dir, "manifest.json"), []);

        var result = await run.ImportAsync();

        Assert.False(result.Success);
        Assert.Contains(result.Messages, m => m.Code == "streamdock.manifest" && m.Text.Contains("vacío"));
    }

    [Fact]
    public void ReadRegular_RefusesEmptyAndOversizeAndReadsAtMostTheLimit()
    {
        using var dir = new TempDir();
        File.WriteAllBytes(dir.Combine("vacio"), []);
        File.WriteAllBytes(dir.Combine("cinco"), [1, 2, 3, 4, 5]);

        Assert.Contains("vacío", StreamDockFiles.ReadRegular(dir.Combine("vacio"), 10).Problem);
        Assert.Contains("grande", StreamDockFiles.ReadRegular(dir.Combine("cinco"), 4).Problem);
        Assert.Equal([1, 2, 3, 4, 5], StreamDockFiles.ReadRegular(dir.Combine("cinco"), 5).Data);
        Assert.Contains("no existe", StreamDockFiles.ReadRegular(dir.Combine("nada"), 5).Problem);
    }

    // ---------------- links in the base folders ----------------

    [Fact]
    public async Task AnImagesFolderThatIsALink_NeverImportsFilesFromOutside()
    {
        using var run = new SdRun();
        using var outside = new TempDir();
        File.WriteAllBytes(outside.Combine("secreto.png"), Samples.Png);
        var dir = Sd.Profile(run.Source, "N4E-0001", "Mi N4E", Sd.Actions(("0,1", Act("secreto.png"))));
        Directory.Delete(Path.Combine(dir, "Images"));
        Directory.CreateSymbolicLink(Path.Combine(dir, "Images"), outside.Path);

        var result = await run.ImportAsync();

        Assert.Null(run.Key("mi-n4e", "1,1").Icon);
        Assert.Contains(result.Messages, m => m.Code == "streamdock.image-rejected");
        Assert.False(Directory.Exists(Path.Combine(run.Target, "mi-n4e", "assets")) && Directory.GetFiles(Path.Combine(run.Target, "mi-n4e", "assets")).Length > 0);
    }

    [Fact]
    public async Task AnImagesFolderThatIsALinkInAPage_IsRejectedToo()
    {
        using var run = new SdRun();
        using var outside = new TempDir();
        File.WriteAllBytes(outside.Combine("secreto.png"), Samples.Png);
        var dir = Sd.Profile(run.Source, "N4E-0001", "Mi N4E", Sd.Actions(), pages: ["N4E-0001.sdProfile", "PAG-2.sdProfile"]);
        var page = Sd.Page(dir, "PAG-2", Sd.Actions(("0,1", Act("secreto.png"))));
        Directory.Delete(Path.Combine(page, "Images"));
        Directory.CreateSymbolicLink(Path.Combine(page, "Images"), outside.Path);

        var result = await run.ImportAsync();

        Assert.Contains(result.Messages, m => m.Code == "streamdock.image-rejected");
        Assert.All(run.Load("mi-n4e").Pages.SelectMany(p => p.Keys?.Values ?? []), k => Assert.Null(k.Icon));
    }

    [Fact]
    public async Task AProfilesFolderThatIsALink_IsNotFollowed()
    {
        using var run = new SdRun();
        using var outside = new TempDir();
        var dir = Sd.Profile(run.Source, "N4E-0001", "Mi N4E", Sd.Actions(("0,1", Act("a.png"))), pages: ["N4E-0001.sdProfile", "PAG-2.sdProfile"]);
        var elsewhere = Path.Combine(outside.Path, "PAG-2.sdProfile");
        Directory.CreateDirectory(elsewhere);
        File.WriteAllText(Path.Combine(elsewhere, "manifest.json"), Sd.Manifest("pagina", Sd.Actions(("0,1", Sd.Act("system.website", Web())))));
        Directory.CreateSymbolicLink(Path.Combine(dir, "profiles"), outside.Path);

        var result = await run.ImportAsync();

        Assert.Single(run.Load("mi-n4e").Pages);
        Assert.Contains(result.Messages, m => m.Code == "streamdock.profiles-link");
        Assert.DoesNotContain(result.Messages, m => m.Code == "streamdock.page-missing");
    }

    [Fact]
    public async Task AManifestThatIsALink_IsAnError_ForTheRootAndForAPage()
    {
        using var run = new SdRun();
        using var outside = new TempDir();
        File.WriteAllText(outside.Combine("manifest.json"), Sd.Manifest("Ajeno", Sd.Actions(("0,1", Sd.Act("system.website", Web())))));
        var linked = Path.Combine(run.Source, "N4E-0002.sdProfile");
        Directory.CreateDirectory(linked);
        File.CreateSymbolicLink(Path.Combine(linked, "manifest.json"), outside.Combine("manifest.json"));
        var dir = Sd.Profile(run.Source, "N4E-0001", "Mi N4E", Sd.Actions(("0,1", Act("a.png"))), pages: ["N4E-0001.sdProfile", "PAG-2.sdProfile"]);
        var page = Path.Combine(dir, "profiles", "PAG-2.sdProfile");
        Directory.CreateDirectory(page);
        File.CreateSymbolicLink(Path.Combine(page, "manifest.json"), outside.Combine("manifest.json"));

        var result = await run.ImportAsync();

        Assert.Contains(result.Messages, m => m.Code == "streamdock.manifest" && m.Text.Contains("enlace"));
        Assert.Contains(result.Messages, m => m.Code == "streamdock.page-unreadable" && m.Text.Contains("enlace"));
        Assert.Equal(["mi-n4e"], result.Profiles.Select(p => p.Id));
        Assert.False(Directory.Exists(Path.Combine(run.Target, "ajeno")));
    }

    [Fact]
    public async Task APluginFolderThatIsALink_IsNotUsed()
    {
        using var run = new SdRun();
        using var app = new TempDir();
        using var outside = new TempDir();
        SdPlugins.Create(outside.Path, "com.hotspot.streamdock.touchbar", $"[ {SdPlugins.Action("touchbar.siri", "icono.png")} ]", ("icono.png", Samples.Png));
        Directory.CreateDirectory(Path.Combine(app.Path, "plugins"));
        Directory.CreateSymbolicLink(Path.Combine(app.Path, "plugins", "com.hotspot.streamdock.touchbar.sdPlugin"), Path.Combine(outside.Path, "plugins", "com.hotspot.streamdock.touchbar.sdPlugin"));
        Sd.Profile(run.Source, "N4E-0001", "Mi N4E", Sd.Actions(("0,1", Sd.Act("touchbar.siri", image: null))));

        await run.ImportAsync(options: new StreamDockImportOptions { AppResourcesPath = app.Path });

        Assert.Null(run.Key("mi-n4e", "1,1").Icon);
    }

    [Fact]
    public async Task AMissingStreamDockApp_DoesNotMakeTheImportFail()
    {
        using var run = new SdRun();
        using var nowhere = new TempDir();
        Sd.Profile(run.Source, "N4E-0001", "Mi N4E", Sd.Actions(("0,1", Act("a.png"))));

        var result = await run.ImportAsync(options: new StreamDockImportOptions { AppResourcesPath = nowhere.Combine("no-existe") });

        Assert.True(result.Success);
    }

    private static string Web() => """{ "path": "https://example.org" }""";
}
