using System.Runtime.InteropServices;
using ReN4.Core.Runtime;
using ReN4.Host.Cli;
using ReN4.Host.Logging;
using ReN4.Host.Runtime;
using ReN4.Platform.MacOS;
using ReN4.Storage;

namespace ReN4.Host.Tests;

/// <summary>T12: reason in the log, engine log, clean shutdown, doctor permissions, dry run and profile list.</summary>
[System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
public sealed class ShutdownAndLogTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "ren4-t12-tests-" + Guid.NewGuid().ToString("N"));
    private static readonly DateTimeOffset Now = new(2026, 1, 15, 12, 0, 0, TimeSpan.Zero);

    public void Dispose()
    {
        Ren4Database.ReleaseConnections();
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    private static ActionRunEvent Run(ActionOutcome outcome, string? message) => new()
    {
        At = Now, ProfileId = "demo", ActionPointer = "/pages/0/keys/1,1/onPress", ActionType = "terminal.run", Outcome = outcome, Message = message,
    };

    private string Relay(params RuntimeEvent[] events)
    {
        using (var provider = new FileLoggerProvider(_folder, new FakeClock()))
        {
            var log = new RuntimeEventLog(provider.CreateLogger("ReN4"));
            foreach (var e in events)
            {
                log.Handle(e);
            }
        }

        return File.ReadAllText(FileLoggerProvider.PathFor(_folder));
    }

    // ---- 1. reason in the log -----------------------------------------------------------------

    [Fact]
    public void Una_accion_fallida_deja_su_motivo_en_el_registro()
    {
        var text = Relay(Run(ActionOutcome.Failed, "No se pudo abrir la app \"Demo\"."));
        Assert.Contains("Acción fallida: terminal.run en demo/pages/0/keys/1,1/onPress. Motivo: No se pudo abrir la app \"Demo\".", text);
    }

    [Fact]
    public void Sin_respuesta_a_tiempo_y_bloqueada_tambien_llevan_motivo()
    {
        var text = Relay(Run(ActionOutcome.TimedOut, "Pasaron 30 s."), Run(ActionOutcome.Blocked, "Falta aprobar la acción."));
        Assert.Contains("sin respuesta a tiempo: terminal.run en demo/pages/0/keys/1,1/onPress. Motivo: Pasaron 30 s.", text);
        Assert.Contains("Acción bloqueada: terminal.run en demo/pages/0/keys/1,1/onPress. Motivo: Falta aprobar la acción.", text);
    }

    [Fact]
    public void Sin_mensaje_la_linea_queda_como_antes_y_un_motivo_larguisimo_se_recorta()
    {
        var text = Relay(Run(ActionOutcome.Failed, null), Run(ActionOutcome.Failed, new string('x', 5000)));
        var lines = text.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.EndsWith("onPress.", lines[0]);
        Assert.True(lines[1].Length < 500);
    }

    [Fact]
    public void Un_motivo_con_un_codigo_de_acceso_sale_oculto_y_en_una_sola_linea()
    {
        var text = Relay(Run(ActionOutcome.Failed, "Falló https://127.0.0.1/auth?code=abc123\nsegunda línea"));
        Assert.DoesNotContain("abc123", text);
        Assert.Single(text.Split('\n', StringSplitOptions.RemoveEmptyEntries));
    }

    // ---- 2. engine log to file ----------------------------------------------------------------

    [Fact]
    public async Task Los_mensajes_del_motor_llegan_al_registro_del_host()
    {
        var root = Path.Combine(_folder, "home");
        string text;
        await using (var host = await TestHost.StartAsync(
            configure: o => o with { FileLog = true, RuntimeFactory = services => { services.Log("No se pudo conectar con el equipo: IOException."); return new FakeRuntime(); } },
            root: root))
        {
            await host.Host.DisposeAsync();
            text = File.ReadAllText(FileLoggerProvider.PathFor(DataPaths.FromRoot(root).LogsDirectory));
        }

        Assert.Contains("Motor: No se pudo conectar con el equipo: IOException.", text);
    }

    [Fact]
    public async Task El_registro_del_motor_oculta_el_secreto_del_host()
    {
        var root = Path.Combine(_folder, "home");
        string secret;
        string text;
        await using (var host = await TestHost.StartAsync(
            configure: o => o with { FileLog = true, RuntimeFactory = services => { services.Log("clave " + services.Auth.Secret); return new FakeRuntime(); } },
            root: root))
        {
            secret = host.Host.Secret;
            await host.Host.DisposeAsync();
            text = File.ReadAllText(FileLoggerProvider.PathFor(DataPaths.FromRoot(root).LogsDirectory));
        }

        Assert.DoesNotContain(secret, text);
        Assert.Contains(LogRedactor.Mask, text);
    }

    [Fact]
    public async Task Sin_FileLog_el_registro_del_motor_no_hace_nada()
    {
        await using var host = await TestHost.StartAsync(configure: o => o with { RuntimeFactory = services => { services.Log("hola"); return new FakeRuntime(); } });
        Assert.False(File.Exists(Path.Combine(host.Root, "logs", "ren4.log")));
    }

    private sealed class BrokenConsole : StringWriter
    {
        public override void WriteLine(string? value) => throw new IOException("terminal cerrada");
    }

    [Fact]
    public void Una_terminal_cerrada_no_impide_que_el_mensaje_llegue_al_archivo()
    {
        var lines = new List<string>();
        EngineRuntime.WriteLine(new BrokenConsole(), lines.Add, "mensaje del motor");
        Assert.Equal(["mensaje del motor"], lines);
    }

    [Fact]
    public void La_consola_tambien_recibe_el_mensaje_del_motor()
    {
        var console = new StringWriter();
        EngineRuntime.WriteLine(console, _ => { }, "mensaje del motor");
        Assert.Contains("mensaje del motor", console.ToString());
    }

    // ---- 3. shutdown --------------------------------------------------------------------------

    [Fact]
    public void Se_manejan_SIGHUP_SIGQUIT_y_SIGTERM()
    {
        Assert.Contains(PosixSignal.SIGHUP, ShutdownSignals.Handled);
        Assert.Contains(PosixSignal.SIGQUIT, ShutdownSignals.Handled);
        Assert.Contains(PosixSignal.SIGTERM, ShutdownSignals.Handled);
    }

    [Theory]
    [InlineData(PosixSignal.SIGHUP)]
    [InlineData(PosixSignal.SIGQUIT)]
    [InlineData(PosixSignal.SIGTERM)]
    public void Una_senal_de_cierre_cancela_el_apagado_y_evita_que_el_proceso_muera_antes(PosixSignal signal)
    {
        using var shutdown = new CancellationTokenSource();
        var context = new PosixSignalContext(signal);

        ShutdownSignals.Handle(context, shutdown);

        Assert.True(context.Cancel);
        Assert.True(shutdown.IsCancellationRequested);
    }

    [Fact]
    public void Una_senal_tardia_con_el_origen_ya_liberado_no_falla()
    {
        var shutdown = new CancellationTokenSource();
        shutdown.Dispose();
        ShutdownSignals.Handle(new PosixSignalContext(PosixSignal.SIGHUP), shutdown);
    }

    [Fact]
    public void Una_segunda_senal_con_el_cierre_ya_pedido_deja_que_el_proceso_termine()
    {
        using var shutdown = new CancellationTokenSource();
        var first = new PosixSignalContext(PosixSignal.SIGHUP);
        var second = new PosixSignalContext(PosixSignal.SIGHUP);

        ShutdownSignals.Handle(first, shutdown);
        ShutdownSignals.Handle(second, shutdown);

        Assert.True(first.Cancel);
        Assert.False(second.Cancel);
    }

    [Fact]
    public async Task Si_la_fabrica_del_runtime_falla_el_arranque_libera_el_registro_y_propaga()
    {
        var root = Path.Combine(_folder, "home");
        var options = new HostOptions
        {
            Paths = DataPaths.FromRoot(root), Port = 0, Quiet = true, FileLog = true, Clock = new FakeClock(),
            WebRootPath = Path.Combine(TestHost.RepoRoot, "src", "ReN4.Host", "wwwroot"),
            RuntimeFactory = _ => throw new InvalidOperationException("falla de prueba"),
        };

        await Assert.ThrowsAsync<InvalidOperationException>(() => RunningHost.StartAsync(options));
        Assert.False(File.Exists(RunFile.FilePath(options.Paths)));
    }

    [Fact]
    public async Task Run_con_el_cierre_ya_pedido_sale_con_0_sin_traza()
    {
        using var home = new CliHome();
        using var cancel = new CancellationTokenSource();
        await cancel.CancelAsync();
        var (context, output, error) = home.Context(cancel.Token);

        var exit = await CliApp.RunAsync(["run", "--port", "0"], context).WaitAsync(TimeSpan.FromSeconds(15));

        Assert.Equal(0, exit);
        Assert.Empty(home.Browser.Urls);
        Assert.Equal("", error.ToString());
        Assert.False(File.Exists(Path.Combine(home.Root, "run", "host.json")));
    }

    private sealed class ClosedTerminal : TextWriter
    {
        public override System.Text.Encoding Encoding => System.Text.Encoding.UTF8;

        public override void Write(char value) => throw new IOException("Input/output error");

        public override void WriteLine(string? value) => throw new IOException("Input/output error");
    }

    [Fact]
    public async Task Run_con_la_terminal_cerrada_cierra_bien_y_borra_host_json()
    {
        using var home = new CliHome();
        using var cancel = new CancellationTokenSource();
        var context = new CliContext
        {
            Out = new ClosedTerminal(),
            Error = new StringWriter(),
            GetEnvironmentVariable = name => name == DataPaths.HomeVariable ? home.Root : null,
            Browser = home.Browser,
            Doctor = home.Doctor,
            Shutdown = cancel.Token,
            ConfigureHost = o => o with { Quiet = true, WebRootPath = Path.Combine(TestHost.RepoRoot, "src", "ReN4.Host", "wwwroot") },
        };

        var running = CliApp.RunAsync(["run", "--port", "0", "--no-browser"], context);
        var runFile = Path.Combine(home.Root, "run", "host.json");
        var deadline = DateTime.UtcNow.AddSeconds(15);
        while (!File.Exists(runFile) && DateTime.UtcNow < deadline)
        {
            await Task.Delay(25);
        }

        Assert.True(File.Exists(runFile));
        await cancel.CancelAsync();
        Assert.Equal(0, await running.WaitAsync(TimeSpan.FromSeconds(15)));
        Assert.False(File.Exists(runFile));
        Assert.Contains("se está cerrando", File.ReadAllText(Path.Combine(home.Root, "logs", "ren4.log")));
    }

    [Fact]
    public async Task Un_host_json_de_un_proceso_que_ya_no_existe_se_reemplaza_al_arrancar()
    {
        var root = Path.Combine(_folder, "home");
        var paths = DataPaths.FromRoot(root);
        const int deadPid = int.MaxValue - 1;
        RunFile.Write(paths, new Api.RunInfo(1234, deadPid, "secreto-viejo", Now));

        await using var host = await TestHost.StartAsync(root: root);

        var info = RunFile.Read(paths);
        Assert.NotNull(info);
        Assert.Equal(Environment.ProcessId, info.Pid);
        Assert.Equal(host.Host.Secret, info.Secret);
    }

    // ---- 4. doctor and permissions ------------------------------------------------------------

    private static PermissionsReportResult Report(PermissionStatus accessibility, PermissionStatus automation, bool tool) => new(
        [
            new PermissionCheck("accessibility", "Accesibilidad", accessibility, "Para atajos de teclado.", "Actívalo en Ajustes del Sistema."),
            new PermissionCheck("automation-terminal", "Automatización de Terminal", automation, "Para comandos en Terminal.", "Acepta el aviso."),
        ],
        [new ToolCheck("/usr/bin/osascript", tool, "volumen")]);

    [Fact]
    public async Task Doctor_muestra_OK_para_cada_permiso_y_herramienta_concedidos()
    {
        using var home = new CliHome();
        home.Doctor.Permissions = Report(PermissionStatus.Granted, PermissionStatus.Granted, tool: true);
        var result = await home.RunAsync("doctor");
        Assert.Equal(0, result.Exit);
        Assert.Contains("[OK] Accesibilidad: concedido.", result.Out);
        Assert.Contains("[OK] Automatización de Terminal: concedido.", result.Out);
        Assert.Contains("[OK] Herramienta /usr/bin/osascript", result.Out);
    }

    [Fact]
    public async Task Doctor_avisa_con_el_texto_de_como_darlo_si_falta_un_permiso_o_una_herramienta()
    {
        using var home = new CliHome();
        home.Doctor.Permissions = Report(PermissionStatus.Denied, PermissionStatus.NotDetermined, tool: false);
        var result = await home.RunAsync("doctor");
        Assert.Equal(0, result.Exit);
        Assert.Contains("[AVISO] Accesibilidad: falta.", result.Out);
        Assert.Contains("Qué hacer: Actívalo en Ajustes del Sistema.", result.Out);
        Assert.Contains("[AVISO] Automatización de Terminal: macOS lo pedirá", result.Out);
        Assert.Contains("[AVISO] Herramienta /usr/bin/osascript: no está", result.Out);
    }

    [Fact]
    public async Task Doctor_aclara_que_el_permiso_es_de_la_app_desde_la_que_se_ejecuta_ren4_y_que_no_lo_pide()
    {
        using var home = new CliHome();
        var result = await home.RunAsync("doctor");
        Assert.Contains("app desde la que ejecutas ren4", result.Out);
        Assert.Contains("nunca los pide", result.Out);
    }

    [Fact]
    public async Task Doctor_fuera_de_macOS_avisa_que_no_puede_comprobar_los_permisos()
    {
        using var home = new CliHome();
        home.Doctor.Permissions = null;
        var result = await home.RunAsync("doctor");
        Assert.Equal(0, result.Exit);
        Assert.Contains("[AVISO] Permisos: no se pueden comprobar fuera de macOS.", result.Out);
    }

    [Fact]
    public async Task Doctor_sigue_adelante_si_la_comprobacion_de_permisos_falla()
    {
        using var home = new CliHome();
        home.Doctor.PermissionsError = new InvalidOperationException("sin acceso");
        var result = await home.RunAsync("doctor");
        Assert.Equal(0, result.Exit);
        Assert.Contains("[AVISO] Permisos: no se pudieron comprobar: sin acceso", result.Out);
        Assert.Contains("Todo en orden.", result.Out);
    }

    // ---- 6. profile list without the device ---------------------------------------------------

    private static async Task<StatusChangedEvent> NextStatusAsync(System.Collections.Concurrent.ConcurrentQueue<StatusChangedEvent> queue, Func<StatusChangedEvent, bool> match)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (DateTime.UtcNow < deadline)
        {
            if (queue.FirstOrDefault(match) is { } found)
            {
                return found;
            }

            await Task.Delay(20);
        }

        throw new TimeoutException("No llegó el estado esperado.");
    }

    [Fact]
    public async Task Agregar_o_borrar_una_carpeta_de_perfil_emite_el_estado_con_la_lista_nueva()
    {
        await using var host = await TestHost.StartAsync();
        var queue = new System.Collections.Concurrent.ConcurrentQueue<StatusChangedEvent>();
        host.Host.Services.Runtime.EventRaised += e =>
        {
            if (e is StatusChangedEvent status)
            {
                queue.Enqueue(status);
            }
        };

        host.WriteProfile("demo", Profiles.Plain());
        var added = await NextStatusAsync(queue, s => s.Status.Profiles.Any(p => p.Id == "demo"));
        Assert.Single(added.Status.Profiles);

        Directory.Delete(Path.Combine(host.ProfilesDirectory, "demo"), recursive: true);
        var removed = await NextStatusAsync(queue, s => s.Status.Profiles.Count == 0);
        Assert.Empty(removed.Status.Profiles);
    }

    [Fact]
    public async Task Editar_un_perfil_que_ya_estaba_no_emite_estado()
    {
        await using var host = await TestHost.StartAsync();
        host.WriteProfile("demo", Profiles.Plain());
        await host.Host.Services.Runtime.ReloadProfileAsync("demo");
        var reloaded = new System.Collections.Concurrent.ConcurrentQueue<ProfileReloadedEvent>();
        var statuses = new System.Collections.Concurrent.ConcurrentQueue<StatusChangedEvent>();
        host.Host.Services.Runtime.EventRaised += e =>
        {
            if (e is ProfileReloadedEvent r)
            {
                reloaded.Enqueue(r);
            }
            else if (e is StatusChangedEvent s)
            {
                statuses.Enqueue(s);
            }
        };

        host.WriteProfile("demo", Profiles.Plain(title: "Otro título"));
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (reloaded.IsEmpty && DateTime.UtcNow < deadline)
        {
            await Task.Delay(20);
        }

        Assert.False(reloaded.IsEmpty);
        Assert.Empty(statuses);
    }
}
