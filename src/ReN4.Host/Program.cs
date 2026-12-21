using ReN4.Host.Cli;

// `dotnet ren4.dll <command>`; see `ren4 --help`.
using var shutdown = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    shutdown.Cancel();
};

using var signals = ReN4.Host.ShutdownSignals.Register(shutdown);

return await CliApp.RunAsync(args, new CliContext
{
    Out = Console.Out,
    Error = Console.Error,
    Shutdown = shutdown.Token,
    DeviceRuntime = services => ReN4.Host.Runtime.EngineRuntime.Create(services, Console.Out),
}).ConfigureAwait(false);
