using System.Runtime.InteropServices;

namespace ReN4.Host;

/// <summary>
/// Signals that mean "stop now, cleanly". SIGHUP is what a terminal sends when its tab or window is closed, so
/// it must close the host like Ctrl+C does: give the device back and remove <c>run/host.json</c>.
/// </summary>
public static class ShutdownSignals
{
    public static IReadOnlyList<PosixSignal> Handled { get; } = [PosixSignal.SIGHUP, PosixSignal.SIGQUIT, PosixSignal.SIGTERM];

    /// <summary>Cancels <paramref name="shutdown"/> when any handled signal arrives. Dispose the result to unregister.</summary>
    public static IDisposable Register(CancellationTokenSource shutdown)
    {
        var registrations = new List<PosixSignalRegistration>();
        foreach (var signal in Handled)
        {
            registrations.Add(PosixSignalRegistration.Create(signal, context => Handle(context, shutdown)));
        }

        return new Registrations(registrations);
    }

    internal static void Handle(PosixSignalContext context, CancellationTokenSource shutdown)
    {
        // The first signal asks for a clean close (Cancel stops the runtime from ending the process meanwhile). A second
        // one means the close is stuck, so it is left to end the process.
        context.Cancel = !shutdown.IsCancellationRequested;
        try
        {
            shutdown.Cancel();
        }
        catch (ObjectDisposedException)
        {
        }
    }

    private sealed class Registrations(List<PosixSignalRegistration> items) : IDisposable
    {
        public void Dispose()
        {
            foreach (var item in items)
            {
                item.Dispose();
            }
        }
    }
}
