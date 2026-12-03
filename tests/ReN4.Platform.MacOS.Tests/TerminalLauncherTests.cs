namespace ReN4.Platform.MacOS.Tests;

public class ShellQuoteTests
{
    [Theory]
    [InlineData("", "''")]
    [InlineData("hola", "'hola'")]
    [InlineData("con espacios", "'con espacios'")]
    [InlineData("it's", "'it'\\''s'")]
    [InlineData("'", "''\\'''")]
    [InlineData("$HOME `id` $(id)", "'$HOME `id` $(id)'")]
    [InlineData("a\nb", "'a\nb'")]
    [InlineData("ñandú 😀", "'ñandú 😀'")]
    public void Quote_WrapsInSingleQuotes(string input, string expected)
    {
        Assert.Equal(expected, ShellQuote.Quote(input));
    }

    [Fact]
    public void Quote_RejectsNul()
    {
        Assert.Throws<ArgumentException>(() => ShellQuote.Quote("a\0b"));
    }

    [Fact]
    public void Join_QuotesEachWord()
    {
        Assert.Equal("'a b' 'c'\\''d' ''", ShellQuote.Join(["a b", "c'd", ""]));
    }

    [Theory]
    [InlineData("plain")]
    [InlineData("two  spaces")]
    [InlineData("it's")]
    [InlineData("\"double\" and 'single'")]
    [InlineData("$(echo INJECTED)")]
    [InlineData("`echo INJECTED`")]
    [InlineData("; echo INJECTED")]
    [InlineData("&& echo INJECTED || echo INJECTED")]
    [InlineData("| echo INJECTED > /dev/null")]
    [InlineData("back\\slash\\")]
    [InlineData("~ * ? [a-z] {1,2} !")]
    [InlineData("-n")]
    [InlineData("multi\nline\ttab")]
    [InlineData("ñandú 😀 日本語")]
    public async Task Quote_RoundTripsThroughARealShell(string text)
    {
        // The shell only runs printf. If the quoting were wrong, the payloads above would show up as extra output.
        var result = await new ProcessRunner().RunAsync(new ProcessSpec
        {
            FileName = "/bin/sh",
            Arguments = ["-c", "printf '%s' " + ShellQuote.Quote(text)],
        });

        Assert.True(result.Success, result.StandardError);
        Assert.Equal(text, result.StandardOutput);
    }
}

public class TerminalLauncherTests
{
    [Fact]
    public void ShellLine_IsJustTheCommand_WhenThereIsNothingElse()
    {
        var (line, error) = TerminalLauncher.BuildShellLine(new TerminalCommand { Command = "ls -la | head" });

        Assert.Null(error);
        Assert.Equal("ls -la | head", line);
    }

    [Fact]
    public void ShellLine_QuotesFolderAndVariables_ButNotTheCommand()
    {
        using var temp = new TempDirectory();
        var folder = Path.Combine(temp.Path, "Mi carpeta; $(x)");
        Directory.CreateDirectory(folder);

        var (line, error) = TerminalLauncher.BuildShellLine(new TerminalCommand
        {
            Command = "echo \"$B\" | cat",
            WorkingDirectory = folder,
            Environment = new Dictionary<string, string> { ["B"] = "it's", ["A"] = "x y" },
        });

        Assert.Null(error);
        Assert.Equal($"cd '{folder}' && export A='x y' && export B='it'\\''s' && echo \"$B\" | cat", line);
    }

    [Fact]
    public async Task ShellLine_RunsAsIntendedInARealShell()
    {
        using var temp = new TempDirectory();
        var folder = Path.Combine(temp.Path, "it's here");
        Directory.CreateDirectory(folder);
        var (line, _) = TerminalLauncher.BuildShellLine(new TerminalCommand
        {
            Command = "printf '%s|%s' \"$GREETING\" \"$(basename \"$PWD\")\"",
            WorkingDirectory = folder,
            Environment = new Dictionary<string, string> { ["GREETING"] = "hola; echo INJECTED" },
        });

        var result = await new ProcessRunner().RunAsync(new ProcessSpec { FileName = "/bin/sh", Arguments = ["-c", line!] });

        Assert.Equal("hola; echo INJECTED|it's here", result.StandardOutput);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("echo\0hola")]
    public void EmptyOrNulCommand_IsRejected(string command)
    {
        Assert.Null(TerminalLauncher.BuildShellLine(new TerminalCommand { Command = command }).Line);
    }

    [Fact]
    public void MissingFolder_IsRejected()
    {
        var (line, error) = TerminalLauncher.BuildShellLine(new TerminalCommand { Command = "ls", WorkingDirectory = "/ren4/no-such-folder" });

        Assert.Null(line);
        Assert.Contains("no existe", error);
    }

    [Theory]
    [InlineData("1A")]
    [InlineData("A-B")]
    [InlineData("A B")]
    [InlineData("A=1")]
    [InlineData("")]
    [InlineData("A;echo")]
    public void InvalidVariableName_IsRejected(string name)
    {
        var (line, _) = TerminalLauncher.BuildShellLine(new TerminalCommand
        {
            Command = "ls",
            Environment = new Dictionary<string, string> { [name] = "v" },
        });

        Assert.Null(line);
    }

    [Theory]
    [InlineData("echo hola")]
    [InlineData("echo \"hola\" & osascript -e 'tell app \"Finder\" to quit'")]
    [InlineData("-x")]
    [InlineData("\" & (do shell script \"echo INJECTED\") & \"")]
    [InlineData("end tell\nend run\ntell application \"Finder\" to quit")]
    public void CommandNeverEntersTheScriptText(string command)
    {
        var arguments = TerminalLauncher.BuildArguments(command);

        // Script lines come only from the constant, each after its own -e.
        var scriptLines = new List<string>();
        for (var i = 0; arguments[i] == "-e"; i += 2)
            scriptLines.Add(arguments[i + 1]);
        Assert.Equal(TerminalLauncher.ScriptLines, scriptLines);
        Assert.DoesNotContain(scriptLines, line => line.Contains(command, StringComparison.Ordinal));

        // The command is the last argument, after "--", so it can only be read as argv.
        Assert.Equal("--", arguments[^2]);
        Assert.Equal(command, arguments[^1]);
        Assert.Equal(TerminalLauncher.ScriptLines.Count * 2 + 2, arguments.Count);
    }

    [Fact]
    public void Script_ReadsTheCommandFromArgv()
    {
        Assert.Contains("on run argv", TerminalLauncher.ScriptLines);
        Assert.Contains("do script (item 1 of argv)", TerminalLauncher.ScriptLines);
    }

    [Fact]
    public async Task Script_Compiles()
    {
        // osacompile only compiles, it does not run the script or open Terminal.
        var result = await CompileAsync(TerminalLauncher.ScriptLines);

        Assert.True(result.Success, result.StandardError);
    }

    [Fact]
    public async Task RunAsync_CallsOsascriptWithoutAShell()
    {
        var runner = new FakeProcessRunner();

        var result = await new TerminalLauncher(runner).RunAsync(new TerminalCommand { Command = "make test" });

        Assert.True(result.Success);
        var call = Assert.Single(runner.Calls);
        Assert.Equal("/usr/bin/osascript", call.FileName);
        Assert.Equal("make test", call.Arguments[^1]);
    }

    [Fact]
    public async Task RunAsync_InvalidCommand_NeverRunsAnything()
    {
        var runner = new FakeProcessRunner();

        var result = await new TerminalLauncher(runner).RunAsync(new TerminalCommand { Command = " " });

        Assert.False(result.Success);
        Assert.Empty(runner.Calls);
    }

    [Fact]
    public async Task RunAsync_ExplainsMissingAutomationPermission()
    {
        var runner = new FakeProcessRunner(_ => FakeProcessRunner.Exit(1, error: "execution error: Not authorized to send Apple events to Terminal. (-1743)"));

        var result = await new TerminalLauncher(runner).RunAsync(new TerminalCommand { Command = "ls" });

        Assert.False(result.Success);
        Assert.Contains("Automatización", result.Message);
    }

    [Fact]
    public async Task RunAsync_ExplainsATimeout()
    {
        var runner = new FakeProcessRunner(_ => FakeProcessRunner.TimedOut());

        var result = await new TerminalLauncher(runner).RunAsync(new TerminalCommand { Command = "ls" });

        Assert.False(result.Success);
        Assert.Contains("no respondió", result.Message);
    }

    internal static async Task<ProcessResult> CompileAsync(IReadOnlyList<string> scriptLines)
    {
        using var temp = new TempDirectory();
        var arguments = new List<string> { "-o", Path.Combine(temp.Path, "out.scpt") };
        foreach (var line in scriptLines)
        {
            arguments.Add("-e");
            arguments.Add(line);
        }

        return await new ProcessRunner().RunAsync(new ProcessSpec
        {
            FileName = "/usr/bin/osacompile",
            Arguments = arguments,
            Timeout = TimeSpan.FromSeconds(20),
        });
    }
}
