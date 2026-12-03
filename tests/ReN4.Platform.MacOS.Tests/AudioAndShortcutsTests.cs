namespace ReN4.Platform.MacOS.Tests;

public class AudioControlTests
{
    [Theory]
    [InlineData("50 false", 50, false)]
    [InlineData("0 true\n", 0, true)]
    [InlineData("100 false", 100, false)]
    [InlineData("  35  true  ", 35, true)]
    [InlineData("140 false", 100, false)]
    public void ParseState_ReadsVolumeAndMute(string output, int percent, bool muted)
    {
        Assert.Equal(new VolumeState(percent, muted), AudioControl.ParseState(output));
    }

    [Theory]
    [InlineData("missing value missing value", null, null)]
    [InlineData("missing value true", null, true)]
    [InlineData("40 missing value", 40, null)]
    public void ParseState_AcceptsDevicesWithoutVolumeOrMute(string output, int? percent, bool? muted)
    {
        Assert.Equal(new VolumeState(percent, muted), AudioControl.ParseState(output));
    }

    [Theory]
    [InlineData("")]
    [InlineData("50")]
    [InlineData("loud true")]
    [InlineData("missing")]
    public void ParseState_RejectsAnythingElse(string output)
    {
        Assert.Null(AudioControl.ParseState(output));
    }

    [Fact]
    public void Arguments_CarryTheOperationAfterTheFixedScript()
    {
        var arguments = AudioControl.BuildArguments("change", -7);

        Assert.Equal("--", arguments[^3]);
        Assert.Equal("change", arguments[^2]);
        Assert.Equal("-7", arguments[^1]);
        var scriptLines = arguments.Take(arguments.Count - 3).Where((_, i) => i % 2 == 1).ToList();
        Assert.Equal(AudioControl.ScriptLines, scriptLines);
        Assert.All(arguments.Take(arguments.Count - 3).Where((_, i) => i % 2 == 0), flag => Assert.Equal("-e", flag));
    }

    [Fact]
    public void Script_TakesEverythingFromArgv()
    {
        var script = string.Join('\n', AudioControl.ScriptLines);

        Assert.Contains("on run argv", script);
        Assert.Contains("item 2 of argv", script);
        Assert.DoesNotContain("do shell script", script);
    }

    [Fact]
    public async Task Script_Compiles()
    {
        // osacompile only compiles: nothing is run and the volume is never touched.
        var result = await TerminalLauncherTests.CompileAsync(AudioControl.ScriptLines);

        Assert.True(result.Success, result.StandardError);
    }

    [Fact]
    public async Task Get_ReturnsTheState()
    {
        var runner = new FakeProcessRunner(_ => FakeProcessRunner.Exit(0, "42 false\n"));

        var result = await new AudioControl(runner).GetAsync();

        Assert.True(result.Success);
        Assert.Equal(new VolumeState(42, false), result.State);
        var call = Assert.Single(runner.Calls);
        Assert.Equal("/usr/bin/osascript", call.FileName);
        Assert.Equal(["--", "get"], call.Arguments.TakeLast(2));
    }

    [Theory]
    [InlineData(150, "100")]
    [InlineData(-20, "0")]
    [InlineData(35, "35")]
    public async Task SetVolume_ClampsToTheValidRange(int requested, string sent)
    {
        var runner = new FakeProcessRunner(_ => FakeProcessRunner.Exit(0, $"{sent} false"));

        await new AudioControl(runner).SetVolumeAsync(requested);

        Assert.Equal(["--", "set", sent], Assert.Single(runner.Calls).Arguments.TakeLast(3));
    }

    [Theory]
    [InlineData(500, "100")]
    [InlineData(-500, "-100")]
    [InlineData(5, "5")]
    public async Task ChangeVolume_ClampsTheStep(int requested, string sent)
    {
        var runner = new FakeProcessRunner(_ => FakeProcessRunner.Exit(0, "50 false"));

        await new AudioControl(runner).ChangeVolumeAsync(requested);

        Assert.Equal(["--", "change", sent], Assert.Single(runner.Calls).Arguments.TakeLast(3));
    }

    [Fact]
    public async Task MuteOperations_UseTheirOwnCommands()
    {
        var runner = new FakeProcessRunner(_ => FakeProcessRunner.Exit(0, "50 true"));
        var audio = new AudioControl(runner);

        await audio.SetMutedAsync(true);
        await audio.SetMutedAsync(false);
        await audio.ToggleMuteAsync();

        Assert.Equal(["mute", "unmute", "toggle"], runner.Calls.Select(c => c.Arguments[^1]));
    }

    [Fact]
    public async Task DeviceWithoutVolume_ExplainsIt()
    {
        var runner = new FakeProcessRunner(_ => FakeProcessRunner.Exit(1, error: "execution error: El dispositivo de salida no tiene volumen ajustable. (-2700)"));

        var result = await new AudioControl(runner).ChangeVolumeAsync(5);

        Assert.False(result.Success);
        Assert.Contains("no tiene volumen ajustable", result.Message);
    }

    [Fact]
    public async Task UnexpectedAnswer_IsAFailureNotAnException()
    {
        var runner = new FakeProcessRunner(_ => FakeProcessRunner.Exit(0, "???"));

        var result = await new AudioControl(runner).GetAsync();

        Assert.False(result.Success);
        Assert.Null(result.State);
    }

    [Fact]
    public async Task ReadingTheCurrentVolume_DoesNotChangeIt()
    {
        // Read-only: asks the real system twice and checks that nothing moved.
        var audio = new AudioControl();

        var first = await audio.GetAsync();
        var second = await audio.GetAsync();

        Assert.Equal(first.Success, second.Success);
        Assert.Equal(first.State, second.State);
        if (first.State?.Percent is { } percent)
            Assert.InRange(percent, 0, 100);
    }
}

public class ShortcutsRunnerTests
{
    [Theory]
    [InlineData("Abrir proyecto")]
    [InlineData("  Con espacios  ")]
    [InlineData("-empieza con guion")]
    [InlineData("con \"comillas\" y 'simples'")]
    [InlineData("$(echo INJECTED); `id`")]
    [InlineData("ñandú 😀")]
    public void Name_IsOneArgumentAfterDoubleDash(string name)
    {
        var (arguments, error) = ShortcutsRunner.BuildArguments(name);

        Assert.Null(error);
        Assert.Equal(["run", "--", name.Trim()], arguments);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    [InlineData("uno\ndos")]
    public void InvalidName_IsRejected(string? name)
    {
        Assert.Null(ShortcutsRunner.BuildArguments(name).Arguments);
    }

    [Fact]
    public async Task Run_UsesTheShortcutsToolAndTheDefaultTimeout()
    {
        var runner = new FakeProcessRunner();

        var result = await new ShortcutsRunner(runner).RunAsync("Mi atajo");

        Assert.True(result.Success);
        var call = Assert.Single(runner.Calls);
        Assert.Equal("/usr/bin/shortcuts", call.FileName);
        Assert.Equal(["run", "--", "Mi atajo"], call.Arguments);
        Assert.Equal(ShortcutsRunner.DefaultTimeout, call.Timeout);
    }

    [Fact]
    public async Task Run_PassesTheRequestedTimeout()
    {
        var runner = new FakeProcessRunner();

        await new ShortcutsRunner(runner).RunAsync("Mi atajo", TimeSpan.FromSeconds(5));

        Assert.Equal(TimeSpan.FromSeconds(5), Assert.Single(runner.Calls).Timeout);
    }

    [Fact]
    public async Task Run_ReportsATimeout()
    {
        var runner = new FakeProcessRunner(_ => FakeProcessRunner.TimedOut());

        var result = await new ShortcutsRunner(runner).RunAsync("Lento");

        Assert.False(result.Success);
        Assert.Contains("tiempo límite", result.Message);
    }

    [Fact]
    public async Task Run_ReportsAMissingShortcut()
    {
        var runner = new FakeProcessRunner(_ => FakeProcessRunner.Exit(1, error: "Error: The operation couldn’t be completed. Couldn’t find shortcut"));

        var result = await new ShortcutsRunner(runner).RunAsync("Nada");

        Assert.False(result.Success);
        Assert.Contains("No existe el atajo 'Nada'", result.Message);
    }

    [Fact]
    public async Task Run_InvalidName_NeverRunsAnything()
    {
        var runner = new FakeProcessRunner();

        var result = await new ShortcutsRunner(runner).RunAsync(" ");

        Assert.False(result.Success);
        Assert.Empty(runner.Calls);
    }
}
