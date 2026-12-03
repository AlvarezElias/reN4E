using Xunit.Abstractions;

namespace ReN4.Platform.MacOS.Tests;

/// <summary>
/// These touch the machine (keys, volume, apps, windows) so they are skipped. To run one, delete its Skip,
/// run only that test and watch the Mac:
/// <c>dotnet test --filter "Category=Manual&amp;FullyQualifiedName~TypeText"</c>.
/// </summary>
[Trait("Category", "Manual")]
public class ManualTests(ITestOutputHelper output)
{
    private const string Reason = "Manual: modifica la máquina. Quita el Skip para probarlo a mano.";

    [Fact(Skip = Reason)]
    public void TypeText_WritesIntoTheFocusedApp()
    {
        // Click a text field first. It types: reN4 ñandú 😀, then a new line.
        var result = new Keyboard().TypeText("reN4 ñandú 😀\n");

        Assert.True(result.Success, result.Message);
    }

    [Fact(Skip = Reason)]
    public void SendShortcut_PressesCmdShift4()
    {
        // Starts the system screenshot selection. Press Esc to cancel it.
        var result = new Keyboard().SendShortcut("cmd+shift+4");

        Assert.True(result.Success, result.Message);
    }

    [Fact(Skip = Reason)]
    public void RequestAccessibilityDialog_ShowsTheSystemPrompt()
    {
        output.WriteLine($"trusted: {new AccessibilityPermission().RequestWithPrompt()}");
    }

    [Fact(Skip = Reason)]
    public void MediaKeys_PlayPause_TogglesPlayback()
    {
        var result = new MediaKeys().Send(MediaKey.PlayPause);

        Assert.True(result.Success, result.Message);
    }

    [Fact(Skip = Reason)]
    public async Task Audio_SetsAndRestoresTheVolume()
    {
        var audio = new AudioControl();
        var before = await audio.GetAsync();
        Assert.True(before.Success, before.Message);

        var changed = await audio.ChangeVolumeAsync(-10);
        output.WriteLine($"{before.State} -> {changed.State}");
        var muted = await audio.ToggleMuteAsync();
        var unmuted = await audio.ToggleMuteAsync();
        output.WriteLine($"mute: {muted.State}, unmute: {unmuted.State}");

        await audio.SetVolumeAsync(before.State?.Percent ?? 30);
        await audio.SetMutedAsync(before.State?.Muted ?? false);
    }

    [Fact(Skip = Reason)]
    public async Task OpenApp_And_Url()
    {
        var launcher = new AppLauncher();

        var app = await launcher.OpenAppAsync("com.apple.calculator");
        var url = await launcher.OpenUrlAsync("https://example.com/", AppLauncher.SafeSchemes);

        Assert.True(app.Success, app.Message);
        Assert.True(url.Success, url.Message);
    }

    [Fact(Skip = Reason)]
    public async Task Terminal_RunsACommandInANewWindow()
    {
        var result = await new TerminalLauncher().RunAsync(new TerminalCommand
        {
            Command = "echo \"hola desde ren4: $REN4_DEMO\"",
            WorkingDirectory = Path.GetTempPath(),
            Environment = new Dictionary<string, string> { ["REN4_DEMO"] = "valor con espacios" },
        });

        Assert.True(result.Success, result.Message);
    }

    [Fact(Skip = Reason)]
    public async Task Shortcuts_RunsTheShortcutNamedInTheEnvironment()
    {
        var name = Environment.GetEnvironmentVariable("REN4_MANUAL_SHORTCUT");
        Assert.False(string.IsNullOrEmpty(name), "Define REN4_MANUAL_SHORTCUT con el nombre de un atajo inofensivo.");

        var result = await new ShortcutsRunner().RunAsync(name);

        Assert.True(result.Success, result.Message);
    }

    [Fact(Skip = Reason)]
    public async Task FrontmostApp_ReportsChangesWhileYouSwitchApps()
    {
        // Switch between at least two apps during the 20 seconds. Each change is printed.
        await using var watcher = new FrontmostApp();
        watcher.Changed += (_, change) => output.WriteLine($"{DateTime.Now:T} {change.Previous} -> {change.Current}");
        await watcher.StartAsync();
        output.WriteLine($"start: {watcher.Current}");

        await Task.Delay(TimeSpan.FromSeconds(20));
    }

    [Fact(Skip = Reason)]
    public async Task FrontmostApp_CompareTheFourMechanisms()
    {
        IFrontmostAppSource[] sources = [new LsAppInfoSource(), new NsWorkspaceSource(), new ProcessManagerSource(), new WindowListSource()];
        for (var i = 0; i < 40; i++)
        {
            var row = new List<string>();
            foreach (var source in sources)
                row.Add($"{source.Name}={await source.GetBundleIdAsync()}");
            output.WriteLine(string.Join(" | ", row));
            await Task.Delay(500);
        }
    }
}
