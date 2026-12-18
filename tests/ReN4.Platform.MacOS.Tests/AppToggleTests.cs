namespace ReN4.Platform.MacOS.Tests;

public class AppToggleTests
{
    private sealed class Active(ActiveApp? app) : IActiveApplication
    {
        public bool CanHide { get; init; } = true;
        public int Reads { get; private set; }
        public int? Hidden { get; private set; }

        public ActiveApp? Read()
        {
            Reads++;
            return app;
        }

        public int? Cycled { get; private set; }
        public PlatformResult CycleWindows(int pid)
        {
            Cycled = pid;
            return PlatformResult.Ok();
        }

        public bool Hide(int pid)
        {
            Hidden = pid;
            return CanHide;
        }
    }

    [Fact]
    public async Task Cycling_focuses_the_app_first_then_uses_its_current_pid()
    {
        var active = new Active(new(54, "org.example.Editor", null));
        var runner = new FakeProcessRunner();
        var launcher = new AppLauncher(runner, active);
        await launcher.OpenAppAsync("org.example.Other", cycleWindows: true);
        Assert.Null(active.Cycled);
        await launcher.OpenAppAsync("org.example.Editor", cycleWindows: true);
        Assert.Equal(54, active.Cycled);
        Assert.Null(active.Hidden);
        Assert.Single(runner.Calls);
    }

    [Fact]
    public void Cycle_order_survives_z_order_changes_and_closed_windows()
    {
        var order = WindowCycle.Order([1, 2, 3], [], 1, (a, b) => a == b);
        Assert.Equal([2, 3, 1], order);
        order = WindowCycle.Order([2, 1, 3], order, 2, (a, b) => a == b);
        Assert.Equal([3, 1, 2], order);
        order = WindowCycle.Order([3, 4, 1], order, 3, (a, b) => a == b);
        Assert.Equal([1, 4, 3], order);
    }

    [Theory]
    [InlineData("org.example.Editor", true, true)]
    [InlineData("org.example.editor", true, true)]
    [InlineData("org.example.Other", true, false)]
    [InlineData(null, true, false)]
    [InlineData("org.example.Editor", false, false)]
    public async Task Only_toggle_on_the_front_app_hides_it(string? id, bool toggle, bool hide)
    {
        var active = new Active(id is null ? null : new(71, id, null));
        var runner = new FakeProcessRunner();
        var result = await new AppLauncher(runner, active).OpenAppAsync("org.example.Editor", toggle: toggle);
        Assert.True(result.Success);
        Assert.Equal(toggle ? 1 : 0, active.Reads);
        if (hide)
        {
            Assert.Equal(71, active.Hidden);
            Assert.Empty(runner.Calls);
        }
        else
        {
            Assert.Null(active.Hidden);
            Assert.Equal(["-b", "org.example.Editor"], Assert.Single(runner.Calls).Arguments);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Paths_match_the_whole_bundle_not_only_its_name(bool same)
    {
        using var temp = new TempDirectory();
        var path = Directory.CreateDirectory(Path.Combine(temp.Path, "Editor.app")).FullName;
        var active = new Active(new(42, null, same ? path : "/Applications/Editor.app"));
        var runner = new FakeProcessRunner();
        var result = await new AppLauncher(runner, active).OpenAppAsync(path + "/", toggle: true);
        Assert.True(result.Success);
        Assert.Equal(same, active.Hidden == 42);
        if (same) Assert.Empty(runner.Calls);
        else Assert.Equal(["-a", path], Assert.Single(runner.Calls).Arguments);
    }

    [Fact]
    public async Task Failed_hide_never_reopens_the_app()
    {
        var active = new Active(new(42, "org.example.Editor", null)) { CanHide = false };
        var runner = new FakeProcessRunner();
        var result = await new AppLauncher(runner, active).OpenAppAsync("org.example.Editor", toggle: true);
        Assert.False(result.Success);
        Assert.Contains("ocultar", result.Message);
        Assert.Empty(runner.Calls);
    }

    [Fact]
    public async Task Invalid_target_or_cancellation_never_touches_the_front_app()
    {
        var active = new Active(null);
        var runner = new FakeProcessRunner();
        var launcher = new AppLauncher(runner, active);
        Assert.False((await launcher.OpenAppAsync("-b invalid", toggle: true)).Success);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            launcher.OpenAppAsync("org.example.Editor", new CancellationToken(true), toggle: true));
        Assert.Equal(0, active.Reads);
        Assert.Empty(runner.Calls);
    }
}
