using ReN4.Host.Cli;

// `dotnet ren4.dll <command>`; see `ren4 --help`.
using var shutdown = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    shutdown.Cancel();
};

using var terminate = System.Runtime.InteropServices.PosixSignalRegistration.Create(
    System.Runtime.InteropServices.PosixSignal.SIGTERM,
    context =>
    {
        context.Cancel = true;
        shutdown.Cancel();
    });

return await CliApp.RunAsync(args, new CliContext
{
    Out = Console.Out,
    Error = Console.Error,
    Shutdown = shutdown.Token,
    DeviceRuntime = services => ReN4.Host.Runtime.EngineRuntime.Create(services, Console.Out),
}).ConfigureAwait(false);
