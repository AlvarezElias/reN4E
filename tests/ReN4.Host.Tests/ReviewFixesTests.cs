using System.Net;
using Microsoft.Extensions.Logging;
using ReN4.Core.Runtime;
using ReN4.Host.Api;
using ReN4.Host.Logging;
using ReN4.Host.Profiles;
using ReN4.Host.Runtime;
using ReN4.Storage;

namespace ReN4.Host.Tests;

/// <summary>Sessions closed by the CLI, hardened host.json handling, log redaction forms and runtime races.</summary>
[System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
public class ReviewFixesTests
{
    // ---- sessions -----------------------------------------------------------------------------

    [Fact]
    public async Task Sesenta_y_cinco_approve_seguidos_no_le_quitan_la_sesion_al_editor()
    {
        using var home = new CliHome();
        await using var host = await TestHost.StartAsync(fakeRuntime: true, root: home.Root);
        host.WriteProfile("demo", Profiles.WithCommand());
        var editor = await host.LoginAsync();

        for (var i = 0; i < 65; i++)
        {
            var result = await home.RunAsync("approve", "demo", "--list");
            Assert.Equal(0, result.Exit);
        }

        using var response = await editor.GetAsync("/api/profiles");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var save = await editor.PutJsonAsync("/api/profiles/demo", Profiles.WithCommand(), ifMatch: "\"x\"");
        Assert.NotEqual(HttpStatusCode.Unauthorized, save.StatusCode);
    }

    [Fact]
    public async Task Delete_api_session_cierra_la_sesion_y_pide_cookie_origen_y_csrf()
    {
        await using var host = await TestHost.StartAsync(fakeRuntime: true);
        var client = await host.LoginAsync();

        using var noCsrf = await client.SendAsync(HttpMethod.Delete, "/api/session", csrfToken: null);
        Assert.Equal(HttpStatusCode.Forbidden, noCsrf.StatusCode);
        using var noOrigin = await client.SendAsync(HttpMethod.Delete, "/api/session", origin: false);
        Assert.Equal(HttpStatusCode.Forbidden, noOrigin.StatusCode);
        using var noCookie = await client.SendAsync(HttpMethod.Delete, "/api/session", session: false);
        Assert.Equal(HttpStatusCode.Unauthorized, noCookie.StatusCode);
        using var still = await client.GetAsync("/api/profiles");
        Assert.Equal(HttpStatusCode.OK, still.StatusCode);

        using var closed = await client.DeleteAsync("/api/session");
        Assert.Equal(HttpStatusCode.NoContent, closed.StatusCode);
        using var after = await client.GetAsync("/api/profiles");
        Assert.Equal(HttpStatusCode.Unauthorized, after.StatusCode);
    }

    [Fact]
    public async Task Un_approve_deja_el_numero_de_sesiones_como_estaba()
    {
        using var home = new CliHome();
        await using var host = await TestHost.StartAsync(fakeRuntime: true, root: home.Root);
        host.WriteProfile("demo", Profiles.WithCommand());
        var other = await host.LoginAsync();

        await home.RunAsync("approve", "demo");

        // Closing the CLI session must not have closed anyone else's.
        using var response = await other.GetAsync("/api/session");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    // ---- host.json ----------------------------------------------------------------------------

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    [InlineData(70000)]
    public async Task Un_host_json_con_puerto_fuera_de_rango_no_lanza_y_se_trata_como_sin_host(int port)
    {
        using var home = new CliHome();
        await home.RunAsync("users");
        RunFile.Write(DataPaths.FromRoot(home.Root), new RunInfo(port, Environment.ProcessId, "x", DateTimeOffset.UtcNow));

        var open = await home.RunAsync("open");
        Assert.Equal(2, open.Exit);
        Assert.Contains("ren4 no está en ejecución", open.Error);

        await home.WriteProfileAsync("demo", Profiles.WithCommand());
        var approve = await home.RunAsync("approve", "demo");
        Assert.Equal(0, approve.Exit);
    }

    [Fact]
    public async Task Si_el_host_no_responde_los_mensajes_sugieren_cerrar_ren4_o_borrar_host_json()
    {
        using var home = new CliHome();
        await using var host = await TestHost.StartAsync(fakeRuntime: true, root: home.Root);
        var file = RunFile.FilePath(DataPaths.FromRoot(home.Root));
        RunFile.Write(DataPaths.FromRoot(home.Root), new RunInfo(1, Environment.ProcessId, host.Host.Secret, DateTimeOffset.UtcNow));

        var approve = await home.RunAsync("approve", "demo");
        var open = await home.RunAsync("open");

        foreach (var result in new[] { approve, open })
        {
            Assert.Equal(2, result.Exit);
            Assert.Contains("No se pudo contactar con ren4", result.Error);
            Assert.Contains("ciérralo o borra " + file, result.Error);
        }
    }

    [Fact]
    public async Task Un_secreto_rechazado_tambien_sugiere_borrar_host_json()
    {
        using var home = new CliHome();
        await using var host = await TestHost.StartAsync(fakeRuntime: true, root: home.Root);
        RunFile.Write(DataPaths.FromRoot(home.Root), new RunInfo(host.Port, Environment.ProcessId, "otro", DateTimeOffset.UtcNow));

        var result = await home.RunAsync("approve", "demo");

        Assert.Equal(2, result.Exit);
        Assert.Contains("HTTP 401", result.Error);
        Assert.Contains("borra", result.Error);
    }

    // ---- approve against the host -------------------------------------------------------------

    [Theory]
    [InlineData(".")]
    [InlineData("..")]
    [InlineData("Mayusculas")]
    public async Task Un_id_invalido_con_el_host_en_marcha_dice_que_no_existe_el_perfil(string id)
    {
        using var home = new CliHome();
        await using var host = await TestHost.StartAsync(fakeRuntime: true, root: home.Root);

        var list = await home.RunAsync("approve", id);
        var path = await home.RunAsync("approve", id, "--path", "/pages/0/keys/1,1/onPress");

        foreach (var result in new[] { list, path })
        {
            Assert.Equal(2, result.Exit);
            Assert.Contains($"No existe el perfil \"{id}\".", result.Error);
        }
    }

    [Fact]
    public async Task Si_un_post_falla_a_mitad_de_all_se_informa_cuales_quedaron_aprobadas()
    {
        const string twoCommands = """
            { "schemaVersion": 1, "id": "demo", "name": "Demo", "pages": [ { "id": "p1", "keys": {
              "1,1": { "onPress": { "type": "terminal.run", "command": "uno" } },
              "1,2": { "onPress": { "type": "terminal.run", "command": "dos" } } } } ] }
            """;
        using var home = new CliHome();
        await using var host = await TestHost.StartAsync(fakeRuntime: true, root: home.Root);
        host.WriteProfile("demo", twoCommands);
        // After the first approval is reloaded, someone breaks the file: the second POST is refused.
        host.Runtime!.OnCall = call =>
        {
            if (call == "reload:demo")
            {
                host.WriteProfile("demo", "{ esto no es json");
            }
        };

        var result = await home.RunAsync("approve", "demo", "--all");

        Assert.Equal(2, result.Exit);
        Assert.Contains("Quedaron aprobadas antes del fallo (1 de 2): /pages/0/keys/1,1/onPress", result.Error);
    }

    // ---- redaction forms ----------------------------------------------------------------------

    [Theory]
    [InlineData("{\"code\":\"VALOR-1\"}")]
    [InlineData("{\"csrfToken\":\"VALOR-1\"}")]
    [InlineData("\"X-ReN4-CSRF\": \"VALOR-1\"")]
    [InlineData("x-ren4-csrf = VALOR-1")]
    [InlineData("ren4_session=\"VALOR-1\"")]
    [InlineData("GET /auth%3Fcode%3DVALOR-1 HTTP/1.1")]
    [InlineData("GET /auth?code=VALOR-1&x=1")]
    [InlineData("COOKIE: REN4_SESSION=VALOR-1; path=/")]
    [InlineData("CsrfToken: VALOR-1")]
    [InlineData("{\"secret\": \"VALOR-1\"}")]
    [InlineData("/auth%26code%3DVALOR-1")]
    public void El_redactor_oculta_cada_forma_conocida(string text)
    {
        var redacted = new LogRedactor().Redact(text);

        Assert.DoesNotContain("VALOR-1", redacted);
        Assert.Contains(LogRedactor.Mask, redacted);
    }

    [Fact]
    public void El_redactor_no_toca_el_texto_normal()
    {
        const string text = "Perfil activado: \"demo\"; error code: 5 en /pages/0/keys/1,1/onPress";
        Assert.Equal(text, new LogRedactor().Redact(text));
    }

    // ---- runtime ------------------------------------------------------------------------------

    private sealed class Rig : IDisposable
    {
        private readonly string _root = Path.Combine(Path.GetTempPath(), "ren4-rig-" + Guid.NewGuid().ToString("N"));

        public Rig()
        {
            Db = Ren4Database.Open(DataPaths.FromRoot(_root), TimeProvider.System).Value!;
            Db.Users.EnsureOwner("tester");
            Db.Users.Create("ana", "Ana");
            Workspace = UserWorkspace.Create(Db, null).Value!;
            Runtime = new OfflineDeckRuntime(Db, Workspace, new ProfileCatalog(Db, Workspace), TimeProvider.System, TimeSpan.FromMilliseconds(20));
        }

        public Ren4Database Db { get; }

        public UserWorkspace Workspace { get; }

        public OfflineDeckRuntime Runtime { get; }

        public void Put(string user, string id)
        {
            var directory = Path.Combine(_root, "users", user, "profiles", id);
            Directory.CreateDirectory(directory);
            File.WriteAllText(Path.Combine(directory, "profile.json"), Profiles.Plain(id: id));
        }

        public void Dispose()
        {
            Runtime.Dispose();
            Ren4Database.ReleaseConnections();
            if (Directory.Exists(_root))
            {
                Directory.Delete(_root, recursive: true);
            }
        }
    }

    [Fact]
    public async Task Recargas_simultaneas_terminan_sin_errores_y_dejan_la_lista_correcta()
    {
        using var rig = new Rig();
        rig.Put("owner", "uno");
        await rig.Runtime.InitializeAsync();

        var reloads = Enumerable.Range(0, 30).Select(_ => rig.Runtime.ReloadProfileAsync("uno")).ToArray();
        var results = await Task.WhenAll(reloads);

        Assert.All(results, r => Assert.True(r.Ok));
        Assert.Equal(["uno"], rig.Runtime.GetStatus().Profiles.Select(p => p.Id));
    }

    [Fact]
    public async Task Cambiar_de_usuario_durante_una_recarga_no_deja_la_lista_del_usuario_anterior()
    {
        using var rig = new Rig();
        rig.Put("owner", "del-dueno");
        rig.Put("ana", "de-ana");
        await rig.Runtime.InitializeAsync();

        for (var i = 0; i < 20; i++)
        {
            var reload = rig.Runtime.ReloadProfileAsync("del-dueno");
            var switched = await rig.Runtime.SwitchUserAsync(i % 2 == 0 ? "ana" : "owner");
            await reload;
            Assert.True(switched.Ok);

            var status = rig.Runtime.GetStatus();
            var expected = status.UserId == "ana" ? "de-ana" : "del-dueno";
            Assert.Equal([expected], status.Profiles.Select(p => p.Id));
        }
    }

    [Fact]
    public async Task Liberar_el_runtime_con_una_recarga_en_curso_termina_y_no_publica_nada_despues()
    {
        using var rig = new Rig();
        rig.Put("owner", "uno");
        await rig.Runtime.InitializeAsync();
        var raised = 0;
        rig.Runtime.EventRaised += _ => Interlocked.Increment(ref raised);

        var reload = rig.Runtime.ReloadProfileAsync("uno");
        rig.Runtime.Dispose();
        await reload;
        var after = raised;
        await Task.Delay(100);

        Assert.Equal(after, raised);
    }

    // ---- host shutdown ------------------------------------------------------------------------

    private sealed class ThrowingRuntime : IDeckRuntime, IDisposable
    {
        public event Action<RuntimeEvent>? EventRaised
        {
            add { }
            remove { }
        }

        public RuntimeStatus GetStatus() => new()
        {
            UserId = "owner",
            Device = new DeviceStatus { Connection = DeviceConnection.Disconnected },
        };

        public Task<RuntimeCommandResult> SwitchUserAsync(string userId, CancellationToken cancellationToken = default) => Task.FromResult(RuntimeCommandResult.Success);

        public Task<RuntimeCommandResult> ActivateProfileAsync(string profileId, string? pageId = null, CancellationToken cancellationToken = default) => Task.FromResult(RuntimeCommandResult.Success);

        public Task<RuntimeCommandResult> ReloadProfileAsync(string profileId, CancellationToken cancellationToken = default) => Task.FromResult(RuntimeCommandResult.Success);

        public Task<RuntimeCommandResult> SetBrightnessAsync(int value, CancellationToken cancellationToken = default) => Task.FromResult(RuntimeCommandResult.Success);

        public Task<RuntimeCommandResult> TestActionAsync(string profileId, string actionPointer, CancellationToken cancellationToken = default) => Task.FromResult(RuntimeCommandResult.Success);

        public void Dispose() => throw new InvalidOperationException("falla al liberar");
    }

    [Fact]
    public async Task Si_el_runtime_falla_al_liberarse_el_registro_igual_se_cierra_con_todo_escrito()
    {
        var root = Path.Combine(Path.GetTempPath(), "ren4-dispose-" + Guid.NewGuid().ToString("N"));
        await using var host = await TestHost.StartAsync(configure: o => o with { FileLog = true, RuntimeFactory = _ => new ThrowingRuntime() }, root: root);
        var logPath = FileLoggerProvider.PathFor(DataPaths.FromRoot(root).LogsDirectory);

        await Assert.ThrowsAsync<InvalidOperationException>(() => host.Host.DisposeAsync().AsTask());

        var text = File.ReadAllText(logPath);
        Assert.Contains("se está cerrando", text);
        // The writer thread was joined: nothing is pending, and later lines are ignored instead of failing.
        host.Host.Services.Runtime.GetStatus();
    }

    [Fact]
    public void Un_registro_cerrado_ignora_lineas_nuevas_sin_fallar()
    {
        var folder = Path.Combine(Path.GetTempPath(), "ren4-closed-" + Guid.NewGuid().ToString("N"));
        try
        {
            var provider = new FileLoggerProvider(folder, TimeProvider.System);
            var logger = provider.CreateLogger("P");
            logger.LogInformation("antes");
            provider.Dispose();
            provider.Dispose();
            logger.LogInformation("después");

            Assert.Single(File.ReadAllLines(FileLoggerProvider.PathFor(folder)));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
