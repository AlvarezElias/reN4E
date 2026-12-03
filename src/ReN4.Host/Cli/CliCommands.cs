using System.Net.Http.Headers;
using System.Text.Json;
using ReN4.Core.Model;
using ReN4.Core.Storage;
using ReN4.Core.Validation;
using ReN4.Host.Api;
using ReN4.Host.Profiles;
using ReN4.Host.Runtime;
using ReN4.Storage;

namespace ReN4.Host.Cli;

internal static class CliCommands
{
    private sealed record Data(DataPaths Paths, Ren4Database Db, UserContext User);

    // ---- run ----------------------------------------------------------------------------------

    public static async Task<int> RunAsync(ParsedArgs args, CliContext context)
    {
        if (args.Positionals.Count > 0)
        {
            return Usage(context, "\"ren4 run\" no recibe argumentos, solo opciones.");
        }

        if (!TryPort(args, out var port, out var portError))
        {
            return Usage(context, portError!);
        }

        var paths = DataPaths.Resolve(context.GetEnvironmentVariable);
        if (args.Value("user") is not null)
        {
            // An unknown user is a usage error; check it before anything is started.
            var (_, exit) = OpenData(args, context);
            if (exit != CliApp.Ok)
            {
                return exit;
            }
        }

        var options = new HostOptions { Paths = paths, Port = port, UserId = args.Value("user"), Clock = context.Clock };
        if (context.DeviceRuntime is { } deviceRuntime && !args.Flag("offline"))
        {
            options = options with { RuntimeFactory = deviceRuntime };
        }

        options = context.ConfigureHost?.Invoke(options) ?? options;

        var started = await RunningHost.StartAsync(options, context.Shutdown).ConfigureAwait(false);
        if (!started.IsSuccess)
        {
            context.Error.WriteLine(started.Error);
            return CliApp.ProblemsFound;
        }

        await using var host = started.Value!;
        if (host.Services.Runtime is EngineRuntime engine)
        {
            var engineStarted = await engine.StartAsync(context.Shutdown).ConfigureAwait(false);
            if (!engineStarted.Ok)
            {
                context.Error.WriteLine($"El motor del equipo no arrancó: {engineStarted.Message}");
            }
        }

        context.Out.WriteLine($"ren4 está escuchando en {host.BaseUri} (usuario \"{host.Services.Workspace.Current.UserId}\"). Pulsa Ctrl+C para salir.");
        if (args.Flag("no-browser"))
        {
            context.Out.WriteLine("Para abrir el editor: ren4 open");
        }
        else if (host.Services.Auth.IssueCode() is { } code && !context.Browser.TryOpen(LoginUrl(host.Port, code)))
        {
            context.Out.WriteLine("No se pudo abrir el navegador. Ejecuta \"ren4 open\".");
        }

        try
        {
            await host.WaitForShutdownAsync(context.Shutdown).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
        }

        context.Out.WriteLine("ren4 se detuvo.");
        return CliApp.Ok;
    }

    // ---- validate -----------------------------------------------------------------------------

    public static async Task<int> ValidateAsync(ParsedArgs args, CliContext context)
    {
        if (args.Positionals.Count != 1)
        {
            return Usage(context, "Indica la carpeta de un perfil o un profile.json: ren4 validate <carpeta|profile.json>");
        }

        var target = Path.GetFullPath(args.Positionals[0]);
        List<string> folders;
        if (File.Exists(target))
        {
            if (!string.Equals(Path.GetFileName(target), ProfileSchema.FileName, StringComparison.Ordinal))
            {
                return Usage(context, $"El archivo debe llamarse {ProfileSchema.FileName}; también puedes indicar la carpeta del perfil.");
            }

            folders = [Path.GetDirectoryName(target)!];
        }
        else if (Directory.Exists(target))
        {
            folders = File.Exists(Path.Combine(target, ProfileSchema.FileName))
                ? [target]
                : Directory.EnumerateDirectories(target)
                    .Where(d => File.Exists(Path.Combine(d, ProfileSchema.FileName)))
                    .Order(StringComparer.Ordinal)
                    .ToList();
        }
        else
        {
            context.Error.WriteLine($"No existe \"{args.Positionals[0]}\".");
            return CliApp.ProblemsFound;
        }

        if (folders.Count == 0)
        {
            context.Error.WriteLine($"No se encontró ningún {ProfileSchema.FileName} en \"{args.Positionals[0]}\".");
            return CliApp.ProblemsFound;
        }

        var failed = 0;
        foreach (var folder in folders)
        {
            var id = Path.GetFileName(folder);
            if (!ProfileValidator.IsValidId(id))
            {
                context.Out.WriteLine($"{id}: la carpeta no es un id de perfil válido (minúsculas, números, guion y guion bajo).");
                failed++;
                continue;
            }

            var store = new ProfileStore(new DiskProfileFileStore(Path.GetDirectoryName(folder)!));
            var load = await store.LoadAsync(id, context.Shutdown).ConfigureAwait(false);
            var errors = load.Issues.Count(i => i.Severity == IssueSeverity.Error);
            var warnings = load.Issues.Count - errors;
            context.Out.WriteLine(errors > 0
                ? $"{id}: {errors} error(es), {warnings} aviso(s)"
                : warnings > 0 ? $"{id}: correcto, con {warnings} aviso(s)" : $"{id}: correcto");
            foreach (var issue in load.Issues.OrderByDescending(i => i.Severity))
            {
                context.Out.WriteLine("  " + FormatIssue(issue));
            }

            if (errors > 0)
            {
                failed++;
            }
        }

        return failed == 0 ? CliApp.Ok : CliApp.ProblemsFound;
    }

    // ---- doctor -------------------------------------------------------------------------------

    public static Task<int> DoctorAsync(ParsedArgs args, CliContext context)
    {
        if (args.Positionals.Count > 0)
        {
            return Task.FromResult(Usage(context, "\"ren4 doctor\" no recibe argumentos."));
        }

        if (!TryPort(args, out var port, out var portError))
        {
            return Task.FromResult(Usage(context, portError!));
        }

        var paths = DataPaths.Resolve(context.GetEnvironmentVariable);
        var failures = 0;

        void Report(string level, string name, string detail)
        {
            context.Out.WriteLine($"[{level}] {name}: {detail}");
            if (level == "FALLO")
            {
                failures++;
            }
        }

        // Data folder
        if (!Directory.Exists(paths.Root))
        {
            Report("AVISO", "Carpeta de datos", $"{paths.Root} todavía no existe; se crea con \"ren4 run\".");
        }
        else
        {
            var mode = OperatingSystem.IsWindows() ? (UnixFileMode?)null : File.GetUnixFileMode(paths.Root);
            const UnixFileMode others = UnixFileMode.GroupRead | UnixFileMode.GroupWrite | UnixFileMode.GroupExecute
                | UnixFileMode.OtherRead | UnixFileMode.OtherWrite | UnixFileMode.OtherExecute;
            if (mode is { } m && (m & others) != 0)
            {
                Report("AVISO", "Carpeta de datos", $"{paths.Root} es accesible para otros usuarios del equipo; usa chmod 700.");
            }
            else
            {
                Report("OK", "Carpeta de datos", paths.Root);
            }
        }

        // Database
        if (!File.Exists(paths.DatabaseFile))
        {
            Report("AVISO", "Base de datos", "todavía no existe; se crea con \"ren4 run\".");
        }
        else
        {
            var opened = Ren4Database.Open(paths, context.Clock);
            if (opened.IsSuccess)
            {
                Report("OK", "Base de datos", $"versión del esquema {opened.Value!.SchemaVersion()}.");
            }
            else
            {
                Report("FALLO", "Base de datos", opened.Error!);
            }
        }

        // Port
        var running = RunFile.Read(paths);
        if (running is not null && RunFile.IsProcessAlive(running.Pid))
        {
            Report("OK", "Puerto", $"ren4 ya está en ejecución (PID {running.Pid}, puerto {running.Port}).");
        }
        else if (context.Doctor.IsPortFree(port))
        {
            Report("OK", "Puerto", $"{port} está libre en 127.0.0.1.");
        }
        else
        {
            Report("FALLO", "Puerto", $"{port} está ocupado por otro programa; usa --port con otro número.");
        }

        // Device (enumeration only; it is never opened)
        try
        {
            var interfaces = context.Doctor.FindDeviceInterfaces();
            if (interfaces.Count == 0)
            {
                Report("AVISO", "Equipo N4E", "no se ve el MiraBox N4E (6603:1007). Revisa el cable.");
            }
            else
            {
                Report("OK", "Equipo N4E", $"visible, {interfaces.Count} interfaz(es) HID: {string.Join("; ", interfaces)}.");
            }
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            Report("AVISO", "Equipo N4E", $"no se pudo enumerar los dispositivos USB: {e.Message}");
        }

        // StreamDock
        var processes = context.Doctor.FindStreamDockProcesses();
        if (processes.Count > 0)
        {
            Report("AVISO", "StreamDock", $"está en ejecución ({string.Join(", ", processes)}). Ciérralo: dos programas no pueden controlar el equipo a la vez.");
        }
        else
        {
            Report("OK", "StreamDock", "no está en ejecución.");
        }

        context.Out.WriteLine(failures == 0 ? "Todo en orden." : $"Se encontraron {failures} problema(s).");
        return Task.FromResult(failures == 0 ? CliApp.Ok : CliApp.ProblemsFound);
    }

    // ---- approve ------------------------------------------------------------------------------

    public static async Task<int> ApproveAsync(ParsedArgs args, CliContext context)
    {
        var selected = (args.Flag("list") ? 1 : 0) + (args.Flag("all") ? 1 : 0) + (args.Value("path") is not null ? 1 : 0);
        if (args.Positionals.Count != 1)
        {
            return Usage(context, "Indica el perfil: ren4 approve <perfil> [--list | --all | --path <puntero>]");
        }

        if (selected > 1)
        {
            return Usage(context, "Usa solo una de las opciones --list, --all o --path.");
        }

        var (data, exit) = OpenData(args, context);
        if (data is null)
        {
            return exit;
        }

        var profileId = args.Positionals[0];
        var workspace = UserWorkspace.Create(data.Db, data.User.UserId).Value!;
        var service = new ApprovalService(data.Db, workspace);

        if (args.Value("path") is { } path)
        {
            var result = await service.SetAsync(profileId, path, approve: true, context.Shutdown).ConfigureAwait(false);
            if (!result.IsOk)
            {
                return Problem(context, result);
            }

            context.Out.WriteLine($"Aprobada la acción en {path} del perfil \"{profileId}\".");
            return CliApp.Ok;
        }

        if (args.Flag("all"))
        {
            var result = await service.ApproveAllAsync(profileId, context.Shutdown).ConfigureAwait(false);
            if (!result.IsOk)
            {
                return Problem(context, result);
            }

            context.Out.WriteLine(result.Value!.Count == 0
                ? $"No hay acciones pendientes en \"{profileId}\"."
                : $"Aprobadas {result.Value.Count} acción(es) de \"{profileId}\":");
            foreach (var action in result.Value)
            {
                context.Out.WriteLine($"  {action.Path}  {action.Action.Type}  {action.Summary}");
            }

            return CliApp.Ok;
        }

        var list = await service.ListAsync(profileId, context.Shutdown).ConfigureAwait(false);
        if (!list.IsOk)
        {
            return Problem(context, list);
        }

        context.Out.WriteLine($"Acciones sensibles de \"{profileId}\" (usuario \"{data.User.UserId}\"):");
        if (list.Value!.Count == 0)
        {
            context.Out.WriteLine("  Ninguna.");
        }

        foreach (var item in list.Value)
        {
            var state = item.Approved ? "aprobada " : item.Approvable ? "pendiente" : "bloqueada";
            context.Out.WriteLine($"  [{state}] {item.Path}  {item.Type}  {item.Summary}");
        }

        if (list.Value.Any(i => !i.Approved && i.Approvable))
        {
            context.Out.WriteLine("Para aprobar: ren4 approve " + profileId + " --all  (o --path <puntero>).");
        }

        return CliApp.Ok;
    }

    // ---- open ---------------------------------------------------------------------------------

    public static async Task<int> OpenAsync(ParsedArgs args, CliContext context)
    {
        if (args.Positionals.Count > 0)
        {
            return Usage(context, "\"ren4 open\" no recibe argumentos.");
        }

        var paths = DataPaths.Resolve(context.GetEnvironmentVariable);
        if (RunFile.Read(paths) is not { } info || !RunFile.IsProcessAlive(info.Pid))
        {
            context.Error.WriteLine("ren4 no está en ejecución. Inicia el servidor con \"ren4 run\".");
            return CliApp.ProblemsFound;
        }

        string code;
        try
        {
            using var http = new HttpClient(new SocketsHttpHandler { UseProxy = false })
            {
                BaseAddress = new Uri($"http://127.0.0.1:{info.Port}"),
                Timeout = TimeSpan.FromSeconds(5),
            };
            using var body = new ByteArrayContent(JsonSerializer.SerializeToUtf8Bytes(new AuthCodeRequest(info.Secret), HostJsonContext.Default.AuthCodeRequest));
            body.Headers.ContentType = new MediaTypeHeaderValue("application/json");
            using var response = await http.PostAsync("/auth/code", body, context.Shutdown).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                context.Error.WriteLine($"ren4 rechazó la solicitud (HTTP {(int)response.StatusCode}). Reinicia con \"ren4 run\".");
                return CliApp.ProblemsFound;
            }

            var issued = JsonSerializer.Deserialize(await response.Content.ReadAsByteArrayAsync(context.Shutdown).ConfigureAwait(false), HostJsonContext.Default.AuthCodeResponse);
            code = issued?.Code ?? "";
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException)
        {
            context.Error.WriteLine($"No se pudo contactar con ren4 en el puerto {info.Port}. ¿Sigue en ejecución?");
            return CliApp.ProblemsFound;
        }

        var url = LoginUrl(info.Port, code);
        if (!context.Browser.TryOpen(url))
        {
            context.Error.WriteLine("No se pudo abrir el navegador. Abre esta dirección en menos de 60 segundos:");
            context.Out.WriteLine(url);
            return CliApp.ProblemsFound;
        }

        context.Out.WriteLine("Abriendo el editor en el navegador.");
        return CliApp.Ok;
    }

    // ---- users --------------------------------------------------------------------------------

    public static Task<int> UsersAsync(ParsedArgs args, CliContext context)
    {
        var paths = DataPaths.Resolve(context.GetEnvironmentVariable);
        var opened = Ren4Database.Open(paths, context.Clock);
        if (!opened.IsSuccess)
        {
            context.Error.WriteLine(opened.Error);
            return Task.FromResult(CliApp.ProblemsFound);
        }

        var db = opened.Value!;
        db.Users.EnsureOwner(Environment.UserName);
        var subcommand = args.Positionals.Count == 0 ? "list" : args.Positionals[0];

        switch (subcommand)
        {
            case "list" when args.Positionals.Count <= 1:
                var active = db.AppState.GetActiveUserId();
                foreach (var user in db.Users.List())
                {
                    context.Out.WriteLine($"{(user.Id == active ? "*" : " ")} {user.Id}  {user.DisplayName}");
                }

                return Task.FromResult(CliApp.Ok);

            case "add" when args.Positionals.Count >= 3:
                var created = db.Users.Create(args.Positionals[1], string.Join(' ', args.Positionals.Skip(2)));
                if (!created.IsSuccess)
                {
                    context.Error.WriteLine(created.Error);
                    return Task.FromResult(CliApp.UsageError);
                }

                context.Out.WriteLine($"Usuario \"{created.Value!.Id}\" creado ({created.Value.DisplayName}).");
                return Task.FromResult(CliApp.Ok);

            default:
                return Task.FromResult(Usage(context, "Uso: ren4 users [list] | ren4 users add <id> <nombre>"));
        }
    }

    // ---- helpers ------------------------------------------------------------------------------

    private static (Data? Data, int ExitCode) OpenData(ParsedArgs args, CliContext context)
    {
        var paths = DataPaths.Resolve(context.GetEnvironmentVariable);
        var opened = Ren4Database.Open(paths, context.Clock);
        if (!opened.IsSuccess)
        {
            context.Error.WriteLine(opened.Error);
            return (null, CliApp.ProblemsFound);
        }

        var db = opened.Value!;
        db.Users.EnsureOwner(Environment.UserName);
        var user = UserContext.Resolve(db, args.Value("user"));
        if (!user.IsSuccess)
        {
            context.Error.WriteLine(user.Error);
            return (null, CliApp.UsageError);
        }

        return (new Data(paths, db, user.Value!), CliApp.Ok);
    }

    private static bool TryPort(ParsedArgs args, out int port, out string? error)
    {
        port = HostOptions.DefaultPort;
        error = null;
        if (args.Value("port") is not { } text)
        {
            return true;
        }

        if (int.TryParse(text, out port) && port is >= 0 and <= 65535)
        {
            return true;
        }

        error = $"El puerto \"{text}\" no es válido: usa un número entre 1 y 65535.";
        return false;
    }

    private static int Usage(CliContext context, string message)
    {
        context.Error.WriteLine(message);
        return CliApp.UsageError;
    }

    private static int Problem<T>(CliContext context, ServiceResult<T> result)
    {
        context.Error.WriteLine(result.Message);
        foreach (var issue in result.Issues ?? [])
        {
            context.Error.WriteLine("  " + FormatIssue(issue));
        }

        return CliApp.ProblemsFound;
    }

    private static string FormatIssue(ValidationIssue issue) =>
        $"{(issue.Severity == IssueSeverity.Error ? "error" : "aviso")} {(issue.Path.Length == 0 ? "(perfil)" : issue.Path)}: {issue.Message}";

    private static string LoginUrl(int port, string code) =>
        $"http://127.0.0.1:{port}/auth?code={Uri.EscapeDataString(code)}";
}
