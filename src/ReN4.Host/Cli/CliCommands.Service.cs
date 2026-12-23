using ReN4.Host.Service;
using ReN4.Storage;

namespace ReN4.Host.Cli;

internal static partial class CliCommands
{
    private const int AppStartAttempts = 80;

    public static async Task<int> ServiceAsync(ParsedArgs args, CliContext context)
    {
        if (args.Positionals is not [var action])
        {
            return Usage(context, "Indica una acción: ren4 service <install|uninstall|start|stop|status>");
        }

        var service = new LaunchAgentService(context.Service, DataPaths.Resolve(context.GetEnvironmentVariable));
        var token = context.Shutdown;
        string? error;
        string done;
        switch (action)
        {
            case "install":
                error = await service.InstallAsync(token).ConfigureAwait(false);
                done = "reN4 queda en ejecución y arrancará al iniciar sesión.";
                break;
            case "uninstall":
                error = await service.UninstallAsync(token).ConfigureAwait(false);
                done = "Se quitó el inicio automático. Tus perfiles no se tocan.";
                break;
            case "start":
                error = await service.StartAsync(token).ConfigureAwait(false);
                done = "reN4 se está iniciando.";
                break;
            case "stop":
                error = await service.StopAsync(token).ConfigureAwait(false);
                done = "reN4 detenido hasta que lo inicies o vuelvas a iniciar sesión.";
                break;
            case "status":
                var status = await service.StatusAsync(token).ConfigureAwait(false);
                context.Out.WriteLine("Inicio automático: " + (status.Installed ? "instalado" : "no instalado"));
                context.Out.WriteLine("Servicio: " + (status.Pid is { } pid ? $"en ejecución (PID {pid})" : status.Loaded ? "cargado, sin proceso" : "detenido"));
                return CliApp.Ok;
            default:
                return Usage(context, $"Acción desconocida: {action}. Usa install, uninstall, start, stop o status.");
        }

        if (error is not null)
        {
            context.Error.WriteLine(error);
            return CliApp.ProblemsFound;
        }

        context.Out.WriteLine(done);
        return CliApp.Ok;
    }

    /// <summary>What opening <c>ren4.app</c> does: make sure the service runs, then show the editor.</summary>
    public static async Task<int> AppAsync(ParsedArgs args, CliContext context)
    {
        if (args.Positionals.Count > 0)
        {
            return Usage(context, "\"ren4 app\" no recibe argumentos.");
        }

        var paths = DataPaths.Resolve(context.GetEnvironmentVariable);
        var token = context.Shutdown;
        if (!IsRunning(paths))
        {
            var service = new LaunchAgentService(context.Service, paths);
            var error = service.IsCurrent()
                ? await service.StartAsync(token).ConfigureAwait(false)
                : await service.InstallAsync(token).ConfigureAwait(false);

            for (var attempt = 0; error is null && !IsRunning(paths); attempt++)
            {
                if (attempt == AppStartAttempts)
                {
                    error = "reN4 no llegó a arrancar. Revisa el registro en " + paths.LogsDirectory + ".";
                    break;
                }

                await context.Service.DelayAsync(TimeSpan.FromMilliseconds(250), token).ConfigureAwait(false);
            }

            if (error is not null)
            {
                context.Error.WriteLine(error);
                await context.Service.AlertAsync(error, token).ConfigureAwait(false);
                return CliApp.ProblemsFound;
            }
        }

        var exit = await OpenAsync(args, context).ConfigureAwait(false);
        if (exit != CliApp.Ok)
        {
            await context.Service.AlertAsync("No se pudo abrir el editor. Revisa el registro en " + paths.LogsDirectory + ".", token).ConfigureAwait(false);
        }

        return exit;
    }

    private static bool IsRunning(DataPaths paths) => RunFile.Read(paths) is { } info && RunFile.IsAlive(info);
}
