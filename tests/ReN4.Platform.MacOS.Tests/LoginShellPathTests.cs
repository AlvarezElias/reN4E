namespace ReN4.Platform.MacOS.Tests;

public class LoginShellPathTests
{
    private static string Marked(string path) => $"ruido de .zshrc\n__REN4_PATH_START__{path}__REN4_PATH_END__";

    [Fact]
    public void ExtractPath_IgnoresNoiseAroundTheMarkers()
    {
        Assert.Equal("/a/bin:/b/bin", LoginShellPath.ExtractPath("Welcome!\n" + Marked("/a/bin:/b/bin") + "\nbye"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("sin marcadores")]
    [InlineData("__REN4_PATH_START__/usr/bin")]
    [InlineData("__REN4_PATH_START____REN4_PATH_END__")]
    [InlineData("__REN4_PATH_START__solo texto__REN4_PATH_END__")]
    public void ExtractPath_RejectsOutputWithoutAPath(string output)
    {
        Assert.Null(LoginShellPath.ExtractPath(output));
    }

    [Fact]
    public async Task Path_IsAskedOnceAndCached()
    {
        var runner = new FakeProcessRunner(_ => FakeProcessRunner.Exit(0, Marked("/opt/homebrew/bin:/usr/bin")));
        var login = new LoginShellPath(runner, "/bin/zsh");

        var first = await login.GetAsync();
        var second = await login.GetAsync();

        Assert.Equal("/opt/homebrew/bin:/usr/bin", first);
        Assert.Equal(first, second);
        Assert.Single(runner.Calls);
        Assert.Equal(1, login.Lookups);
    }

    [Fact]
    public async Task ConcurrentCallers_ShareASingleLookup()
    {
        var runner = new FakeProcessRunner(_ => FakeProcessRunner.Exit(0, Marked("/x/bin")));
        var login = new LoginShellPath(runner, "/bin/zsh");

        var results = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => Task.Run(() => login.GetAsync())));

        Assert.All(results, r => Assert.Equal("/x/bin", r));
        Assert.Single(runner.Calls);
    }

    [Fact]
    public async Task ShellIsStartedAsLoginAndInteractiveWithAFixedScript()
    {
        var runner = new FakeProcessRunner(_ => FakeProcessRunner.Exit(0, Marked("/x/bin")));

        await new LoginShellPath(runner, "/bin/zsh", TimeSpan.FromSeconds(3)).GetAsync();

        var call = Assert.Single(runner.Calls);
        Assert.Equal("/bin/zsh", call.FileName);
        Assert.Equal(["-l", "-i", "-c"], call.Arguments.Take(3));
        Assert.Contains("$PATH", call.Arguments[3]);
        Assert.Equal(TimeSpan.FromSeconds(3), call.Timeout);
    }

    [Fact]
    public async Task ShellTimeout_FallsBackToADefaultPathAndCachesIt()
    {
        var runner = new FakeProcessRunner(_ => FakeProcessRunner.TimedOut());
        var login = new LoginShellPath(runner, "/bin/zsh");

        var path = await login.GetAsync();
        await login.GetAsync();

        Assert.Contains("/opt/homebrew/bin", path.Split(':'));
        Assert.Contains("/usr/bin", path.Split(':'));
        Assert.Equal(path.Split(':').Length, path.Split(':').Distinct().Count());
        Assert.Single(runner.Calls);
    }

    [Fact]
    public async Task ShellThatPrintsNoPath_FallsBack()
    {
        var login = new LoginShellPath(new FakeProcessRunner(_ => FakeProcessRunner.Exit(0, "nada útil")), "/bin/zsh");

        Assert.Contains("/usr/bin", (await login.GetAsync()).Split(':'));
    }

    [Fact]
    public async Task CancelingOneCaller_DoesNotCancelTheSharedLookup()
    {
        var gate = new TaskCompletionSource();
        var login = new LoginShellPath(new GatedRunner(gate.Task, Marked("/y/bin")), "/bin/zsh");
        using var cancellation = new CancellationTokenSource();

        var impatient = login.GetAsync(cancellation.Token);
        var patient = login.GetAsync();
        await cancellation.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => impatient);
        gate.SetResult();

        Assert.Equal("/y/bin", await patient);
    }

    [Theory]
    [InlineData("/bin/zsh", "/bin/zsh")]
    [InlineData("/bin/bash", "/bin/bash")]
    [InlineData("zsh", "/bin/zsh")]
    [InlineData("/tmp/not-a-shell", "/bin/zsh")]
    [InlineData("/ren4/no-such/zsh", "/bin/zsh")]
    [InlineData("", "/bin/zsh")]
    [InlineData(null, "/bin/zsh")]
    public void ChooseShell_AcceptsOnlyKnownShellsThatExist(string? candidate, string expected)
    {
        Assert.Equal(expected, LoginShellPath.ChooseShell(candidate));
    }

    [Fact]
    public async Task FindExecutable_UsesTheLoginPath()
    {
        using var temp = new TempDirectory();
        var tool = Path.Combine(temp.Path, "ren4-tool");
        await File.WriteAllTextAsync(tool, "#!/bin/sh\n");
        File.SetUnixFileMode(tool, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        var login = new LoginShellPath(new FakeProcessRunner(_ => FakeProcessRunner.Exit(0, Marked(temp.Path))), "/bin/zsh");

        Assert.Equal(tool, await login.FindExecutableAsync("ren4-tool"));
        Assert.Null(await login.FindExecutableAsync("ren4-other-tool"));
    }

    private sealed class GatedRunner(Task gate, string output) : IProcessRunner
    {
        public async Task<ProcessResult> RunAsync(ProcessSpec spec, CancellationToken cancellationToken = default)
        {
            await gate;
            return FakeProcessRunner.Exit(0, output);
        }
    }
}
