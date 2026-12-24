using System.Net;
using System.Text.RegularExpressions;
using ReN4.Host.Cli;
using ReN4.Platform.MacOS;
using ReN4.Storage;

namespace ReN4.Host.Tests;

internal sealed class FakeBrowser(bool succeeds = true) : IBrowserLauncher
{
    public List<string> Urls { get; } = [];

    public bool TryOpen(string url)
    {
        lock (Urls)
        {
            Urls.Add(url);
        }

        return succeeds;
    }
}

internal sealed class FakeDoctor : IDoctorEnvironment
{
    public bool PortFree { get; set; } = true;
    public string[] Interfaces { get; set; } = ["MiraBox N4E de prueba (página de uso 0xFFA0)"];
    public string[] StreamDock { get; set; } = [];

    public PermissionsReportResult? Permissions { get; set; } = new(
        [new PermissionCheck("accessibility", "Accesibilidad", PermissionStatus.Granted, "Para atajos.", null)],
        [new ToolCheck("/usr/bin/open", true, "abrir apps")]);

    public Exception? PermissionsError { get; set; }

    public PermissionsReportResult? CheckPermissions() => PermissionsError is null ? Permissions : throw PermissionsError;

    public bool IsPortFree(int port) => PortFree;

    public IReadOnlyList<string> FindDeviceInterfaces() => Interfaces;

    public IReadOnlyList<string> FindStreamDockProcesses() => StreamDock;
}

internal sealed record CliResult(int Exit, string Out, string Error);

/// <summary>A throwaway REN4_HOME plus helpers to run the CLI against it without touching the machine.</summary>
internal sealed class CliHome : IDisposable
{
    public string Root { get; } = Path.Combine(Path.GetTempPath(), "ren4-cli-tests-" + Guid.NewGuid().ToString("N"));

    public FakeBrowser Browser { get; } = new();

    public FakeDoctor Doctor { get; } = new();

    public async Task<CliResult> RunAsync(params string[] args)
    {
        var (context, output, error) = Context(CancellationToken.None);
        var exit = await CliApp.RunAsync(args, context);
        return new CliResult(exit, output.ToString(), error.ToString());
    }

    public (CliContext Context, StringWriter Out, StringWriter Error) Context(CancellationToken shutdown, IBrowserLauncher? browser = null)
    {
        var output = new StringWriter();
        var error = new StringWriter();
        var context = new CliContext
        {
            Out = TextWriter.Synchronized(output),
            Error = TextWriter.Synchronized(error),
            GetEnvironmentVariable = name => name == DataPaths.HomeVariable ? Root : null,
            Browser = browser ?? Browser,
            Doctor = Doctor,
            StreamDockAppResources = Path.Combine(Root, "sin-streamdock-app"),
            Shutdown = shutdown,
            ConfigureHost = options => options with { Quiet = true, WebRootPath = Path.Combine(TestHost.RepoRoot, "src", "ReN4.Host", "wwwroot") },
        };
        return (context, output, error);
    }

    public async Task<string> WriteProfileAsync(string id, string json, string user = "owner")
    {
        await RunAsync("users");
        var directory = Path.Combine(Root, "users", user, "profiles", id);
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, "profile.json"), json);
        return directory;
    }

    public void Dispose()
    {
        Ren4Database.ReleaseConnections();
        if (Directory.Exists(Root))
        {
            Directory.Delete(Root, recursive: true);
        }
    }
}

public class CliTests
{
    private static readonly string Examples = Path.Combine(TestHost.RepoRoot, "examples", "profiles");

    // ---- usage --------------------------------------------------------------------------------

    [Fact]
    public async Task Sin_argumentos_muestra_la_ayuda_y_sale_con_1()
    {
        using var home = new CliHome();
        var result = await home.RunAsync();
        Assert.Equal(1, result.Exit);
        Assert.Contains("Uso: ren4 <comando>", result.Error);
        Assert.Contains("validate", result.Error);
    }

    [Theory]
    [InlineData("--help")]
    [InlineData("-h")]
    [InlineData("help")]
    public async Task La_ayuda_general_sale_con_0_y_lista_los_comandos_y_codigos_de_salida(string flag)
    {
        using var home = new CliHome();
        var result = await home.RunAsync(flag);
        Assert.Equal(0, result.Exit);
        foreach (var command in new[] { "run", "validate", "doctor", "approve", "open", "users", "--user" })
        {
            Assert.Contains(command, result.Out);
        }

        Assert.Contains("0 correcto, 1 error de uso, 2", result.Out);
    }

    [Fact]
    public async Task La_ayuda_de_un_comando_explica_sus_opciones()
    {
        using var home = new CliHome();
        var result = await home.RunAsync("run", "--help");
        Assert.Equal(0, result.Exit);
        Assert.Contains("--no-browser", result.Out);
        Assert.Contains("--port", result.Out);
        Assert.False(Directory.Exists(home.Root));
    }

    [Fact]
    public async Task Comando_desconocido_sale_con_1()
    {
        using var home = new CliHome();
        var result = await home.RunAsync("volar");
        Assert.Equal(1, result.Exit);
        Assert.Contains("Comando desconocido: volar", result.Error);
    }

    [Fact]
    public async Task Opcion_desconocida_o_sin_valor_sale_con_1()
    {
        using var home = new CliHome();
        var unknown = await home.RunAsync("run", "--rapido");
        var missing = await home.RunAsync("run", "--port");
        Assert.Equal(1, unknown.Exit);
        Assert.Contains("Opción desconocida: --rapido", unknown.Error);
        Assert.Equal(1, missing.Exit);
        Assert.Contains("necesita un valor", missing.Error);
    }

    [Fact]
    public async Task La_version_se_muestra_sin_tocar_el_disco()
    {
        using var home = new CliHome();
        var result = await home.RunAsync("--version");
        Assert.Equal(0, result.Exit);
        Assert.StartsWith("ren4 ", result.Out);
        Assert.False(Directory.Exists(home.Root));
    }

    [Theory]
    [InlineData("1.0.0+0123456789abcdef", " (0123456)")]
    [InlineData("1.0.0", "")]
    [InlineData(null, "")]
    public void La_version_incluye_el_commit_si_se_conoce(string? informational, string suffix) =>
        Assert.Equal("ren4 " + ReN4.Host.Api.AuthEndpoints.Version + suffix, CliApp.VersionText(informational));

    // ---- validate -----------------------------------------------------------------------------

    [Fact]
    public async Task Validate_sobre_los_ejemplos_del_repositorio_sale_con_0()
    {
        using var home = new CliHome();
        var result = await home.RunAsync("validate", Examples);
        Assert.Equal(0, result.Exit);
        Assert.Contains("desarrollo: correcto", result.Out);
        Assert.Contains("multimedia: correcto", result.Out);
    }

    [Fact]
    public async Task Validate_acepta_la_carpeta_de_un_perfil_y_su_profile_json()
    {
        using var home = new CliHome();
        var folder = await home.RunAsync("validate", Path.Combine(Examples, "desarrollo"));
        var file = await home.RunAsync("validate", Path.Combine(Examples, "multimedia", "profile.json"));
        Assert.Equal(0, folder.Exit);
        Assert.Contains("desarrollo: correcto", folder.Out);
        Assert.Equal(0, file.Exit);
        Assert.Contains("multimedia: correcto", file.Out);
    }

    [Fact]
    public async Task Validate_con_errores_sale_con_2_y_muestra_la_ubicacion()
    {
        using var home = new CliHome();
        var directory = Path.Combine(home.Root, "malo");
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, "profile.json"), Profiles.Plain(id: "malo").Replace("\"1,1\"", "\"9,9\""));

        var result = await home.RunAsync("validate", directory);
        Assert.Equal(2, result.Exit);
        Assert.Contains("malo: 1 error(es)", result.Out);
        Assert.Contains("error /pages/0/keys/9,9", result.Out);
    }

    [Fact]
    public async Task Validate_con_json_roto_sale_con_2_y_dice_la_linea()
    {
        using var home = new CliHome();
        var directory = Path.Combine(home.Root, "roto");
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, "profile.json"), "{\n  \"id\": \"roto\",\n  \"name\": \n");

        var result = await home.RunAsync("validate", directory);
        Assert.Equal(2, result.Exit);
        Assert.Contains("JSON válido", result.Out);
        Assert.Matches(@"línea \d+", result.Out);
    }

    [Fact]
    public async Task Validate_con_id_distinto_al_nombre_de_la_carpeta_sale_con_2()
    {
        using var home = new CliHome();
        var directory = Path.Combine(home.Root, "demo");
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, "profile.json"), Profiles.Plain(id: "otro"));
        var result = await home.RunAsync("validate", directory);
        Assert.Equal(2, result.Exit);
        Assert.Contains("no coincide con el nombre de la carpeta", result.Out);
    }

    [Fact]
    public async Task Validate_de_algo_que_no_existe_o_sin_perfiles_sale_con_2()
    {
        using var home = new CliHome();
        Directory.CreateDirectory(home.Root);
        var missing = await home.RunAsync("validate", Path.Combine(home.Root, "nada"));
        var empty = await home.RunAsync("validate", home.Root);
        Assert.Equal(2, missing.Exit);
        Assert.Contains("No existe", missing.Error);
        Assert.Equal(2, empty.Exit);
        Assert.Contains("No se encontró ningún profile.json", empty.Error);
    }

    [Fact]
    public async Task Validate_con_mal_uso_sale_con_1()
    {
        using var home = new CliHome();
        var none = await home.RunAsync("validate");
        Assert.Equal(1, none.Exit);

        Directory.CreateDirectory(home.Root);
        var other = Path.Combine(home.Root, "otro.json");
        File.WriteAllText(other, "{}");
        var wrongName = await home.RunAsync("validate", other);
        Assert.Equal(1, wrongName.Exit);
        Assert.Contains("profile.json", wrongName.Error);
    }

    [Fact]
    public async Task Validate_acepta_la_opcion_user_aunque_no_la_necesite()
    {
        using var home = new CliHome();
        var result = await home.RunAsync("validate", Path.Combine(Examples, "desarrollo"), "--user", "ana");
        Assert.Equal(0, result.Exit);
    }

    // ---- users --------------------------------------------------------------------------------

    [Fact]
    public async Task Users_lista_el_owner_marcado_como_activo()
    {
        using var home = new CliHome();
        var result = await home.RunAsync("users");
        Assert.Equal(0, result.Exit);
        Assert.Matches(@"^\* owner  \S+", result.Out);
    }

    [Fact]
    public async Task Users_add_crea_un_usuario_con_nombre_de_varias_palabras()
    {
        using var home = new CliHome();
        var added = await home.RunAsync("users", "add", "ana", "Ana", "Pérez");
        var list = await home.RunAsync("users", "list");
        Assert.Equal(0, added.Exit);
        Assert.Contains("Usuario \"ana\" creado (Ana Pérez)", added.Out);
        Assert.Contains("  ana  Ana Pérez", list.Out);
        Assert.True(Directory.Exists(Path.Combine(home.Root, "users", "ana", "profiles")));
    }

    [Fact]
    public async Task Users_add_con_id_repetido_o_invalido_o_sin_nombre_sale_con_1()
    {
        using var home = new CliHome();
        await home.RunAsync("users", "add", "ana", "Ana");
        var duplicate = await home.RunAsync("users", "add", "ana", "Otra");
        var invalid = await home.RunAsync("users", "add", "Mal Id", "Nombre");
        var noName = await home.RunAsync("users", "add", "bea");
        Assert.Equal(1, duplicate.Exit);
        Assert.Contains("Ya existe", duplicate.Error);
        Assert.Equal(1, invalid.Exit);
        Assert.Equal(1, noName.Exit);
        Assert.Contains("Uso: ren4 users", noName.Error);
    }

    // ---- approve ------------------------------------------------------------------------------

    [Fact]
    public async Task Approve_list_muestra_las_acciones_pendientes_y_no_cambia_nada()
    {
        using var home = new CliHome();
        await home.WriteProfileAsync("demo", Profiles.WithCommand(command: "ls -la"));

        var result = await home.RunAsync("approve", "demo");
        Assert.Equal(0, result.Exit);
        Assert.Contains("[pendiente] /pages/0/keys/1,1/onPress  terminal.run", result.Out);
        Assert.Contains("ls -la", result.Out);

        var again = await home.RunAsync("approve", "demo", "--list");
        Assert.Contains("[pendiente]", again.Out);
    }

    [Fact]
    public async Task Approve_all_aprueba_y_muestra_lo_aprobado()
    {
        using var home = new CliHome();
        await home.WriteProfileAsync("demo", Profiles.WithCommand(command: "ls -la"));

        var approved = await home.RunAsync("approve", "demo", "--all");
        Assert.Equal(0, approved.Exit);
        Assert.Contains("Aprobadas 1 acción(es)", approved.Out);
        Assert.Contains("ls -la", approved.Out);

        var list = await home.RunAsync("approve", "demo");
        Assert.Contains("[aprobada ]", list.Out);
        var repeat = await home.RunAsync("approve", "demo", "--all");
        Assert.Contains("No hay acciones pendientes", repeat.Out);
    }

    [Fact]
    public async Task Approve_path_aprueba_solo_esa_accion()
    {
        using var home = new CliHome();
        const string json = """
            { "schemaVersion": 1, "id": "demo", "name": "Demo", "pages": [ { "id": "p1", "keys": {
              "1,1": { "onPress": { "type": "terminal.run", "command": "uno" } },
              "1,2": { "onPress": { "type": "terminal.run", "command": "dos" } } } } ] }
            """;
        await home.WriteProfileAsync("demo", json);

        var result = await home.RunAsync("approve", "demo", "--path", "/pages/0/keys/1,2/onPress");
        Assert.Equal(0, result.Exit);
        var list = await home.RunAsync("approve", "demo", "--list");
        Assert.Contains("[pendiente] /pages/0/keys/1,1/onPress", list.Out);
        Assert.Contains("[aprobada ] /pages/0/keys/1,2/onPress", list.Out);
    }

    [Fact]
    public async Task Approve_con_ruta_desconocida_o_perfil_inexistente_sale_con_2()
    {
        using var home = new CliHome();
        await home.WriteProfileAsync("demo", Profiles.WithCommand());
        var path = await home.RunAsync("approve", "demo", "--path", "/pages/0/keys/9,9/onPress");
        var profile = await home.RunAsync("approve", "nada", "--all");
        Assert.Equal(2, path.Exit);
        Assert.Contains("no corresponde a una acción sensible", path.Error);
        Assert.Equal(2, profile.Exit);
        Assert.Contains("No existe el perfil \"nada\"", profile.Error);
    }

    [Fact]
    public async Task Approve_con_un_perfil_con_errores_sale_con_2_y_los_muestra()
    {
        using var home = new CliHome();
        await home.WriteProfileAsync("demo", Profiles.WithCommand(coordinate: "9,9"));
        var result = await home.RunAsync("approve", "demo", "--all");
        Assert.Equal(2, result.Exit);
        Assert.Contains("corrígelos antes de aprobar", result.Error);
        Assert.Contains("/pages/0/keys/9,9", result.Error);
    }

    [Fact]
    public async Task Approve_con_mal_uso_sale_con_1()
    {
        using var home = new CliHome();
        var none = await home.RunAsync("approve");
        var both = await home.RunAsync("approve", "demo", "--all", "--list");
        Assert.Equal(1, none.Exit);
        Assert.Equal(1, both.Exit);
        Assert.Contains("solo una de las opciones", both.Error);
    }

    [Fact]
    public async Task Approve_respeta_el_usuario_indicado()
    {
        using var home = new CliHome();
        await home.RunAsync("users", "add", "ana", "Ana");
        await home.WriteProfileAsync("demo", Profiles.WithCommand());
        await home.WriteProfileAsync("demo", Profiles.WithCommand(), user: "ana");

        await home.RunAsync("approve", "demo", "--all", "--user", "ana");
        var ana = await home.RunAsync("approve", "demo", "--user", "ana");
        var owner = await home.RunAsync("approve", "demo");
        Assert.Contains("[aprobada ]", ana.Out);
        Assert.Contains("[pendiente]", owner.Out);

        var unknown = await home.RunAsync("approve", "demo", "--user", "nadie");
        Assert.Equal(1, unknown.Exit);
        Assert.Contains("No existe el usuario", unknown.Error);
    }

    // ---- doctor -------------------------------------------------------------------------------

    [Fact]
    public async Task Doctor_con_todo_en_orden_sale_con_0()
    {
        using var home = new CliHome();
        await home.RunAsync("users");
        var result = await home.RunAsync("doctor");
        Assert.Equal(0, result.Exit);
        Assert.Contains("[OK] Carpeta de datos", result.Out);
        Assert.Matches(@"\[OK\] Base de datos: versión del esquema \d+", result.Out);
        Assert.Contains("[OK] Puerto: 47821 está libre", result.Out);
        Assert.Contains("[OK] Equipo N4E: visible", result.Out);
        Assert.Contains("[OK] StreamDock: no está en ejecución", result.Out);
        Assert.Contains("Todo en orden.", result.Out);
    }

    [Fact]
    public async Task Doctor_no_crea_la_carpeta_de_datos()
    {
        using var home = new CliHome();
        var result = await home.RunAsync("doctor");
        Assert.Equal(0, result.Exit);
        Assert.Contains("[AVISO] Carpeta de datos", result.Out);
        Assert.False(Directory.Exists(home.Root));
    }

    [Fact]
    public async Task Doctor_con_el_puerto_ocupado_sale_con_2()
    {
        using var home = new CliHome();
        home.Doctor.PortFree = false;
        var result = await home.RunAsync("doctor", "--port", "5000");
        Assert.Equal(2, result.Exit);
        Assert.Contains("[FALLO] Puerto: 5000 está ocupado", result.Out);
    }

    [Fact]
    public async Task Doctor_avisa_si_el_equipo_no_se_ve_o_si_StreamDock_esta_abierto()
    {
        using var home = new CliHome();
        home.Doctor.Interfaces = [];
        home.Doctor.StreamDock = ["StreamDock", "HotSpotHelper"];
        var result = await home.RunAsync("doctor");
        Assert.Equal(0, result.Exit);
        Assert.Contains("[AVISO] Equipo N4E: no se ve el MiraBox N4E (6603:1007)", result.Out);
        Assert.Contains("[AVISO] StreamDock: está en ejecución (StreamDock, HotSpotHelper)", result.Out);
    }

    [Fact]
    public async Task Doctor_avisa_si_la_carpeta_de_datos_es_legible_por_otros()
    {
        using var home = new CliHome();
        await home.RunAsync("users");
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(home.Root, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute | UnixFileMode.GroupRead | UnixFileMode.GroupExecute);
        }

        var result = await home.RunAsync("doctor");
        Assert.Contains("[AVISO] Carpeta de datos", result.Out);
        Assert.Contains("chmod 700", result.Out);
    }

    [Fact]
    public async Task Doctor_con_un_puerto_invalido_sale_con_1()
    {
        using var home = new CliHome();
        var result = await home.RunAsync("doctor", "--port", "mil");
        Assert.Equal(1, result.Exit);
        Assert.Contains("no es válido", result.Error);
    }

    // ---- open ---------------------------------------------------------------------------------

    [Fact]
    public async Task Open_sin_ren4_en_ejecucion_sale_con_2()
    {
        using var home = new CliHome();
        var result = await home.RunAsync("open");
        Assert.Equal(2, result.Exit);
        Assert.Contains("ren4 no está en ejecución", result.Error);
        Assert.Empty(home.Browser.Urls);
    }

    [Fact]
    public async Task Open_pide_un_codigo_con_el_secreto_y_abre_la_direccion_de_inicio_de_sesion()
    {
        using var home = new CliHome();
        await using var host = await TestHost.StartAsync(root: home.Root);

        var result = await home.RunAsync("open");
        Assert.Equal(0, result.Exit);
        var url = Assert.Single(home.Browser.Urls);
        Assert.Matches($@"^http://127\.0\.0\.1:{host.Port}/auth\?code=[A-Za-z0-9_-]+$", url);

        using var login = await host.Http.GetAsync(url[$"http://127.0.0.1:{host.Port}".Length..]);
        Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);
        Assert.True(login.Headers.Contains("Set-Cookie"));
        using var again = await host.Http.GetAsync(url[$"http://127.0.0.1:{host.Port}".Length..]);
        Assert.Equal(HttpStatusCode.Forbidden, again.StatusCode);
    }

    [Fact]
    public async Task Open_si_no_puede_abrir_el_navegador_muestra_la_direccion_y_sale_con_2()
    {
        using var home = new CliHome();
        await using var host = await TestHost.StartAsync(root: home.Root);
        var (context, output, error) = home.Context(CancellationToken.None, new FakeBrowser(succeeds: false));

        var exit = await CliApp.RunAsync(["open"], context);
        Assert.Equal(2, exit);
        Assert.Contains("No se pudo abrir el navegador", error.ToString());
        Assert.Contains("/auth?code=", output.ToString());
    }

    [Fact]
    public async Task Open_con_un_archivo_host_json_de_un_proceso_que_ya_no_existe_sale_con_2()
    {
        using var home = new CliHome();
        await using (var host = await TestHost.StartAsync(root: home.Root))
        {
        }

        RunFile.Write(DataPaths.FromRoot(home.Root), new ReN4.Host.Api.RunInfo(1, int.MaxValue - 1, "x", DateTimeOffset.UtcNow));
        var result = await home.RunAsync("open");
        Assert.Equal(2, result.Exit);
        Assert.Contains("no está en ejecución", result.Error);
    }

    // ---- run ----------------------------------------------------------------------------------

    private static async Task<int> WaitForPortAsync(StringWriter output)
    {
        var deadline = DateTime.UtcNow.AddSeconds(15);
        while (DateTime.UtcNow < deadline)
        {
            var match = Regex.Match(output.ToString(), @"escuchando en http://127\.0\.0\.1:(\d+)/");
            if (match.Success)
            {
                return int.Parse(match.Groups[1].Value);
            }

            await Task.Delay(25);
        }

        throw new TimeoutException("ren4 run no arrancó: " + output);
    }

    [Fact]
    public async Task Run_levanta_el_servidor_escribe_host_json_y_al_cancelar_lo_borra()
    {
        using var home = new CliHome();
        using var cancel = new CancellationTokenSource();
        var (context, output, _) = home.Context(cancel.Token);

        var running = CliApp.RunAsync(["run", "--port", "0", "--no-browser"], context);
        var port = await WaitForPortAsync(output);

        var file = RunFile.FilePath(DataPaths.FromRoot(home.Root));
        Assert.True(File.Exists(file));
        using var http = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{port}") };
        using var page = await http.GetAsync("/");
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        Assert.Empty(home.Browser.Urls);
        Assert.Contains("ren4 open", output.ToString());

        await cancel.CancelAsync();
        Assert.Equal(0, await running.WaitAsync(TimeSpan.FromSeconds(15)));
        Assert.False(File.Exists(file));
        Assert.Contains("ren4 se detuvo", output.ToString());
    }

    [Fact]
    public async Task Run_sin_no_browser_abre_el_editor_con_un_codigo_de_un_solo_uso()
    {
        using var home = new CliHome();
        using var cancel = new CancellationTokenSource();
        var (context, output, _) = home.Context(cancel.Token);

        var running = CliApp.RunAsync(["run", "--port", "0"], context);
        var port = await WaitForPortAsync(output);

        var url = Assert.Single(home.Browser.Urls);
        Assert.StartsWith($"http://127.0.0.1:{port}/auth?code=", url);
        using var http = new HttpClient(new SocketsHttpHandler { AllowAutoRedirect = false }) { BaseAddress = new Uri($"http://127.0.0.1:{port}") };
        using var login = await http.GetAsync(url[$"http://127.0.0.1:{port}".Length..]);
        Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);

        await cancel.CancelAsync();
        Assert.Equal(0, await running.WaitAsync(TimeSpan.FromSeconds(15)));
    }

    [Fact]
    public async Task Run_con_el_usuario_indicado_lo_deja_como_activo()
    {
        using var home = new CliHome();
        await home.RunAsync("users", "add", "ana", "Ana");
        using var cancel = new CancellationTokenSource();
        var (context, output, _) = home.Context(cancel.Token);

        var running = CliApp.RunAsync(["run", "--port", "0", "--no-browser", "--user", "ana"], context);
        await WaitForPortAsync(output);
        Assert.Contains("usuario \"ana\"", output.ToString());

        await cancel.CancelAsync();
        await running.WaitAsync(TimeSpan.FromSeconds(15));
        var users = await home.RunAsync("users");
        Assert.Contains("* ana", users.Out);
    }

    [Fact]
    public async Task Run_con_un_usuario_inexistente_o_un_puerto_invalido_sale_con_1_sin_arrancar()
    {
        using var home = new CliHome();
        var user = await home.RunAsync("run", "--no-browser", "--user", "nadie", "--port", "0");
        var port = await home.RunAsync("run", "--no-browser", "--port", "99999");
        var extra = await home.RunAsync("run", "sobra");
        Assert.Equal(1, user.Exit);
        Assert.Contains("No existe el usuario", user.Error);
        Assert.Equal(1, port.Exit);
        Assert.Equal(1, extra.Exit);
        Assert.False(File.Exists(RunFile.FilePath(DataPaths.FromRoot(home.Root))));
    }

    [Fact]
    public async Task Run_con_otro_ren4_ya_en_ejecucion_sale_con_2()
    {
        using var home = new CliHome();
        await using var host = await TestHost.StartAsync(root: home.Root);
        var result = await home.RunAsync("run", "--port", "0", "--no-browser");
        Assert.Equal(2, result.Exit);
        Assert.Contains("Ya hay un ren4 en ejecución", result.Error);
    }

    [Fact]
    public async Task Run_con_el_puerto_ocupado_lo_informa_y_sale_con_2()
    {
        using var home = new CliHome();
        using var blocker = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
        blocker.Start();
        var busy = ((IPEndPoint)blocker.LocalEndpoint).Port;

        var result = await home.RunAsync("run", "--port", busy.ToString(), "--no-browser");
        Assert.Equal(2, result.Exit);
        Assert.Contains($"El puerto {busy} está en uso", result.Error);
        Assert.False(File.Exists(RunFile.FilePath(DataPaths.FromRoot(home.Root))));
    }
}
