using System.Collections.Concurrent;
using System.Text.RegularExpressions;

namespace ReN4.Platform.MacOS.Tests;

public class FrontmostAppTests
{
    private static readonly TimeSpan Fast = TimeSpan.FromMilliseconds(10);

    [Fact]
    public async Task StartAsync_ReadsTheCurrentAppWithoutRaisingAChange()
    {
        var source = new ScriptedSource("com.example.A");
        await using var watcher = new FrontmostApp(source, Fast);
        var changes = new ConcurrentQueue<FrontmostAppChange>();
        watcher.Changed += (_, change) => changes.Enqueue(change);

        await watcher.StartAsync();
        await Task.Delay(100);

        Assert.Equal("com.example.A", watcher.Current);
        Assert.Empty(changes);
    }

    [Fact]
    public async Task Change_IsReportedOnceWithPreviousAndCurrent()
    {
        var source = new ScriptedSource("com.example.A");
        await using var watcher = new FrontmostApp(source, Fast);
        var changes = new ConcurrentQueue<FrontmostAppChange>();
        watcher.Changed += (_, change) => changes.Enqueue(change);
        await watcher.StartAsync();

        source.Set("com.example.B");
        await WaitUntilAsync(() => changes.Count >= 1);
        await Task.Delay(100);

        var change = Assert.Single(changes);
        Assert.Equal(new FrontmostAppChange("com.example.A", "com.example.B"), change);
        Assert.Equal("com.example.B", watcher.Current);
    }

    [Fact]
    public async Task SeveralChanges_AreReportedInOrder()
    {
        var source = new ScriptedSource("com.example.A");
        await using var watcher = new FrontmostApp(source, Fast);
        var seen = new ConcurrentQueue<string>();
        watcher.Changed += (_, change) => seen.Enqueue(change.Current);
        await watcher.StartAsync();

        foreach (var next in new[] { "com.example.B", "com.example.C", "com.example.A" })
        {
            var before = seen.Count;
            source.Set(next);
            await WaitUntilAsync(() => seen.Count > before);
        }

        Assert.Equal(["com.example.B", "com.example.C", "com.example.A"], seen);
    }

    [Fact]
    public async Task UnreadableApp_KeepsTheLastKnownOne()
    {
        var source = new ScriptedSource("com.example.A");
        await using var watcher = new FrontmostApp(source, Fast);
        var changes = new ConcurrentQueue<FrontmostAppChange>();
        watcher.Changed += (_, change) => changes.Enqueue(change);
        await watcher.StartAsync();

        source.Set(null);
        await Task.Delay(100);
        source.Set("com.example.A");
        await Task.Delay(100);

        Assert.Empty(changes);
        Assert.Equal("com.example.A", watcher.Current);
    }

    [Fact]
    public async Task SourceThatThrows_DoesNotStopThePolling()
    {
        var source = new ScriptedSource("com.example.A");
        await using var watcher = new FrontmostApp(source, Fast);
        var changes = new ConcurrentQueue<FrontmostAppChange>();
        watcher.Changed += (_, change) => changes.Enqueue(change);
        await watcher.StartAsync();

        source.Fail = true;
        await Task.Delay(100);
        source.Fail = false;
        source.Set("com.example.B");
        await WaitUntilAsync(() => !changes.IsEmpty);

        Assert.Equal("com.example.B", Assert.Single(changes).Current);
    }

    [Fact]
    public async Task SubscriberThatThrows_DoesNotStopOthersOrThePolling()
    {
        var source = new ScriptedSource("com.example.A");
        await using var watcher = new FrontmostApp(source, Fast);
        var seen = new ConcurrentQueue<string>();
        watcher.Changed += (_, _) => throw new InvalidOperationException("bad subscriber");
        watcher.Changed += (_, change) => seen.Enqueue(change.Current);
        await watcher.StartAsync();

        source.Set("com.example.B");
        await WaitUntilAsync(() => seen.Count >= 1);
        source.Set("com.example.C");
        await WaitUntilAsync(() => seen.Count >= 2);

        Assert.Equal(["com.example.B", "com.example.C"], seen);
    }

    [Fact]
    public async Task AfterStop_NothingIsReportedAnymore()
    {
        var source = new ScriptedSource("com.example.A");
        var watcher = new FrontmostApp(source, Fast);
        var changes = new ConcurrentQueue<FrontmostAppChange>();
        watcher.Changed += (_, change) => changes.Enqueue(change);
        await watcher.StartAsync();

        await watcher.StopAsync();
        var callsAtStop = source.Calls;
        source.Set("com.example.B");
        await Task.Delay(150);

        Assert.Empty(changes);
        Assert.Equal(callsAtStop, source.Calls);
    }

    [Fact]
    public async Task StartTwice_StartsOneLoop()
    {
        var source = new ScriptedSource("com.example.A");
        await using var watcher = new FrontmostApp(source, TimeSpan.FromMilliseconds(50));

        await watcher.StartAsync();
        await watcher.StartAsync();
        var before = source.Calls;
        await Task.Delay(520);

        // One loop at 50 ms gives about 10 polls; two loops would give about 20.
        Assert.InRange(source.Calls - before, 5, 14);
    }

    [Fact]
    public void Interval_MustBePositive()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new FrontmostApp(new ScriptedSource("a"), TimeSpan.Zero));
    }

    [Fact]
    public void DefaultInterval_Is500Milliseconds()
    {
        Assert.Equal(TimeSpan.FromMilliseconds(500), FrontmostApp.DefaultInterval);
    }

    [Fact]
    public void LsAppInfo_ParsesTheAsn()
    {
        Assert.Equal("ASN:0x0-0x70070:", LsAppInfoSource.ParseAsn("ASN:0x0-0x70070:\n"));
        Assert.Null(LsAppInfoSource.ParseAsn(""));
        Assert.Null(LsAppInfoSource.ParseAsn(null));
        Assert.Null(LsAppInfoSource.ParseAsn("[ NULL ]"));
    }

    [Fact]
    public void LsAppInfo_ParsesTheBundleId()
    {
        const string output = "[ NULL ]  ASN:0x0-0x70070: (in front) \n    bundleID=\"com.example.Editor\"\n    bundle path=[ NULL ] \n";

        Assert.Equal("com.example.Editor", LsAppInfoSource.ParseBundleId(output));
        Assert.Null(LsAppInfoSource.ParseBundleId("bundleID=[ NULL ]"));
        Assert.Null(LsAppInfoSource.ParseBundleId(null));
    }

    [Fact]
    public async Task LsAppInfoSource_AsksFrontThenInfoWithTheAsnAsAnArgument()
    {
        var runner = new FakeProcessRunner(spec => spec.Arguments[0] == "front"
            ? FakeProcessRunner.Exit(0, "ASN:0x0-0x1c01c:\n")
            : FakeProcessRunner.Exit(0, "bundleID=\"com.example.App\"\n"));

        var bundleId = await new LsAppInfoSource(runner).GetBundleIdAsync();

        Assert.Equal("com.example.App", bundleId);
        Assert.Equal(["front"], runner.Calls[0].Arguments);
        Assert.Equal(["info", "-only", "bundleid", "ASN:0x0-0x1c01c:"], runner.Calls[1].Arguments);
    }

    [Fact]
    public async Task LsAppInfoSource_ReturnsNullWhenNothingIsInFront()
    {
        var runner = new FakeProcessRunner(_ => FakeProcessRunner.Exit(0, ""));

        Assert.Null(await new LsAppInfoSource(runner).GetBundleIdAsync());
        Assert.Single(runner.Calls);
    }

    [Fact]
    public async Task RealSource_ReportsAWellFormedBundleIdForTheCurrentApp()
    {
        // Read-only: asks the real system which app is in front right now.
        var bundleId = await new FrontmostApp().GetCurrentAsync();

        if (bundleId is not null)
            Assert.Matches(new Regex(@"^[A-Za-z0-9][A-Za-z0-9\-._]*\.[A-Za-z0-9\-._]+$"), bundleId);
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        for (var i = 0; i < 200 && !condition(); i++)
            await Task.Delay(10);
        Assert.True(condition(), "timed out waiting");
    }

    private sealed class ScriptedSource(string? first) : IFrontmostAppSource
    {
        private string? _current = first;
        private int _calls;

        public string Name => "scripted";

        public bool Fail { get; set; }

        public int Calls => Volatile.Read(ref _calls);

        public void Set(string? bundleId) => Volatile.Write(ref _current, bundleId);

        public ValueTask<string?> GetBundleIdAsync(CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref _calls);
            return Fail ? throw new InvalidOperationException("simulated") : ValueTask.FromResult(Volatile.Read(ref _current));
        }
    }
}

public class PermissionsReportTests
{
    private static PermissionsReport Create(bool accessibility, PermissionStatus terminal, bool toolsPresent = true) =>
        new(new FakeAccessibility(accessibility), new FakeAutomation(terminal), _ => toolsPresent);

    [Fact]
    public void EverythingGranted_IsHealthy()
    {
        var report = Create(true, PermissionStatus.Granted).Create();

        Assert.True(report.Healthy);
        Assert.All(report.Permissions, p => Assert.Equal(PermissionStatus.Granted, p.Status));
        Assert.Equal(4, report.Tools.Count);
    }

    [Fact]
    public void MissingAccessibility_ExplainsWhatItBreaksAndHowToFixIt()
    {
        var report = Create(false, PermissionStatus.Granted).Create();

        var accessibility = Assert.Single(report.Permissions, p => p.Id == "accessibility");
        Assert.Equal(PermissionStatus.Denied, accessibility.Status);
        Assert.Contains("atajos", accessibility.Explanation);
        Assert.Contains("multimedia", accessibility.Explanation);
        Assert.Contains("Ajustes del Sistema", accessibility.Remedy);
        Assert.Contains("Accesibilidad", accessibility.Remedy);
        Assert.False(report.Healthy);
    }

    [Fact]
    public void DeniedAutomation_PointsToTheAutomationPane()
    {
        var report = Create(true, PermissionStatus.Denied).Create();

        var terminal = Assert.Single(report.Permissions, p => p.Id == "automation-terminal");
        Assert.Contains("Automatización", terminal.Remedy);
        Assert.False(report.Healthy);
    }

    [Theory]
    [InlineData(PermissionStatus.NotDetermined)]
    [InlineData(PermissionStatus.Unknown)]
    public void UnansweredAutomation_DoesNotCountAsBroken(PermissionStatus status)
    {
        var report = Create(true, status).Create();

        Assert.True(report.Healthy);
        var terminal = Assert.Single(report.Permissions, p => p.Id == "automation-terminal");
        Assert.False(string.IsNullOrWhiteSpace(terminal.Remedy));
    }

    [Fact]
    public void MissingTool_IsReported()
    {
        var report = Create(true, PermissionStatus.Granted, toolsPresent: false).Create();

        Assert.False(report.Healthy);
        Assert.All(report.Tools, t => Assert.False(t.Exists));
        Assert.Contains("[falta] /usr/bin/open", report.ToText());
    }

    [Fact]
    public void Text_ListsEveryMissingPermissionWithItsRemedy()
    {
        var text = Create(false, PermissionStatus.Denied).Create().ToText();

        Assert.Contains("[falta] Accesibilidad: denegado", text);
        Assert.Contains("[falta] Automatización de Terminal: denegado", text);
        Assert.Equal(2, Regex.Matches(text, "Qué hacer:").Count);
    }

    [Fact]
    public void Text_OmitsTheRemedyOfGrantedPermissions()
    {
        var text = Create(true, PermissionStatus.Granted).Create().ToText();

        Assert.DoesNotContain("Qué hacer", text);
    }

    [Theory]
    [InlineData(0, PermissionStatus.Granted)]
    [InlineData(-1743, PermissionStatus.Denied)]
    [InlineData(-1744, PermissionStatus.NotDetermined)]
    [InlineData(-600, PermissionStatus.Unknown)]
    [InlineData(-50, PermissionStatus.Unknown)]
    public void AppleEventStatus_IsMapped(int status, PermissionStatus expected)
    {
        Assert.Equal(expected, AutomationPermission.Map(status));
    }

    [Fact]
    public void RealReport_ReadsTheStateWithoutAskingOrLaunchingAnything()
    {
        var report = new PermissionsReport().Create();

        Assert.Equal(["accessibility", "automation-terminal"], report.Permissions.Select(p => p.Id));
        Assert.All(report.Tools, t => Assert.True(t.Exists, t.Path));
    }
}
