using ReN4.Host.Service;
using ReN4.Host.Cli;

// `dotnet ren4.dll <command>`; see `ren4 --help`.
using var shutdown = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    shutdown.Cancel();
};

using var signals = ReN4.Host.ShutdownSignals.Register(shutdown);

// Finder and Spotlight start the app without arguments.
var bundled = OperatingSystem.IsMacOS() && Environment.ProcessPath is { } path && LaunchAgentService.IsInsideBundle(path);
if (bundled && args.Length == 0)
{
    args = ["app"];
}

var menu = bundled && args is ["run", ..] ? new MenuBar(shutdown) : null;
var context = new CliContext
{
    Menu = menu,
    Out = Console.Out,
    Error = Console.Error,
    Shutdown = shutdown.Token,
    DeviceRuntime = services => ReN4.Host.Runtime.EngineRuntime.Create(services, Console.Out),
};

Task<int> Start() => CliApp.RunAsync(args, context);
return await (menu is null ? Start() : menu.Run(Start)).ConfigureAwait(false);
