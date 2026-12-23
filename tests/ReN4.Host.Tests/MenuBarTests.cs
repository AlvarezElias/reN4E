using ReN4.Core.Runtime;
using ReN4.Host.Cli;
using ReN4.Host.Service;
using ReN4.Storage;

namespace ReN4.Host.Tests;

public sealed class MenuBarTests
{
    [Fact]
    public void Profile_title_uses_the_active_name_and_handles_missing_profiles()
    {
        var status = new RuntimeStatus
        {
            UserId = "owner",
            Device = new() { Connection = DeviceConnection.Disconnected },
            Profiles = [new() { Id = "a", Name = "Escritorio" }, new() { Id = "b", Name = "Música" }],
        };

        Assert.Equal("Sin perfil activo", MenuBar.ProfileTitle(status));
        Assert.Equal("Perfil activo: Música", MenuBar.ProfileTitle(status with { ActiveProfileId = "b" }));
        Assert.Equal("Perfil activo: c", MenuBar.ProfileTitle(status with { ActiveProfileId = "c" }));
    }

    [Fact]
    public async Task Menu_opens_with_fresh_codes_and_quits_cleanly()
    {
        using var home = new CliHome();
        using var shutdown = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var menu = new MenuBar(shutdown);
        var context = new CliContext
        {
            Out = TextWriter.Null,
            Error = TextWriter.Null,
            Shutdown = shutdown.Token,
            Browser = home.Browser,
            Menu = menu,
            GetEnvironmentVariable = key => key == DataPaths.HomeVariable ? home.Root : null,
            ConfigureHost = options => options with { Quiet = true, WebRootPath = Path.Combine(TestHost.RepoRoot, "src", "ReN4.Host", "wwwroot") },
        };

        Assert.False(menu.OpenEditor());
        var running = CliApp.RunAsync(["run", "--offline", "--no-browser", "--port", "0"], context);
        try
        {
            while (menu.Title() == "Iniciando reN4…" && !running.IsCompleted)
            {
                await Task.Delay(25, shutdown.Token);
            }

            Assert.Equal("Sin perfil activo", menu.Title());
            Assert.Empty(home.Browser.Urls);
            Assert.True(menu.OpenEditor());
            Assert.True(menu.OpenEditor());
            Assert.Equal(2, home.Browser.Urls.Distinct().Count());
            Assert.All(home.Browser.Urls, url => Assert.Matches(@"^http://127\.0\.0\.1:\d+/auth\?code=.+", url));
        }
        finally
        {
            menu.Quit();
            Assert.Equal(CliApp.Ok, await running.WaitAsync(TimeSpan.FromSeconds(10)));
        }

        Assert.False(menu.OpenEditor());
        Assert.False(File.Exists(RunFile.FilePath(DataPaths.FromRoot(home.Root))));
    }
}
