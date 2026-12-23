using System.Runtime.InteropServices;
using ReN4.Core.Runtime;
using ReN4.Host.Cli;

namespace ReN4.Host.Service;

internal sealed class MenuBar(CancellationTokenSource shutdown)
{
    private const string Library = "@executable_path/libren4menu.dylib";
    private readonly Lock _gate = new();
    private RunningHost? _host;
    private IBrowserLauncher? _browser;

    internal void Attach(RunningHost host, IBrowserLauncher browser)
    {
        lock (_gate)
        {
            _host = host;
            _browser = browser;
        }
    }

    internal void Detach()
    {
        lock (_gate)
        {
            _host = null;
            _browser = null;
        }
    }

    internal static string ProfileTitle(RuntimeStatus status)
    {
        if (status.ActiveProfileId is not { } id)
        {
            return "Sin perfil activo";
        }

        var name = status.Profiles.FirstOrDefault(p => p.Id == id)?.Name;
        return "Perfil activo: " + (string.IsNullOrWhiteSpace(name) ? id : name);
    }

    internal string Title()
    {
        lock (_gate)
        {
            return _host is null ? "Iniciando reN4…" : ProfileTitle(_host.Services.Runtime.GetStatus());
        }
    }

    internal bool OpenEditor()
    {
        lock (_gate)
        {
            return _host?.Services.Auth.IssueCode() is { } code
                && _browser!.TryOpen(CliCommands.LoginUrl(_host.Port, code));
        }
    }

    internal void Quit() => shutdown.Cancel();

    // AppKit owns the main thread until the host has finished releasing the device.
    internal Task<int> Run(Func<Task<int>> start)
    {
        var task = Task.Run(async () =>
        {
            try
            {
                return await start().ConfigureAwait(false);
            }
            finally
            {
                ren4_stop_menu();
            }
        });
        ren4_run_menu(Refresh, Open, RequestQuit);
        return task;
    }

    // Exceptions must never cross the native callback boundary.
    private void Refresh(nint item)
    {
        try { ren4_set_profile(item, Title()); }
        catch (Exception e) { Console.Error.WriteLine(e.Message); }
    }

    private int Open()
    {
        try { return OpenEditor() ? 1 : 0; }
        catch (Exception e) { Console.Error.WriteLine(e.Message); return 0; }
    }

    private void RequestQuit()
    {
        try { Quit(); }
        catch (Exception e) { Console.Error.WriteLine(e.Message); }
    }

    private delegate void RefreshCallback(nint item);
    private delegate int OpenCallback();
    private delegate void QuitCallback();

    [DllImport(Library)]
    private static extern void ren4_run_menu(RefreshCallback refresh, OpenCallback open, QuitCallback quit);

    [DllImport(Library)]
    private static extern void ren4_set_profile(nint item, [MarshalAs(UnmanagedType.LPUTF8Str)] string title);

    [DllImport(Library)]
    private static extern void ren4_stop_menu();
}
