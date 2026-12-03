using System.Diagnostics;

namespace ReN4.Platform.MacOS.Tests;

public class ProcessRunnerTests
{
    private readonly ProcessRunner _runner = new();

    [Fact]
    public async Task Echo_CapturesOutputAndExitCode()
    {
        var result = await _runner.RunAsync(new ProcessSpec { FileName = "/bin/echo", Arguments = ["hola", "mundo"] });

        Assert.True(result.Success);
        Assert.Equal(0, result.ExitCode);
        Assert.Equal("hola mundo\n", result.StandardOutput);
        Assert.Equal("", result.StandardError);
        Assert.False(result.TimedOut);
        Assert.False(result.OutputTruncated);
    }

    [Fact]
    public async Task Arguments_AreNotInterpretedByAShell()
    {
        string[] arguments = ["a  b", "c\"d", "$HOME", "$(echo INJECTED)", "`echo INJECTED`", "x; echo INJECTED", "ñandú 😀", "*"];

        var result = await _runner.RunAsync(new ProcessSpec { FileName = "/bin/echo", Arguments = arguments });

        Assert.Equal(string.Join(' ', arguments) + "\n", result.StandardOutput);
    }

    [Fact]
    public async Task ExecutableName_IsFoundInPath()
    {
        var result = await _runner.RunAsync(new ProcessSpec { FileName = "echo", Arguments = ["ok"] });

        Assert.True(result.Success);
        Assert.Equal("ok\n", result.StandardOutput);
    }

    [Fact]
    public async Task NonZeroExit_IsReportedAsFailure()
    {
        var result = await _runner.RunAsync(new ProcessSpec { FileName = "/usr/bin/false" });

        Assert.False(result.Success);
        Assert.Equal(1, result.ExitCode);
        Assert.Contains("código 1", result.Describe());
    }

    [Fact]
    public async Task StandardError_IsCapturedSeparately()
    {
        var result = await _runner.RunAsync(new ProcessSpec { FileName = "/bin/ls", Arguments = ["/ren4-no-such-folder"] });

        Assert.False(result.Success);
        Assert.Equal("", result.StandardOutput);
        Assert.Contains("No such file", result.StandardError);
    }

    [Fact]
    public async Task ProgramThatReadsStdin_DoesNotWait()
    {
        var result = await _runner.RunAsync(new ProcessSpec { FileName = "/bin/cat", Timeout = TimeSpan.FromSeconds(10) });

        Assert.True(result.Success);
        Assert.Equal("", result.StandardOutput);
    }

    [Fact]
    public async Task MissingProgram_IsAResultNotAnException()
    {
        var result = await _runner.RunAsync(new ProcessSpec { FileName = "/ren4/no-such-program" });

        Assert.False(result.Success);
        Assert.Contains("No existe el programa", result.StartError);
    }

    [Fact]
    public async Task UnknownNameInPath_IsAResultNotAnException()
    {
        var result = await _runner.RunAsync(new ProcessSpec { FileName = "ren4-no-such-program-" + Guid.NewGuid().ToString("N") });

        Assert.False(result.Success);
        Assert.Contains("PATH", result.StartError);
    }

    [Fact]
    public async Task FileWithoutExecuteBit_IsRejected()
    {
        using var temp = new TempDirectory();
        var file = Path.Combine(temp.Path, "plain.txt");
        await File.WriteAllTextAsync(file, "no");

        var result = await _runner.RunAsync(new ProcessSpec { FileName = file });

        Assert.Contains("permiso de ejecución", result.StartError);
    }

    [Fact]
    public async Task MissingWorkingDirectory_IsAResultNotAnException()
    {
        var result = await _runner.RunAsync(new ProcessSpec { FileName = "/bin/pwd", WorkingDirectory = "/ren4/no-such-folder" });

        Assert.Contains("carpeta de trabajo", result.StartError);
    }

    [Fact]
    public async Task WorkingDirectory_IsApplied()
    {
        using var temp = new TempDirectory();

        var result = await _runner.RunAsync(new ProcessSpec { FileName = "/bin/pwd", WorkingDirectory = temp.Path });

        Assert.Equal(Path.GetFileName(temp.Path), Path.GetFileName(result.StandardOutput.Trim()));
    }

    [Fact]
    public async Task Environment_AddsAndRemovesVariables()
    {
        var added = await _runner.RunAsync(new ProcessSpec
        {
            FileName = "/usr/bin/printenv",
            Arguments = ["REN4_TEST_VALUE"],
            Environment = new Dictionary<string, string?> { ["REN4_TEST_VALUE"] = "con espacios y $dólar" },
        });
        var removed = await _runner.RunAsync(new ProcessSpec
        {
            FileName = "/usr/bin/printenv",
            Arguments = ["HOME"],
            Environment = new Dictionary<string, string?> { ["HOME"] = null },
        });

        Assert.Equal("con espacios y $dólar\n", added.StandardOutput);
        Assert.Equal(1, removed.ExitCode);
    }

    [Fact]
    public async Task Timeout_KillsTheProcess()
    {
        var stopwatch = Stopwatch.StartNew();

        var result = await _runner.RunAsync(new ProcessSpec
        {
            FileName = "/bin/sleep",
            Arguments = ["30"],
            Timeout = TimeSpan.FromMilliseconds(300),
        });

        Assert.True(result.TimedOut);
        Assert.False(result.Success);
        Assert.Null(result.ExitCode);
        Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(10), $"took {stopwatch.Elapsed}");
        Assert.Contains("tiempo límite", result.Describe());
    }

    [Fact]
    public async Task Timeout_KillsTheProcessItself()
    {
        // exec replaces the shell with sleep, so the printed pid is the one that must disappear.
        var result = await _runner.RunAsync(new ProcessSpec
        {
            FileName = "/bin/sh",
            Arguments = ["-c", "echo $$; exec /bin/sleep 30"],
            Timeout = TimeSpan.FromMilliseconds(800),
        });

        Assert.True(result.TimedOut);
        var pid = int.Parse(result.StandardOutput.Trim());
        Assert.True(await WaitUntilGoneAsync(pid), $"process {pid} is still running");
    }

    [Fact]
    public async Task Timeout_KillsGrandchildren()
    {
        // The shell starts a background sleep and waits for it: the sleep is a grandchild of this test.
        var result = await _runner.RunAsync(new ProcessSpec
        {
            FileName = "/bin/sh",
            Arguments = ["-c", "/bin/sleep 30 & echo $!; wait"],
            Timeout = TimeSpan.FromMilliseconds(800),
        });

        Assert.True(result.TimedOut);
        var grandchild = int.Parse(result.StandardOutput.Trim());
        Assert.True(await WaitUntilGoneAsync(grandchild), $"grandchild {grandchild} is still running");
    }

    [Fact]
    public async Task Cancellation_KillsTheProcessTree()
    {
        using var cancellation = new CancellationTokenSource();
        var running = _runner.RunAsync(new ProcessSpec
        {
            FileName = "/bin/sh",
            Arguments = ["-c", "/bin/sleep 30 & echo $!; wait"],
            Timeout = TimeSpan.FromSeconds(60),
        }, cancellation.Token);

        await Task.Delay(800);
        await cancellation.CancelAsync();
        var result = await running.WaitAsync(TimeSpan.FromSeconds(15));

        Assert.True(result.Canceled);
        Assert.False(result.TimedOut);
        Assert.False(result.Success);
        var grandchild = int.Parse(result.StandardOutput.Trim());
        Assert.True(await WaitUntilGoneAsync(grandchild), $"grandchild {grandchild} is still running");
    }

    [Fact]
    public async Task AlreadyCanceled_DoesNotStartAnything()
    {
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        var result = await _runner.RunAsync(new ProcessSpec { FileName = "/bin/echo", Arguments = ["no"] }, cancellation.Token);

        Assert.True(result.Canceled);
        Assert.Equal("", result.StandardOutput);
    }

    [Fact]
    public async Task LongOutput_IsTruncatedAndTheProgramStillFinishes()
    {
        using var temp = new TempDirectory();
        var file = Path.Combine(temp.Path, "big.txt");
        await File.WriteAllTextAsync(file, new string('a', 300_000));

        var result = await _runner.RunAsync(new ProcessSpec { FileName = "/bin/cat", Arguments = [file], MaxOutputChars = 1000 });

        Assert.True(result.Success);
        Assert.Equal(1000, result.StandardOutput.Length);
        Assert.True(result.OutputTruncated);
    }

    [Fact]
    public async Task BackgroundChildHoldingThePipes_DoesNotBlockTheResult()
    {
        var stopwatch = Stopwatch.StartNew();

        // The shell exits at once but leaves a sleep that still holds stdout (it ends by itself after 4 s).
        var result = await _runner.RunAsync(new ProcessSpec
        {
            FileName = "/bin/sh",
            Arguments = ["-c", "/bin/sleep 4 & echo listo"],
            Timeout = TimeSpan.FromSeconds(30),
        });

        Assert.True(result.Success);
        Assert.Equal("listo\n", result.StandardOutput);
        Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(3.5), $"took {stopwatch.Elapsed}");
    }

    [Fact]
    public async Task LoginShellPath_IsUsedOnlyWhenAsked()
    {
        var runner = new ProcessRunner(new FixedLoginPath("/usr/bin:/bin"));

        var with = await runner.RunAsync(new ProcessSpec { FileName = "/usr/bin/printenv", Arguments = ["PATH"], UseLoginShellPath = true });
        var without = await runner.RunAsync(new ProcessSpec { FileName = "/usr/bin/printenv", Arguments = ["PATH"] });

        Assert.Equal("/usr/bin:/bin\n", with.StandardOutput);
        Assert.Equal((Environment.GetEnvironmentVariable("PATH") ?? "") + "\n", without.StandardOutput);
    }

    [Fact]
    public async Task ExplicitPath_WinsOverTheLoginShellPath()
    {
        var runner = new ProcessRunner(new FixedLoginPath("/usr/bin:/bin"));

        var result = await runner.RunAsync(new ProcessSpec
        {
            FileName = "/usr/bin/printenv",
            Arguments = ["PATH"],
            UseLoginShellPath = true,
            Environment = new Dictionary<string, string?> { ["PATH"] = "/custom" },
        });

        Assert.Equal("/custom\n", result.StandardOutput);
    }

    private static async Task<bool> WaitUntilGoneAsync(int pid)
    {
        for (var i = 0; i < 40; i++)
        {
            if (!IsRunning(pid))
                return true;
            await Task.Delay(100);
        }

        return false;
    }

    private static bool IsRunning(int pid)
    {
        try
        {
            using var process = Process.GetProcessById(pid);
            return !process.HasExited;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    private sealed class FixedLoginPath(string path) : ILoginShellPath
    {
        public Task<string> GetAsync(CancellationToken cancellationToken = default) => Task.FromResult(path);
    }
}
