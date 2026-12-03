using ReN4.Host.Api;
using ReN4.Storage;

namespace ReN4.Host.Tests;

/// <summary>"ren4 approve" with ren4 running goes through the host's API, so the engine reloads right away.</summary>
public class ApproveViaHostTests
{
    private const string TwoCommands = """
        { "schemaVersion": 1, "id": "demo", "name": "Demo", "pages": [ { "id": "p1", "keys": {
          "1,1": { "onPress": { "type": "terminal.run", "command": "uno" } },
          "1,2": { "onPress": { "type": "terminal.run", "command": "dos" } } } } ] }
        """;

    private static int Reloads(TestHost host) => host.Runtime!.Calls.Count(c => c == "reload:demo");

    [Fact]
    public async Task Listar_con_el_host_en_marcha_muestra_lo_mismo_y_no_recarga_nada()
    {
        using var home = new CliHome();
        await using var host = await TestHost.StartAsync(fakeRuntime: true, root: home.Root);
        host.WriteProfile("demo", TwoCommands);

        var result = await home.RunAsync("approve", "demo");

        Assert.Equal(0, result.Exit);
        Assert.Contains("Acciones sensibles de \"demo\" (usuario \"owner\"):", result.Out);
        Assert.Contains("[pendiente] /pages/0/keys/1,1/onPress  terminal.run", result.Out);
        Assert.Contains("[pendiente] /pages/0/keys/1,2/onPress", result.Out);
        Assert.Equal(0, Reloads(host));
    }

    [Fact]
    public async Task Aprobar_todo_con_el_host_en_marcha_aprueba_y_hace_que_el_motor_recargue()
    {
        using var home = new CliHome();
        await using var host = await TestHost.StartAsync(fakeRuntime: true, root: home.Root);
        host.WriteProfile("demo", TwoCommands);

        var result = await home.RunAsync("approve", "demo", "--all");

        Assert.Equal(0, result.Exit);
        Assert.Contains("Aprobadas 2 acción(es) de \"demo\":", result.Out);
        Assert.Contains("/pages/0/keys/1,1/onPress  terminal.run", result.Out);
        Assert.Equal(2, Reloads(host));

        var list = await home.RunAsync("approve", "demo");
        Assert.DoesNotContain("[pendiente]", list.Out);
        Assert.Contains("[aprobada ] /pages/0/keys/1,2/onPress", list.Out);
        var again = await home.RunAsync("approve", "demo", "--all");
        Assert.Contains("No hay acciones pendientes en \"demo\".", again.Out);
        Assert.Equal(2, Reloads(host));
    }

    [Fact]
    public async Task Aprobar_una_ruta_con_el_host_en_marcha_aprueba_solo_esa_y_recarga()
    {
        using var home = new CliHome();
        await using var host = await TestHost.StartAsync(fakeRuntime: true, root: home.Root);
        host.WriteProfile("demo", TwoCommands);

        var result = await home.RunAsync("approve", "demo", "--path", "/pages/0/keys/1,2/onPress");

        Assert.Equal(0, result.Exit);
        Assert.Contains("Aprobada la acción en /pages/0/keys/1,2/onPress del perfil \"demo\".", result.Out);
        Assert.Equal(1, Reloads(host));
        var list = await home.RunAsync("approve", "demo");
        Assert.Contains("[pendiente] /pages/0/keys/1,1/onPress", list.Out);
        Assert.Contains("[aprobada ] /pages/0/keys/1,2/onPress", list.Out);
    }

    [Fact]
    public async Task Con_el_host_en_marcha_los_errores_salen_con_2_y_los_mismos_mensajes()
    {
        using var home = new CliHome();
        await using var host = await TestHost.StartAsync(fakeRuntime: true, root: home.Root);
        host.WriteProfile("demo", Profiles.WithCommand());
        host.WriteProfile("roto", Profiles.WithCommand(id: "roto", coordinate: "9,9"));

        var path = await home.RunAsync("approve", "demo", "--path", "/pages/0/keys/9,9/onPress");
        var missing = await home.RunAsync("approve", "nada", "--all");
        var broken = await home.RunAsync("approve", "roto", "--all");

        Assert.Equal(2, path.Exit);
        Assert.Contains("no corresponde a una acción sensible", path.Error);
        Assert.Equal(2, missing.Exit);
        Assert.Contains("No existe el perfil \"nada\"", missing.Error);
        Assert.Equal(2, broken.Exit);
        Assert.Contains("corrígelos antes de aprobar", broken.Error);
        Assert.Contains("/pages/0/keys/9,9", broken.Error);
        Assert.Empty(host.Runtime!.Calls);
    }

    [Fact]
    public async Task El_mal_uso_sale_con_1_con_o_sin_host()
    {
        using var home = new CliHome();
        await using var host = await TestHost.StartAsync(fakeRuntime: true, root: home.Root);

        Assert.Equal(1, (await home.RunAsync("approve")).Exit);
        var both = await home.RunAsync("approve", "demo", "--all", "--list");
        Assert.Equal(1, both.Exit);
        Assert.Contains("solo una de las opciones", both.Error);
    }

    [Fact]
    public async Task La_salida_es_identica_con_el_host_en_marcha_y_sin_el()
    {
        using var direct = new CliHome();
        await direct.WriteProfileAsync("demo", TwoCommands);
        using var viaHost = new CliHome();
        await using var host = await TestHost.StartAsync(fakeRuntime: true, root: viaHost.Root);
        host.WriteProfile("demo", TwoCommands);

        foreach (var args in new[]
        {
            new[] { "approve", "demo" },
            new[] { "approve", "demo", "--path", "/pages/0/keys/1,1/onPress" },
            new[] { "approve", "demo", "--list" },
            new[] { "approve", "demo", "--all" },
            new[] { "approve", "demo", "--all" },
            new[] { "approve", "nada" },
        })
        {
            var expected = await direct.RunAsync(args);
            var actual = await viaHost.RunAsync(args);
            Assert.Equal((expected.Exit, expected.Out, expected.Error), (actual.Exit, actual.Out, actual.Error));
        }
    }

    [Fact]
    public async Task Para_otro_usuario_escribe_directo_en_la_base_sin_tocar_al_motor()
    {
        using var home = new CliHome();
        await using var host = await TestHost.StartAsync(fakeRuntime: true, root: home.Root);
        host.Db.Users.Create("ana", "Ana");
        Directory.CreateDirectory(Path.Combine(home.Root, "users", "ana", "profiles", "demo"));
        File.WriteAllText(Path.Combine(home.Root, "users", "ana", "profiles", "demo", "profile.json"), Profiles.WithCommand());

        var result = await home.RunAsync("approve", "demo", "--all", "--user", "ana");

        Assert.Equal(0, result.Exit);
        Assert.Contains("Aprobadas 1 acción(es)", result.Out);
        Assert.Empty(host.Runtime!.Calls);
        var ana = await home.RunAsync("approve", "demo", "--user", "ana");
        Assert.Contains("[aprobada ]", ana.Out);
        Assert.Contains("usuario \"ana\"", ana.Out);

        var unknown = await home.RunAsync("approve", "demo", "--user", "nadie");
        Assert.Equal(1, unknown.Exit);
        Assert.Contains("No existe el usuario", unknown.Error);
    }

    [Fact]
    public async Task Indicar_el_usuario_que_el_host_ya_sirve_usa_el_host()
    {
        using var home = new CliHome();
        await using var host = await TestHost.StartAsync(fakeRuntime: true, root: home.Root);
        host.WriteProfile("demo", Profiles.WithCommand());

        var result = await home.RunAsync("approve", "demo", "--all", "--user", "owner");

        Assert.Equal(0, result.Exit);
        Assert.Equal(1, Reloads(host));
    }

    [Fact]
    public async Task Un_secreto_que_el_host_rechaza_sale_con_2_y_no_toca_la_base()
    {
        using var home = new CliHome();
        await using var host = await TestHost.StartAsync(fakeRuntime: true, root: home.Root);
        host.WriteProfile("demo", Profiles.WithCommand());
        RunFile.Write(DataPaths.FromRoot(home.Root), new RunInfo(host.Port, Environment.ProcessId, "secreto-equivocado", DateTimeOffset.UtcNow));

        var result = await home.RunAsync("approve", "demo", "--all");

        Assert.Equal(2, result.Exit);
        Assert.Contains("ren4 rechazó la solicitud (HTTP 401)", result.Error);
        var pending = await host.LoginAsync();
        using var list = await pending.GetAsync("/api/profiles/demo/approvals");
        Assert.False((await ApiClient.ReadAsync(list))[0].GetProperty("approved").GetBoolean());
    }

    [Fact]
    public async Task Un_host_que_no_responde_sale_con_2_con_un_mensaje_claro()
    {
        using var home = new CliHome();
        await using var host = await TestHost.StartAsync(fakeRuntime: true, root: home.Root);
        // The process is alive (this one) but nothing listens on that port.
        RunFile.Write(DataPaths.FromRoot(home.Root), new RunInfo(1, Environment.ProcessId, host.Host.Secret, DateTimeOffset.UtcNow));

        var result = await home.RunAsync("approve", "demo");

        Assert.Equal(2, result.Exit);
        Assert.Contains("No se pudo contactar con ren4 en el puerto 1", result.Error);
    }

    [Fact]
    public async Task Sin_el_host_en_marcha_sigue_escribiendo_directo_en_la_base()
    {
        using var home = new CliHome();
        await home.WriteProfileAsync("demo", Profiles.WithCommand());

        var approved = await home.RunAsync("approve", "demo", "--all");

        Assert.Equal(0, approved.Exit);
        Assert.Contains("Aprobadas 1 acción(es)", approved.Out);
        Assert.Contains("[aprobada ]", (await home.RunAsync("approve", "demo")).Out);
    }
}
