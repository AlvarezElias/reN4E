using System.Net.Http.Headers;
using System.Text.Json;
using ReN4.Core.Model;
using ReN4.Core.Storage;
using ReN4.Core.Validation;
using ReN4.Host.Api;
using ReN4.Interchange;
using ReN4.Interchange.StreamDock;
using ReN4.Platform.MacOS;
using ReN4.Host.Profiles;
using ReN4.Host.Runtime;
using ReN4.Storage;

namespace ReN4.Host.Cli;

internal static partial class CliCommands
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

        var options = new HostOptions { Paths = paths, Port = port, UserId = args.Value("user"), Clock = context.Clock, FileLog = true };
        if (context.DeviceRuntime is { } deviceRuntime && !args.Flag("offline"))
        {
            options = options with { RuntimeFactory = deviceRuntime };
        }

        options = context.ConfigureHost?.Invoke(options) ?? options;

        StorageResult<RunningHost> started;
        try
        {
            started = await RunningHost.StartAsync(options, context.Shutdown).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // Closed while starting: nothing is left running, so there is nothing to report.
            return CliApp.Ok;
        }

        if (!started.IsSuccess)
        {
            Say(context.Error, started.Error);
            return CliApp.ProblemsFound;
        }

        await using var host = started.Value!;
        if (host.Services.Runtime is EngineRuntime engine)
        {
            try
            {
                var engineStarted = await engine.StartAsync(context.Shutdown).ConfigureAwait(false);
                if (!engineStarted.Ok)
                {
                    Say(context.Error, $"El motor del equipo no arrancó: {engineStarted.Message}");
                }
            }
            catch (OperationCanceledException)
            {
                // Closed while the engine was still starting.
            }
        }

        if (context.Shutdown.IsCancellationRequested)
        {
            // Nobody is left to read the address, and opening the browser now would only show a dead page.
            Say(context, "ren4 se detuvo.");
            return CliApp.Ok;
        }

        Say(context, $"ren4 está escuchando en {host.BaseUri} (usuario \"{host.Services.Workspace.Current.UserId}\"). Pulsa Ctrl+C para salir.");
        if (args.Flag("no-browser"))
        {
            Say(context, "Para abrir el editor: ren4 open");
        }
        else if (host.Services.Auth.IssueCode() is { } code && !context.Browser.TryOpen(LoginUrl(host.Port, code)))
        {
            Say(context, "No se pudo abrir el navegador. Ejecuta \"ren4 open\".");
        }

        context.Menu?.Attach(host, context.Browser);
        try
        {
            await host.WaitForShutdownAsync(context.Shutdown).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
        }
        finally
        {
            context.Menu?.Detach();
        }

        Say(context, "ren4 se detuvo.");
        return CliApp.Ok;
    }

    /// <summary>Writes to the console unless it is gone: a closed terminal tab must not break the shutdown.</summary>
    private static void Say(CliContext context, string? text) => Say(context.Out, text);

    private static void Say(TextWriter writer, string? text)
    {
        try
        {
            writer.WriteLine(text);
        }
        catch (Exception e) when (e is IOException or ObjectDisposedException or UnauthorizedAccessException)
        {
        }
    }

    // ---- validate -----------------------------------------------------------------------------

    public static async Task<int> ValidateAsync(ParsedArgs args, CliContext context)
    {
        if (args.Positionals.Count != 1)
        {
            return Usage(context, "Indica la carpeta de un perfil o un profile.json: ren4 validate <carpeta|profile.json>");
        }

        var json = args.Flag("json");
        var problems = new List<CliIssue>();
        int Missing(string message)
        {
            if (json)
            {
                problems.Add(new("", IssueCodes.FileNotFound, "error", message));
                context.Out.WriteLine(JsonSerializer.Serialize(problems, CliJson.Default.ListCliIssue));
            }
            else context.Error.WriteLine(message);
            return CliApp.ProblemsFound;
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
            return Missing($"No existe \"{args.Positionals[0]}\".");
        }

        if (folders.Count == 0)
        {
            return Missing($"No se encontró ningún {ProfileSchema.FileName} en \"{args.Positionals[0]}\".");
        }

        var failed = 0;
        foreach (var folder in folders)
        {
            var id = Path.GetFileName(folder);
            if (!ProfileValidator.IsValidId(id))
            {
                var message = $"{id}: la carpeta no es un id de perfil válido (minúsculas, números, guion y guion bajo).";
                if (json) problems.Add(new("/id", IssueCodes.IdInvalid, "error", message));
                else context.Out.WriteLine(message);
                failed++;
                continue;
            }

            var store = new ProfileStore(new DiskProfileFileStore(Path.GetDirectoryName(folder)!));
            var load = await store.LoadAsync(id, context.Shutdown).ConfigureAwait(false);
            var errors = load.Issues.Count(i => i.Severity == IssueSeverity.Error);
            if (json)
            {
                problems.AddRange(load.Issues.Select(i => new CliIssue(i.Path, i.Code,
                    i.Severity == IssueSeverity.Error ? "error" : "warning",
                    folders.Count > 1 ? $"{id}: {i.Message}" : i.Message)));
            }
            else
            {
                var warnings = load.Issues.Count - errors;
                context.Out.WriteLine(errors > 0
                    ? $"{id}: {errors} error(es), {warnings} aviso(s)"
                    : warnings > 0 ? $"{id}: correcto, con {warnings} aviso(s)" : $"{id}: correcto");
                foreach (var issue in load.Issues.OrderByDescending(i => i.Severity))
                {
                    context.Out.WriteLine("  " + FormatIssue(issue));
                }
            }

            if (errors > 0)
            {
                failed++;
            }
        }

        if (json) context.Out.WriteLine(JsonSerializer.Serialize(problems, CliJson.Default.ListCliIssue));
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

        // Log file
        Report("OK", "Registro", Path.Combine(paths.LogsDirectory, Logging.FileLoggerProvider.FileName));

        // Port
        var running = RunFile.Read(paths);
        if (running is not null && RunFile.IsAlive(running))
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

        ReportPermissions(context, Report);

        context.Out.WriteLine(failures == 0 ? "Todo en orden." : $"Se encontraron {failures} problema(s).");
        return Task.FromResult(failures == 0 ? CliApp.Ok : CliApp.ProblemsFound);
    }

    private static void ReportPermissions(CliContext context, Action<string, string, string> report)
    {
        context.Out.WriteLine("Permisos de macOS (son de la app desde la que ejecutas ren4, por ejemplo Terminal; doctor solo los lee, nunca los pide):");
        PermissionsReportResult? result;
        try
        {
            result = context.Doctor.CheckPermissions();
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            report("AVISO", "Permisos", $"no se pudieron comprobar: {e.Message}");
            return;
        }

        if (result is null)
        {
            report("AVISO", "Permisos", "no se pueden comprobar fuera de macOS.");
            return;
        }

        foreach (var permission in result.Permissions)
        {
            if (permission.Status == PermissionStatus.Granted)
            {
                report("OK", permission.Name, "concedido.");
                continue;
            }

            var state = permission.Status switch
            {
                PermissionStatus.Denied => "falta.",
                PermissionStatus.NotDetermined => "macOS lo pedirá la primera vez que se use.",
                _ => "no se puede comprobar ahora.",
            };
            report("AVISO", permission.Name, $"{state} {permission.Explanation}" + (permission.Remedy is null ? "" : $" Qué hacer: {permission.Remedy}"));
        }

        foreach (var tool in result.Tools)
        {
            if (tool.Exists)
            {
                report("OK", $"Herramienta {tool.Path}", $"está ({tool.UsedFor}).");
            }
            else
            {
                report("AVISO", $"Herramienta {tool.Path}", $"no está; hace falta para {tool.UsedFor}.");
            }
        }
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

        var profileId = args.Positionals[0];
        var paths = DataPaths.Resolve(context.GetEnvironmentVariable);

        // With ren4 running, the change goes through its API so the engine reloads the profile right away.
        // Anything else (no host, or another user than the one it serves) writes to the database directly.
        HostClient? client = null;
        if (RunFile.Read(paths) is { } info && RunFile.IsAlive(info))
        {
            var (connected, connectError) = await HostClient.ConnectAsync(info, RunFile.FilePath(paths), context.Shutdown).ConfigureAwait(false);
            if (connected is null)
            {
                context.Error.WriteLine(connectError);
                return CliApp.ProblemsFound;
            }

            if (args.Value("user") is { } wanted && wanted != connected.UserId)
            {
                await connected.DisposeAsync().ConfigureAwait(false);
            }
            else
            {
                client = connected;
            }
        }

        await using var _ = client;
        IApprovalBackend backend;
        if (client is not null)
        {
            backend = new RemoteApprovals(client);
        }
        else
        {
            var (data, exit) = OpenData(args, context);
            if (data is null)
            {
                return exit;
            }

            backend = new DirectApprovals(new ApprovalService(data.Db, UserWorkspace.Create(data.Db, data.User.UserId).Value!), data.User.UserId);
        }

        if (args.Value("path") is { } path)
        {
            var result = await backend.SetAsync(profileId, path, context.Shutdown).ConfigureAwait(false);
            if (!result.IsOk)
            {
                return Problem(context, result);
            }

            context.Out.WriteLine($"Aprobada la acción en {path} del perfil \"{profileId}\".");
            return CliApp.Ok;
        }

        if (args.Flag("all"))
        {
            var result = await backend.ApproveAllAsync(profileId, context.Shutdown).ConfigureAwait(false);
            if (!result.IsOk)
            {
                return Problem(context, result);
            }

            context.Out.WriteLine(result.Value!.Count == 0
                ? $"No hay acciones pendientes en \"{profileId}\"."
                : $"Aprobadas {result.Value.Count} acción(es) de \"{profileId}\":");
            foreach (var action in result.Value)
            {
                context.Out.WriteLine($"  {action.Path}  {action.Type}  {action.Summary}");
            }

            return CliApp.Ok;
        }

        var list = await backend.ListAsync(profileId, context.Shutdown).ConfigureAwait(false);
        if (!list.IsOk)
        {
            return Problem(context, list);
        }

        context.Out.WriteLine($"Acciones sensibles de \"{profileId}\" (usuario \"{backend.UserId}\"):");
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

    private interface IApprovalBackend
    {
        string UserId { get; }

        Task<ServiceResult<IReadOnlyList<ApprovalItem>>> ListAsync(string profileId, CancellationToken ct);

        Task<ServiceResult<bool>> SetAsync(string profileId, string path, CancellationToken ct);

        /// <summary>Approves what was pending and returns it.</summary>
        Task<ServiceResult<IReadOnlyList<ApprovalItem>>> ApproveAllAsync(string profileId, CancellationToken ct);
    }

    private sealed class DirectApprovals(ApprovalService service, string userId) : IApprovalBackend
    {
        public string UserId => userId;

        public Task<ServiceResult<IReadOnlyList<ApprovalItem>>> ListAsync(string profileId, CancellationToken ct) =>
            service.ListAsync(profileId, ct);

        public Task<ServiceResult<bool>> SetAsync(string profileId, string path, CancellationToken ct) =>
            service.SetAsync(profileId, path, approve: true, ct);

        public async Task<ServiceResult<IReadOnlyList<ApprovalItem>>> ApproveAllAsync(string profileId, CancellationToken ct)
        {
            var result = await service.ApproveAllAsync(profileId, ct).ConfigureAwait(false);
            if (!result.IsOk)
            {
                return ServiceResult<IReadOnlyList<ApprovalItem>>.Fail(result.Status, result.Message!, result.Issues);
            }

            IReadOnlyList<ApprovalItem> items = result.Value!
                .Select(a => new ApprovalItem(a.Path, a.PageId, a.Control, a.Slot, a.Action.Type, a.Summary, Approved: true, a.Approvable))
                .ToList();
            return ServiceResult<IReadOnlyList<ApprovalItem>>.Ok(items);
        }
    }

    private sealed class RemoteApprovals(HostClient client) : IApprovalBackend
    {
        public string UserId => client.UserId;

        private static ServiceResult<T>? CheckId<T>(string profileId) =>
            ProfileValidator.IsValidId(profileId)
                ? null
                : ServiceResult<T>.Fail(ServiceStatus.NotFound, $"No existe el perfil \"{profileId}\".");

        public Task<ServiceResult<IReadOnlyList<ApprovalItem>>> ListAsync(string profileId, CancellationToken ct) =>
            CheckId<IReadOnlyList<ApprovalItem>>(profileId) is { } invalid ? Task.FromResult(invalid) : client.GetAsync($"/api/profiles/{Uri.EscapeDataString(profileId)}/approvals", HostJsonContext.Default.IReadOnlyListApprovalItem, ct);

        public async Task<ServiceResult<bool>> SetAsync(string profileId, string path, CancellationToken ct)
        {
            if (CheckId<bool>(profileId) is { } invalid)
            {
                return invalid;
            }

            var body = JsonSerializer.SerializeToUtf8Bytes(new ApprovalRequest(profileId, path), HostJsonContext.Default.ApprovalRequest);
            var result = await client.PostAsync("/api/approvals", body, HostJsonContext.Default.ApprovalChangeResponse, ct).ConfigureAwait(false);
            return result.IsOk
                ? ServiceResult<bool>.Ok(true)
                : ServiceResult<bool>.Fail(result.Status, result.Message!, result.Issues);
        }

        public async Task<ServiceResult<IReadOnlyList<ApprovalItem>>> ApproveAllAsync(string profileId, CancellationToken ct)
        {
            var list = await ListAsync(profileId, ct).ConfigureAwait(false);
            if (!list.IsOk)
            {
                return list;
            }

            IReadOnlyList<ApprovalItem> pending = list.Value!.Where(i => !i.Approved && i.Approvable).ToList();
            var done = new List<string>();
            foreach (var item in pending)
            {
                var set = await SetAsync(profileId, item.Path, ct).ConfigureAwait(false);
                if (!set.IsOk)
                {
                    var progress = done.Count == 0
                        ? " No se aprobó ninguna acción."
                        : $" Quedaron aprobadas antes del fallo ({done.Count} de {pending.Count}): {string.Join(", ", done)}.";
                    return ServiceResult<IReadOnlyList<ApprovalItem>>.Fail(set.Status, set.Message + progress, set.Issues);
                }

                done.Add(item.Path);
            }

            return ServiceResult<IReadOnlyList<ApprovalItem>>.Ok(pending);
        }
    }

    // ---- open ---------------------------------------------------------------------------------

    public static async Task<int> OpenAsync(ParsedArgs args, CliContext context)
    {
        if (args.Positionals.Count > 0)
        {
            return Usage(context, "\"ren4 open\" no recibe argumentos.");
        }

        var paths = DataPaths.Resolve(context.GetEnvironmentVariable);
        if (RunFile.Read(paths) is not { } info || !RunFile.IsAlive(info))
        {
            context.Error.WriteLine("ren4 no está en ejecución. Inicia el servidor con \"ren4 run\".");
            return CliApp.ProblemsFound;
        }

        string code;
        try
        {
            using var http = HostClient.CreateHttp(info.Port);
            var (issued, error) = await HostClient.RequestCodeAsync(http, info.Secret, context.Shutdown).ConfigureAwait(false);
            if (issued is null)
            {
                context.Error.WriteLine(error + HostClient.StaleHint(info, RunFile.FilePath(paths)));
                return CliApp.ProblemsFound;
            }

            code = issued;
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException)
        {
            context.Error.WriteLine($"No se pudo contactar con ren4 en el puerto {info.Port}. ¿Sigue en ejecución?" + HostClient.StaleHint(info, RunFile.FilePath(paths)));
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

    // ---- import -------------------------------------------------------------------------------

    public static async Task<int> ImportAsync(ParsedArgs args, CliContext context)
    {
        const string usage = "Uso: ren4 import streamdock <carpeta> [--dry-run] [--all] [--replace] | ren4 import ren4 <archivo.ren4> [--dry-run] | ren4 import json <archivo> [--replace] [--dry-run]";
        if (args.Positionals.Count != 2 || args.Positionals[0] is not ("streamdock" or "ren4" or "json"))
        {
            return Usage(context, usage);
        }

        var kind = args.Positionals[0];
        var source = Path.GetFullPath(args.Positionals[1]);
        var dryRun = args.Flag("dry-run");
        if (kind == "ren4" && (args.Flag("all") || args.Flag("replace")))
        {
            return Usage(context, "--all y --replace solo sirven con \"ren4 import streamdock\".");
        }

        var exists = kind == "streamdock" ? Directory.Exists(source) : File.Exists(source);
        if (!exists)
        {
            context.Error.WriteLine(kind == "streamdock"
                ? $"No existe la carpeta \"{args.Positionals[1]}\"."
                : $"No existe el archivo \"{args.Positionals[1]}\".");
            return CliApp.ProblemsFound;
        }

        if (kind == "json" && args.Flag("all")) return Usage(context, "--all solo sirve con StreamDock.");
        JsonImportRequest? request = null;
        Data? local = null;
        string profilesDirectory;
        var importPaths = DataPaths.Resolve(context.GetEnvironmentVariable);
        if (kind == "json")
        {
            try
            {
                if (new FileInfo(source).Length > HostOptions.DefaultMaxProfileBytes)
                {
                    context.Error.WriteLine("La respuesta supera el máximo de 2 MiB.");
                    return CliApp.ProblemsFound;
                }
                request = new(await File.ReadAllTextAsync(source, context.Shutdown).ConfigureAwait(false), args.Flag("replace"), dryRun);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                context.Error.WriteLine("No se pudo leer el archivo de la respuesta.");
                return CliApp.ProblemsFound;
            }
            if (await TryRemoteJsonAsync(importPaths, args, context, request).ConfigureAwait(false) is { } remote) return remote;
        }
        if (dryRun && !File.Exists(importPaths.DatabaseFile))
        {
            // A simulation must leave REN4_HOME as it found it: with no database yet there is nothing to open, and a
            // missing profiles folder counts as empty.
            var userId = args.Value("user") ?? UserId.Owner;
            if (!UserId.IsValid(userId))
            {
                context.Error.WriteLine($"El id de usuario \"{userId}\" no es válido.");
                return CliApp.UsageError;
            }

            if (userId != UserId.Owner)
            {
                // Without a database only the owner could exist, which is what the real import would say too.
                context.Error.WriteLine($"No existe el usuario \"{userId}\".");
                return CliApp.UsageError;
            }

            profilesDirectory = importPaths.ProfilesDirectory(userId);
        }
        else
        {
            var (data, exit) = OpenData(args, context);
            if (data is null)
            {
                return exit;
            }

            local = data;
            profilesDirectory = data.User.ProfilesDirectory;
        }

        // A dry run reads the real folder (so ids that would collide are reported) but keeps what it "writes" in memory.
        IProfileFileStore real = new DiskProfileFileStore(profilesDirectory);
        IProfileFileStore store = dryRun ? new DryRunFileStore(real) : real;

        if (request is not null)
        {
            var response = await JsonImports.RunAsync(request, store, dryRun ? null : local?.Db,
                local?.User.UserId ?? UserId.Owner, context.Clock.GetUtcNow(), context.Shutdown).ConfigureAwait(false);
            return ReportJson(response, dryRun, context);
        }

        bool success;
        int sensitive;
        int unsupported = 0;
        string? backup = null;
        IReadOnlyList<ImportedProfile> profiles;
        IReadOnlyList<ReportMessage> messages;
        string text;
        if (kind == "streamdock")
        {
            var replace = args.Flag("replace");
            var options = new StreamDockImportOptions
            {
                IncludeOtherDevices = args.Flag("all"),
                Replace = replace,
                AppResourcesPath = context.StreamDockAppResources ?? StreamDockImportOptions.DefaultAppResourcesPath,
                // A simulation writes nothing, not even the backup: it only reports what would be replaced.
                BeforeReplace = !replace || dryRun
                    ? null
                    : async (ids, cancellationToken) =>
                    {
                        var saved = await ImportBackup.WriteAsync(
                            store, ids, importPaths.BackupsDirectory, Api.AuthEndpoints.Version, context.Clock.GetUtcNow(), cancellationToken).ConfigureAwait(false);
                        backup = saved.Path;
                        return saved.Error;
                    },
            };
            if (dryRun)
            {
                await PrintCandidatesAsync(source, options, context).ConfigureAwait(false);
            }

            var result = await StreamDockImporter.ImportAsync(source, store, options, context.Shutdown).ConfigureAwait(false);
            (success, sensitive, profiles, messages, text) = (result.Success, result.SensitiveActionCount, result.Profiles, result.Messages, result.ToSummaryText());
            unsupported = result.Count(ActionStatus.Unsupported);
        }
        else
        {
            await using var stream = File.OpenRead(source);
            var result = await Ren4Importer.ImportAsync(stream, store, context.Shutdown).ConfigureAwait(false);
            (success, sensitive, profiles, messages, text) = (result.Success, result.SensitiveActionCount, result.Profiles, result.Messages, result.ToText());
        }

        if (dryRun)
        {
            context.Out.WriteLine("Simulacro: no se escribió nada en la carpeta de perfiles.");
            // The report speaks in the past tense; nothing was replaced, so say what would be.
            text = text.Replace("Perfiles reemplazados:", "Perfiles que se reemplazarían:", StringComparison.Ordinal)
                .Replace("Se reemplazaron ", "Se reemplazarían ", StringComparison.Ordinal);
        }

        if (kind == "ren4")
        {
            context.Out.WriteLine($"Perfiles importados: {profiles.Count}");
            context.Out.WriteLine($"Acciones sensibles sin aprobar: {sensitive}");
        }

        context.Out.Write(text);
        if (backup is not null)
        {
            context.Out.WriteLine($"Respaldo de los perfiles reemplazados: {Path.Combine(importPaths.Root, backup)}");
        }

        foreach (var profile in profiles)
        {
            context.Out.WriteLine(profile.Renamed
                ? $"  {profile.Id}  {profile.Name}  (renombrado: el id \"{profile.SourceId}\" ya estaba en uso)"
                : profile.Replaced
                    ? $"  {profile.Id}  {profile.Name}  ({(dryRun ? "se reemplazaría el perfil que ya existe" : "reemplaza al perfil que ya existía")})"
                    : $"  {profile.Id}  {profile.Name}");
        }

        if (!dryRun && sensitive > 0)
        {
            context.Out.WriteLine("Las acciones sensibles no están aprobadas: revísalas con \"ren4 approve <perfil>\".");
        }

        var failed = !success || messages.Any(m => m.Severity == MessageSeverity.Error) || unsupported > 0;
        return failed ? CliApp.ProblemsFound : CliApp.Ok;
    }

    /// <summary>What <c>--dry-run</c> shows first: every profile in the folder, its device and whether it would be imported.</summary>
    private static async Task PrintCandidatesAsync(string source, StreamDockImportOptions options, CliContext context)
    {
        var analysis = await StreamDockImporter.AnalyzeAsync(source, options, context.Shutdown).ConfigureAwait(false);
        if (analysis.Candidates.Count == 0)
        {
            return;
        }

        context.Out.WriteLine("Perfiles de StreamDock encontrados ([x] se importaría, [ ] se omitiría):");
        foreach (var c in analysis.Candidates)
        {
            var imported = c.Connected || options.IncludeOtherDevices;
            var assigned = c.AssignedToN4E ? "  [asignado al N4E en StreamDock]" : "";
            var compatible = c.IsN4Family && !c.Connected ? "  [compatible: misma rejilla]" : "";
            context.Out.WriteLine(
                $"  [{(imported ? "x" : " ")}] {c.Name}  ({c.DeviceName}; {c.Pages} página(s), {c.Keys} tecla(s), {c.Knobs} perilla(s)){assigned}{compatible}");
        }

        context.Out.WriteLine();
    }

    /// <summary>Reads from the real store, remembers writes in memory and never touches the disk.</summary>
    private sealed class DryRunFileStore(IProfileFileStore inner) : IProfileFileStore
    {
        private readonly Dictionary<(string, string), byte[]> _written = [];

        public async Task<byte[]?> ReadAsync(string profileId, string relativePath, CancellationToken cancellationToken = default) =>
            _written.TryGetValue((profileId, relativePath), out var bytes)
                ? bytes
                : await inner.ReadAsync(profileId, relativePath, cancellationToken).ConfigureAwait(false);

        public Task WriteAtomicAsync(string profileId, string relativePath, ReadOnlyMemory<byte> content, CancellationToken cancellationToken = default)
        {
            _written[(profileId, relativePath)] = content.ToArray();
            return Task.CompletedTask;
        }

        public async Task<bool> ExistsAsync(string profileId, string relativePath, CancellationToken cancellationToken = default) =>
            _written.ContainsKey((profileId, relativePath))
            || await inner.ExistsAsync(profileId, relativePath, cancellationToken).ConfigureAwait(false);

        public async Task<IReadOnlyList<string>> ListProfilesAsync(CancellationToken cancellationToken = default)
        {
            var real = await inner.ListProfilesAsync(cancellationToken).ConfigureAwait(false);
            return [.. real.Concat(_written.Keys.Where(k => k.Item2 == ProfileSchema.FileName).Select(k => k.Item1)).Distinct()];
        }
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

    internal static string LoginUrl(int port, string code) =>
        $"http://127.0.0.1:{port}/auth?code={Uri.EscapeDataString(code)}";
}
