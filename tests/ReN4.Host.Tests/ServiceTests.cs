using ReN4.Host.Cli;
using ReN4.Host.Service;
using ReN4.Storage;

namespace ReN4.Host.Tests;

public sealed class ServiceTests : IDisposable
{
    private const string Executable = "/Apps & más/ren4.app/Contents/MacOS/ren4";
    private readonly string _root = Directory.CreateTempSubdirectory("ren4-service-").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private sealed class FakeEnvironment(string agents) : IServiceEnvironment
    {
        public string LaunchAgentsDirectory => agents;
        public string? ExecutablePath { get; init; } = Executable;
        public uint UserId => 501;
        public bool Loaded { get; set; }
        public int BootstrapFailures { get; set; }
        public List<string> Calls { get; } = [];
        public List<string> Alerts { get; } = [];
        public Action? OnDelay { get; init; }

        public Task<(int ExitCode, string Output)> LaunchctlAsync(IReadOnlyList<string> arguments, CancellationToken cancellationToken)
        {
            Calls.Add(string.Join(' ', arguments));
            switch (arguments[0])
            {
                case "print":
                    return Task.FromResult(Loaded ? (0, "\tstate = running\n\tpid = 42\n") : (113, "not found"));
                case "bootstrap" when BootstrapFailures > 0:
                    BootstrapFailures--;
                    return Task.FromResult((5, "Input/output error"));
                case "bootstrap":
                    Loaded = true;
                    break;
                case "bootout":
                    Loaded = false;
                    break;
            }

            return Task.FromResult((0, ""));
        }

        public Task DelayAsync(TimeSpan delay, CancellationToken cancellationToken)
        {
            OnDelay?.Invoke();
            return Task.CompletedTask;
        }

        public Task AlertAsync(string message, CancellationToken cancellationToken)
        {
            Alerts.Add(message);
            return Task.CompletedTask;
        }
    }

    private FakeEnvironment Environment_() => new(Path.Combine(_root, "LaunchAgents"));

    private LaunchAgentService Service(FakeEnvironment environment) => new(environment, DataPaths.FromRoot(Path.Combine(_root, "data")));

    private async Task<(int Exit, string Out, string Error)> Run(FakeEnvironment environment, params string[] args)
    {
        var output = new StringWriter();
        var error = new StringWriter();
        var exit = await CliApp.RunAsync(args, new CliContext
        {
            Out = output,
            Error = error,
            Service = environment,
            GetEnvironmentVariable = name => name == "REN4_HOME" ? Path.Combine(_root, "data") : null,
        });
        return (exit, output.ToString(), error.ToString());
    }

    [Fact]
    public async Task Install_writes_an_escaped_agent_and_loads_it()
    {
        var environment = Environment_();

        Assert.Null(await Service(environment).InstallAsync(CancellationToken.None));

        var plist = await File.ReadAllTextAsync(Service(environment).PlistPath);
        Assert.Contains("<string>/Apps &amp; más/ren4.app/Contents/MacOS/ren4</string>", plist);
        Assert.Contains("<string>--no-browser</string>", plist);
        Assert.Contains("<key>AssociatedBundleIdentifiers</key><array><string>io.github.alvarezelias.ren4</string></array>", plist);
        Assert.Contains("<key>SuccessfulExit</key><false/>", plist);
        Assert.Contains($"bootstrap gui/501 {Service(environment).PlistPath}", environment.Calls);
        Assert.True(Service(environment).IsCurrent());
    }

    [Fact]
    public async Task Install_is_refused_outside_the_app_bundle()
    {
        var environment = new FakeEnvironment(Path.Combine(_root, "LaunchAgents")) { ExecutablePath = "/opt/homebrew/bin/dotnet" };

        var error = await Service(environment).InstallAsync(CancellationToken.None);

        Assert.Contains("ren4.app", error);
        Assert.False(File.Exists(Service(environment).PlistPath));
        Assert.Empty(environment.Calls);
    }

    [Fact]
    public async Task Install_retries_while_the_previous_job_is_still_leaving()
    {
        var environment = Environment_();
        environment.BootstrapFailures = 3;

        Assert.Null(await Service(environment).InstallAsync(CancellationToken.None));
        Assert.Equal(4, environment.Calls.Count(c => c.StartsWith("bootstrap", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task Install_reports_what_macOS_answered_when_it_never_loads()
    {
        var environment = Environment_();
        environment.BootstrapFailures = 100;

        Assert.Contains("Input/output error", await Service(environment).InstallAsync(CancellationToken.None));
    }

    [Fact]
    public async Task Status_stop_and_uninstall_follow_the_agent()
    {
        var environment = Environment_();
        await Service(environment).InstallAsync(CancellationToken.None);

        var running = await Run(environment, "service", "status");
        Assert.Contains("PID 42", running.Out);

        Assert.Equal(CliApp.Ok, (await Run(environment, "service", "stop")).Exit);
        Assert.True(File.Exists(Service(environment).PlistPath));
        Assert.Contains("detenido", (await Run(environment, "service", "status")).Out);

        Assert.Equal(CliApp.Ok, (await Run(environment, "service", "uninstall")).Exit);
        Assert.False(File.Exists(Service(environment).PlistPath));
    }

    [Fact]
    public async Task Start_without_installing_is_an_error()
    {
        var result = await Run(Environment_(), "service", "start");

        Assert.Equal(CliApp.ProblemsFound, result.Exit);
        Assert.Contains("no está instalado", result.Error);
    }

    [Theory]
    [InlineData("service")]
    [InlineData("service", "reiniciar")]
    public async Task Unknown_or_missing_action_is_a_usage_error(params string[] args) =>
        Assert.Equal(CliApp.UsageError, (await Run(Environment_(), args)).Exit);

    [Fact]
    public async Task Opening_the_app_installs_the_service_and_tells_when_it_never_starts()
    {
        var environment = Environment_();

        var result = await Run(environment, "app");

        Assert.Equal(CliApp.ProblemsFound, result.Exit);
        Assert.True(File.Exists(Service(environment).PlistPath));
        Assert.Contains("no llegó a arrancar", Assert.Single(environment.Alerts));
    }

    [Fact]
    public void A_run_file_older_than_the_process_that_took_its_pid_is_stale()
    {
        var mine = new Api.RunInfo(1, System.Environment.ProcessId, "s", DateTimeOffset.UtcNow);

        Assert.True(RunFile.IsAlive(mine));
        Assert.False(RunFile.IsAlive(mine with { StartedAt = DateTimeOffset.UtcNow.AddDays(-30) }));
    }

    [Fact]
    public void The_editor_is_served_from_Resources_inside_the_bundle()
    {
        var program = Directory.CreateDirectory(Path.Combine(_root, "Contents", "MacOS")).FullName;
        var resources = Directory.CreateDirectory(Path.Combine(_root, "Contents", "Resources", "wwwroot")).FullName;

        Assert.Equal(resources, RunningHost.DefaultWebRoot(program));
    }
}
