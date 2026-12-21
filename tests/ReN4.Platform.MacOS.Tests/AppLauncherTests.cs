namespace ReN4.Platform.MacOS.Tests;

public class AppLauncherTests
{
    [Theory]
    [InlineData("com.apple.Safari")]
    [InlineData("  com.apple.Safari  ")]
    [InlineData("org.mozilla.firefox")]
    [InlineData("com.example.My-App_2")]
    public void BundleId_BecomesBArgument(string input)
    {
        var (arguments, error) = AppLauncher.BuildAppArguments(input);

        Assert.Null(error);
        Assert.Equal(["-b", input.Trim()], arguments);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    [InlineData("Safari")]
    [InlineData("-b com.apple.Safari")]
    [InlineData("--env=X")]
    [InlineData("com.apple.Safari; rm -rf ~")]
    [InlineData("com.apple.$(whoami)")]
    [InlineData("com.apple.Safari\nSecond")]
    [InlineData("..hidden")]
    [InlineData("com..apple")]
    public void NotABundleId_IsRejected(string? input)
    {
        var (arguments, error) = AppLauncher.BuildAppArguments(input);

        Assert.Null(arguments);
        Assert.NotNull(error);
    }

    [Fact]
    public void AppPath_BecomesAArgument()
    {
        using var temp = new TempDirectory();
        var app = Path.Combine(temp.Path, "Mi App; con $(cosas).app");
        Directory.CreateDirectory(app);

        var (arguments, error) = AppLauncher.BuildAppArguments(app + "/");

        Assert.Null(error);
        Assert.Equal(["-a", app], arguments);
    }

    [Fact]
    public void AppPath_MustBeAnExistingApp()
    {
        using var temp = new TempDirectory();
        var notApp = Path.Combine(temp.Path, "folder");
        Directory.CreateDirectory(notApp);

        Assert.NotNull(AppLauncher.BuildAppArguments(notApp).Error);
        Assert.NotNull(AppLauncher.BuildAppArguments(Path.Combine(temp.Path, "Missing.app")).Error);
        Assert.NotNull(AppLauncher.BuildAppArguments("/bin/sh").Error);
    }

    [Theory]
    [InlineData("https://example.com/a b?x=1&y=2", "https://example.com/a%20b?x=1&y=2")]
    [InlineData("HTTP://EXAMPLE.COM/", "http://example.com/")]
    [InlineData("mailto:alguien@example.com", "mailto:alguien@example.com")]
    public void AllowedUrl_BecomesUArgument(string url, string expected)
    {
        var (arguments, error) = AppLauncher.BuildUrlArguments(url, AppLauncher.SafeSchemes);

        Assert.Null(error);
        Assert.Equal(["-u", expected], arguments);
    }

    [Theory]
    [InlineData("file:///etc/passwd")]
    [InlineData("javascript:alert(1)")]
    [InlineData("ssh://host")]
    [InlineData("x-apple.systempreferences:com.apple.preference.security")]
    public void UrlWithOtherScheme_IsRejected(string url)
    {
        var (arguments, error) = AppLauncher.BuildUrlArguments(url, AppLauncher.SafeSchemes);

        Assert.Null(arguments);
        Assert.Contains("no está permitido", error);
    }

    [Fact]
    public void SchemeList_IsAParameter()
    {
        var (arguments, error) = AppLauncher.BuildUrlArguments("vscode://file/tmp/x", ["VSCODE"]);

        Assert.Null(error);
        Assert.Equal("-u", arguments![0]);
    }

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("not a url")]
    [InlineData("example.com")]
    [InlineData("https://example.com/\nsecond")]
    public void InvalidUrl_IsRejected(string? url)
    {
        Assert.Null(AppLauncher.BuildUrlArguments(url, AppLauncher.SafeSchemes).Arguments);
    }

    [Fact]
    public void EmptySchemeList_RejectsEveryUrl()
    {
        Assert.Null(AppLauncher.BuildUrlArguments("https://example.com", []).Arguments);
    }

    [Fact]
    public void File_IsPassedAsASingleArgument()
    {
        using var temp = new TempDirectory();
        var file = Path.Combine(temp.Path, "a b; $(x) `y` 'z'.txt");
        File.WriteAllText(file, "contenido");

        var (arguments, error) = AppLauncher.BuildFileArguments(file);

        Assert.Null(error);
        Assert.Equal([file], arguments);
    }

    [Fact]
    public void Folder_IsAccepted()
    {
        using var temp = new TempDirectory();

        Assert.Equal([temp.Path], AppLauncher.BuildFileArguments(temp.Path).Arguments);
    }

    [Fact]
    public void FileThatWouldRunWhenOpened_IsRejected()
    {
        using var temp = new TempDirectory();
        var command = Path.Combine(temp.Path, "tarea.command");
        File.WriteAllText(command, "echo hola");
        var executable = Path.Combine(temp.Path, "programa");
        File.WriteAllText(executable, "#!/bin/sh\n");
        File.SetUnixFileMode(executable, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);

        Assert.Contains("se ejecutaría", AppLauncher.BuildFileArguments(command).Error);
        Assert.Contains("ejecutable", AppLauncher.BuildFileArguments(executable).Error);
    }

    [Theory]
    [InlineData("")]
    [InlineData("relativo/archivo.txt")]
    [InlineData("-a")]
    [InlineData("/no/existe/ren4.txt")]
    public void InvalidFile_IsRejected(string path)
    {
        Assert.Null(AppLauncher.BuildFileArguments(path).Arguments);
    }

    [Fact]
    public async Task OpenApp_RunsOpenWithTheArgumentsAndNoShell()
    {
        var runner = new FakeProcessRunner();

        var result = await new AppLauncher(runner).OpenAppAsync("com.apple.Safari");

        Assert.True(result.Success);
        var call = Assert.Single(runner.Calls);
        Assert.Equal("/usr/bin/open", call.FileName);
        Assert.Equal(["-b", "com.apple.Safari"], call.Arguments);
    }

    [Fact]
    public async Task OpenApp_NeverRepeatsWhatOpenSaid()
    {
        var runner = new FakeProcessRunner(_ => FakeProcessRunner.Exit(1, error: "The file miapp://hook?token=XYZ123 does not exist\n"));

        var result = await new AppLauncher(runner).OpenAppAsync("com.example.Missing");

        Assert.False(result.Success);
        Assert.StartsWith("No se pudo abrir", result.Message);
        Assert.DoesNotContain("XYZ123", result.Message);
        Assert.DoesNotContain("does not exist", result.Message);
    }

    [Fact]
    public async Task InvalidInput_NeverRunsAnything()
    {
        var runner = new FakeProcessRunner();
        var launcher = new AppLauncher(runner);

        var app = await launcher.OpenAppAsync("-b evil");
        var url = await launcher.OpenUrlAsync("file:///etc/passwd", AppLauncher.SafeSchemes);
        var file = await launcher.OpenFileAsync("relativo");

        Assert.False(app.Success);
        Assert.False(url.Success);
        Assert.False(file.Success);
        Assert.Empty(runner.Calls);
    }

    [Fact]
    public async Task OpenUrl_RunsOpenWithUFlag()
    {
        var runner = new FakeProcessRunner();

        var result = await new AppLauncher(runner).OpenUrlAsync("https://example.com/", AppLauncher.SafeSchemes);

        Assert.True(result.Success);
        Assert.Equal(["-u", "https://example.com/"], Assert.Single(runner.Calls).Arguments);
    }
}
