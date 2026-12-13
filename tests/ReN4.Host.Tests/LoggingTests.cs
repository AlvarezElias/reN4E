using Microsoft.Extensions.Logging;
using ReN4.Core.Runtime;
using ReN4.Core.Validation;
using ReN4.Host.Logging;
using ReN4.Storage;

namespace ReN4.Host.Tests;

[System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
public sealed class LoggingTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "ren4-log-tests-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    private string LogPath => FileLoggerProvider.PathFor(_folder);

    private static DateTimeOffset Now => new(2026, 1, 15, 12, 0, 0, TimeSpan.Zero);

    // ---- file, rotation, permissions ----------------------------------------------------------

    [Fact]
    public void Escribe_lineas_con_fecha_nivel_y_categoria()
    {
        using (var provider = new FileLoggerProvider(_folder, new FakeClock()))
        {
            provider.CreateLogger("Prueba").LogInformation("Hola {Nombre}", "mundo");
            provider.CreateLogger("Prueba").LogWarning("Cuidado");
        }

        var lines = File.ReadAllLines(LogPath);
        Assert.Equal(2, lines.Length);
        Assert.Equal("2026-01-15T12:00:00.000Z INF Prueba: Hola mundo", lines[0]);
        Assert.Contains(" WRN Prueba: Cuidado", lines[1]);
    }

    [Fact]
    public void Un_mensaje_con_saltos_de_linea_sigue_siendo_una_sola_linea()
    {
        using (var provider = new FileLoggerProvider(_folder, new FakeClock()))
        {
            provider.CreateLogger("P").LogInformation("uno\ndos\r\n2026-01-15T12:00:00.000Z ERR Falso: entrada inventada");
        }

        Assert.Single(File.ReadAllLines(LogPath));
    }

    [Fact]
    public void Una_excepcion_aporta_su_tipo_y_mensaje_pero_no_la_pila()
    {
        using (var provider = new FileLoggerProvider(_folder, new FakeClock()))
        {
            provider.CreateLogger("P").LogError(new InvalidOperationException("falló"), "Error al atender");
        }

        var line = Assert.Single(File.ReadAllLines(LogPath));
        Assert.Contains("Error al atender | InvalidOperationException: falló", line);
    }

    [Fact]
    public void El_archivo_y_la_carpeta_son_privados()
    {
        using (var provider = new FileLoggerProvider(_folder, new FakeClock()))
        {
            provider.CreateLogger("P").LogInformation("x");
        }

        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(LogPath));
        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute, File.GetUnixFileMode(_folder));
    }

    [Fact]
    public void Un_archivo_anterior_con_permisos_amplios_se_restringe()
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllText(LogPath, "viejo\n");
        File.SetUnixFileMode(LogPath, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead);

        using (var provider = new FileLoggerProvider(_folder, new FakeClock()))
        {
            provider.CreateLogger("P").LogInformation("nuevo");
        }

        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(LogPath));
        Assert.StartsWith("viejo", File.ReadAllText(LogPath));
    }

    [Fact]
    public void Rota_por_tamano_y_conserva_como_maximo_cinco_archivos()
    {
        using (var provider = new FileLoggerProvider(_folder, new FakeClock(), maxBytes: 2000))
        {
            var logger = provider.CreateLogger("P");
            for (var i = 0; i < 400; i++)
            {
                logger.LogInformation("linea numero {N} con relleno para ocupar espacio", i);
            }
        }

        var names = Directory.GetFiles(_folder).Select(f => Path.GetFileName(f)!).Order(StringComparer.Ordinal).ToArray();
        Assert.Equal(["ren4.1.log", "ren4.2.log", "ren4.3.log", "ren4.4.log", "ren4.log"], names);
        foreach (var file in Directory.GetFiles(_folder))
        {
            Assert.True(new FileInfo(file).Length <= 2000, file);
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(file));
        }
    }

    [Fact]
    public void La_rotacion_deja_lo_mas_nuevo_en_ren4_log_y_lo_mas_viejo_en_el_ultimo()
    {
        using (var provider = new FileLoggerProvider(_folder, new FakeClock(), maxBytes: 300, maxFiles: 3))
        {
            var logger = provider.CreateLogger("P");
            for (var i = 0; i < 30; i++)
            {
                logger.LogInformation("registro {N:00}", i);
            }
        }

        Assert.Equal(["ren4.1.log", "ren4.2.log", "ren4.log"], Directory.GetFiles(_folder).Select(f => Path.GetFileName(f)!).Order(StringComparer.Ordinal).ToArray());
        Assert.Contains("registro 29", File.ReadAllText(LogPath));
        var first = File.ReadAllLines(Path.Combine(_folder, "ren4.2.log"))[0];
        var second = File.ReadAllLines(Path.Combine(_folder, "ren4.1.log"))[0];
        Assert.True(string.CompareOrdinal(first, second) < 0);
    }

    [Fact]
    public void Los_limites_por_defecto_son_5_MB_y_5_archivos()
    {
        Assert.Equal(5 * 1024 * 1024, FileLoggerProvider.DefaultMaxBytes);
        Assert.Equal(5, FileLoggerProvider.DefaultMaxFiles);
    }

    [Fact]
    public void Registrar_no_espera_al_disco_y_cerrar_escribe_todo_lo_pendiente()
    {
        var provider = new FileLoggerProvider(_folder, new FakeClock());
        var logger = provider.CreateLogger("P");
        for (var i = 0; i < 1000; i++)
        {
            logger.LogInformation("n{N}", i);
        }

        provider.Dispose();
        Assert.Equal(1000, File.ReadAllLines(LogPath).Length);
        logger.LogInformation("después de cerrar");
        Assert.Equal(1000, File.ReadAllLines(LogPath).Length);
    }

    // ---- secrets ------------------------------------------------------------------------------

    [Fact]
    public void Un_secreto_conocido_nunca_aparece_en_el_archivo()
    {
        const string secret = "secreto-de-prueba-123456";
        using (var provider = new FileLoggerProvider(_folder, new FakeClock()))
        {
            provider.Redactor.AddSecret(secret);
            provider.CreateLogger("P").LogWarning("El secreto es {Secret} y vuelve a salir: {Secret}", secret, secret);
            provider.CreateLogger("P").LogError(new IOException($"falló con {secret}"), "otro");
        }

        var text = File.ReadAllText(LogPath);
        Assert.DoesNotContain(secret, text);
        Assert.Contains(LogRedactor.Mask, text);
    }

    [Theory]
    [InlineData("GET /auth?code=AbC123_-xyz HTTP/1.1", "AbC123_-xyz")]
    [InlineData("Cookie: ren4_session=sesion-que-no-debe-salir; otra=1", "sesion-que-no-debe-salir")]
    [InlineData("X-ReN4-CSRF: token-csrf-de-prueba", "token-csrf-de-prueba")]
    [InlineData("{\"secret\":\"valor-del-secreto\"}", "valor-del-secreto")]
    public void Los_codigos_cookies_y_tokens_se_ocultan_aunque_no_se_conozcan(string message, string hidden)
    {
        using (var provider = new FileLoggerProvider(_folder, new FakeClock()))
        {
            provider.CreateLogger("P").LogWarning("{Message}", message);
        }

        var text = File.ReadAllText(LogPath);
        Assert.DoesNotContain(hidden, text);
        Assert.Contains(LogRedactor.Mask, text);
    }

    // ---- runtime events -----------------------------------------------------------------------

    private static RuntimeStatus Status(DeviceConnection connection, string? profile = null) => new()
    {
        UserId = "owner",
        Device = new DeviceStatus { Connection = connection, ModelName = "N4E de prueba", Firmware = "V0.0", Brightness = 50 },
        ActiveProfileId = profile,
    };

    private string Relay(Action<RuntimeEventLog> feed)
    {
        using (var provider = new FileLoggerProvider(_folder, new FakeClock()))
        {
            feed(new RuntimeEventLog(provider.CreateLogger("ReN4")));
        }

        return File.Exists(LogPath) ? File.ReadAllText(LogPath) : "";
    }

    [Fact]
    public void Registra_equipo_conectado_desconectado_y_perfil_activado_solo_cuando_cambian()
    {
        var text = Relay(log =>
        {
            log.Handle(new StatusChangedEvent { At = Now, Status = Status(DeviceConnection.Disconnected) });
            log.Handle(new StatusChangedEvent { At = Now, Status = Status(DeviceConnection.Connected, "demo") });
            log.Handle(new StatusChangedEvent { At = Now, Status = Status(DeviceConnection.Connected, "demo") });
            log.Handle(new StatusChangedEvent { At = Now, Status = Status(DeviceConnection.Connected, "otro") });
            log.Handle(new StatusChangedEvent { At = Now, Status = Status(DeviceConnection.Disconnected, "otro") });
        });

        Assert.Equal(1, Count(text, "Equipo conectado: N4E de prueba, firmware V0.0"));
        Assert.Equal(1, Count(text, "Equipo desconectado"));
        Assert.Equal(1, Count(text, "Perfil activado: \"demo\""));
        Assert.Equal(1, Count(text, "Perfil activado: \"otro\""));
    }

    [Fact]
    public void Registra_recargas_con_problemas_pero_no_las_correctas()
    {
        var issues = new[] { new ValidationIssue(IssueSeverity.Error, "/pages/0", "x", "texto del problema") };
        var text = Relay(log =>
        {
            log.Handle(new ProfileReloadedEvent { At = Now, ProfileId = "bien", Revision = "r1" });
            log.Handle(new ProfileReloadedEvent { At = Now, ProfileId = "mal", Revision = "r2", KeptPrevious = true, Issues = issues });
        });

        Assert.DoesNotContain("bien", text);
        Assert.Contains("Recarga con problemas: el perfil \"mal\"", text);
    }

    [Fact]
    public void Registra_acciones_fallidas_y_bloqueadas_con_tipo_ruta_y_motivo()
    {
        var text = Relay(log =>
        {
            log.Handle(new ActionRunEvent
            {
                At = Now, ProfileId = "demo", ActionPointer = "/pages/0/keys/1,1/onPress", ActionType = "terminal.run",
                Outcome = ActionOutcome.Failed, Message = "El comando terminó con código 2.",
            });
            log.Handle(new ActionRunEvent
            {
                At = Now, ProfileId = "demo", ActionPointer = "/pages/0/keys/1,2/onPress", ActionType = "text.type",
                Outcome = ActionOutcome.Blocked, Message = "Falta el permiso de Accesibilidad.",
            });
            log.Handle(new ActionRunEvent
            {
                At = Now, ProfileId = "demo", ActionPointer = "/pages/0/keys/1,3/onPress", ActionType = "media",
                Outcome = ActionOutcome.Succeeded,
            });
        });

        Assert.Contains("Acción fallida: terminal.run en demo/pages/0/keys/1,1/onPress", text);
        Assert.Contains("Acción bloqueada: text.type en demo/pages/0/keys/1,2/onPress", text);
        Assert.Contains("Motivo: El comando terminó con código 2.", text);
        Assert.Contains("Motivo: Falta el permiso de Accesibilidad.", text);
        Assert.DoesNotContain("media", text);
    }

    [Fact]
    public void Las_pulsaciones_no_se_registran()
    {
        var text = Relay(log => log.Handle(new ControlInputEvent { At = Now, Control = "keys/1,1", Input = ControlInput.Tap }));
        Assert.Equal("", text);
    }

    private static int Count(string text, string fragment) =>
        text.Split('\n').Count(l => l.Contains(fragment, StringComparison.Ordinal));

    // ---- in the host --------------------------------------------------------------------------

    [Fact]
    public async Task El_host_con_registro_escribe_arranque_eventos_y_cierre_sin_el_secreto()
    {
        string secret;
        string logPath;
        string text;
        var root = Path.Combine(_folder, "home");
        await using (var host = await TestHost.StartAsync(fakeRuntime: true, configure: o => o with { FileLog = true }, root: root))
        {
            secret = host.Host.Secret;
            logPath = FileLoggerProvider.PathFor(DataPaths.FromRoot(root).LogsDirectory);
            var client = await host.LoginAsync();

            host.Runtime!.Raise(new StatusChangedEvent { At = Now, Status = Status(DeviceConnection.Connected, "demo") });
            host.Runtime.Raise(new ActionRunEvent
            {
                At = Now, ProfileId = "demo", ActionPointer = "/pages/0/keys/1,1/onPress", ActionType = "terminal.run", Outcome = ActionOutcome.Failed,
            });
            using var rejected = await client.GetAsync("/api/profiles/%3Cx");
            Assert.NotNull(rejected);

            // The test host deletes its folder on disposal, so stop the server first and read the log here.
            await host.Host.DisposeAsync();
            text = File.ReadAllText(logPath);
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(logPath));
        }

        Assert.Contains("arrancó en el puerto", text);
        Assert.Contains("Equipo conectado", text);
        Assert.Contains("Perfil activado: \"demo\"", text);
        Assert.Contains("Acción fallida: terminal.run", text);
        Assert.Contains("se está cerrando", text);
        Assert.DoesNotContain(secret, text);
    }

    [Fact]
    public async Task Sin_FileLog_el_host_no_crea_registros()
    {
        var root = Path.Combine(_folder, "home");
        await using (await TestHost.StartAsync(fakeRuntime: true, root: root))
        {
        }

        Assert.False(File.Exists(FileLoggerProvider.PathFor(DataPaths.FromRoot(root).LogsDirectory)));
    }

    [Fact]
    public async Task Run_escribe_el_registro_y_doctor_muestra_su_ruta()
    {
        using var home = new CliHome();
        using var cancel = new CancellationTokenSource();
        var (context, output, _) = home.Context(cancel.Token);

        var running = Cli.CliApp.RunAsync(["run", "--port", "0", "--no-browser"], context);
        var deadline = DateTime.UtcNow.AddSeconds(15);
        while (!output.ToString().Contains("escuchando", StringComparison.Ordinal) && DateTime.UtcNow < deadline)
        {
            await Task.Delay(25);
        }

        await cancel.CancelAsync();
        Assert.Equal(0, await running.WaitAsync(TimeSpan.FromSeconds(15)));

        var logPath = Path.Combine(home.Root, "logs", "ren4.log");
        var text = File.ReadAllText(logPath);
        Assert.Contains("arrancó en el puerto", text);
        Assert.Contains("se está cerrando", text);

        var doctor = await home.RunAsync("doctor");
        Assert.Contains($"[OK] Registro: {logPath}", doctor.Out);
    }
}
