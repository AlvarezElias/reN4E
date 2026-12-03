using System.Net;
using ReN4.Core.Runtime;
using ReN4.Host.Runtime;

namespace ReN4.Host.Tests;

public class RuntimeApiTests
{
    [Fact]
    public async Task Estado_sin_motor_informa_equipo_no_conectado_y_lista_los_perfiles()
    {
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();
        await client.CreateProfileAsync(Profiles.WithCommand());

        using var response = await client.GetAsync("/api/status");
        var status = await ApiClient.ReadAsync(response);
        Assert.Equal("owner", status.GetProperty("userId").GetString());
        Assert.Equal("Disconnected", status.GetProperty("device").GetProperty("connection").GetString());
        var profile = Assert.Single(status.GetProperty("profiles").EnumerateArray());
        Assert.Equal("demo", profile.GetProperty("id").GetString());
        Assert.Equal(1, profile.GetProperty("pendingApprovals").GetInt32());
    }

    [Fact]
    public async Task Estado_con_un_runtime_inyectado_usa_ese_runtime()
    {
        await using var host = await TestHost.StartAsync(fakeRuntime: true);
        var client = await host.LoginAsync();
        using var response = await client.GetAsync("/api/status");
        var device = (await ApiClient.ReadAsync(response)).GetProperty("device");
        Assert.Equal("Connected", device.GetProperty("connection").GetString());
        Assert.Equal(80, device.GetProperty("brightness").GetInt32());
    }

    [Fact]
    public async Task Sesion_informa_usuario_token_CSRF_y_puerto()
    {
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();
        using var response = await client.GetAsync("/api/session");
        var session = await ApiClient.ReadAsync(response);
        Assert.Equal("owner", session.GetProperty("userId").GetString());
        Assert.Equal(host.Port, session.GetProperty("port").GetInt32());
        Assert.Equal(client.Csrf, session.GetProperty("csrfToken").GetString());
        Assert.False(string.IsNullOrWhiteSpace(session.GetProperty("displayName").GetString()));
    }

    [Fact]
    public async Task Lista_los_usuarios_y_marca_el_activo()
    {
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();
        host.Clock.Advance(TimeSpan.FromMinutes(1));
        host.Db.Users.Create("ana", "Ana");

        using var response = await client.GetAsync("/api/users");
        var users = (await ApiClient.ReadAsync(response)).EnumerateArray().ToList();
        Assert.Equal(["owner", "ana"], users.Select(u => u.GetProperty("id").GetString()));
        Assert.Equal([true, false], users.Select(u => u.GetProperty("active").GetBoolean()));
    }

    [Fact]
    public async Task Cambiar_de_usuario_cambia_los_perfiles_el_estado_y_lo_recuerda()
    {
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();
        await client.CreateProfileAsync(Profiles.Plain(id: "de-owner"));
        host.Db.Users.Create("ana", "Ana");

        using var switched = await client.SendAsync(HttpMethod.Put, "/api/users/active", ApiClient.Json("""{ "id": "ana" }"""));
        Assert.Equal(HttpStatusCode.OK, switched.StatusCode);

        using var profiles = await client.GetAsync("/api/profiles");
        Assert.Equal(0, (await ApiClient.ReadAsync(profiles)).GetArrayLength());
        using var status = await client.GetAsync("/api/status");
        Assert.Equal("ana", (await ApiClient.ReadAsync(status)).GetProperty("userId").GetString());
        Assert.Equal("ana", host.Db.AppState.GetActiveUserId());

        await client.CreateProfileAsync(Profiles.Plain(id: "de-ana"));
        Assert.True(File.Exists(Path.Combine(host.Root, "users", "ana", "profiles", "de-ana", "profile.json")));
        Assert.False(Directory.Exists(Path.Combine(host.Root, "users", "owner", "profiles", "de-ana")));
    }

    [Fact]
    public async Task Cambiar_a_un_usuario_que_no_existe_responde_404_y_no_cambia_nada()
    {
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();
        using var response = await client.SendAsync(HttpMethod.Put, "/api/users/active", ApiClient.Json("""{ "id": "nadie" }"""));
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("owner", host.Db.AppState.GetActiveUserId());
    }

    [Fact]
    public async Task Cambiar_de_usuario_pasa_por_el_runtime()
    {
        await using var host = await TestHost.StartAsync(fakeRuntime: true);
        var client = await host.LoginAsync();
        host.Db.Users.Create("ana", "Ana");
        using var response = await client.SendAsync(HttpMethod.Put, "/api/users/active", ApiClient.Json("""{ "id": "ana" }"""));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("switch:ana", host.Runtime!.Calls);
    }

    [Fact]
    public async Task Si_el_runtime_rechaza_el_cambio_de_usuario_no_se_cambia()
    {
        await using var host = await TestHost.StartAsync(fakeRuntime: true);
        var client = await host.LoginAsync();
        host.Db.Users.Create("ana", "Ana");
        host.Runtime!.Result = RuntimeCommandResult.Fail("El motor está ocupado.");

        using var response = await client.SendAsync(HttpMethod.Put, "/api/users/active", ApiClient.Json("""{ "id": "ana" }"""));
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("El motor está ocupado.", (await ApiClient.ReadAsync(response)).GetProperty("error").GetString());
        Assert.Equal("owner", host.Db.AppState.GetActiveUserId());
    }

    [Fact]
    public async Task Comandos_de_equipo_sin_motor_responden_409_con_un_mensaje_claro()
    {
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();
        await client.CreateProfileAsync(Profiles.Plain());

        using var activate = await client.SendAsync(HttpMethod.Post, "/api/profiles/demo/activate");
        using var brightness = await client.SendAsync(HttpMethod.Put, "/api/device/brightness", ApiClient.Json("""{ "value": 50 }"""));
        using var test = await client.PostJsonAsync("/api/profiles/demo/test-action", """{ "pointer": "/pages/0/keys/1,1/onPress" }""");

        foreach (var response in new[] { activate, brightness, test })
        {
            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
            Assert.Contains("no está conectado", (await ApiClient.ReadAsync(response)).GetProperty("error").GetString());
        }
    }

    [Fact]
    public async Task Los_comandos_llegan_al_runtime_con_sus_parametros()
    {
        await using var host = await TestHost.StartAsync(fakeRuntime: true);
        var client = await host.LoginAsync();

        using var activate = await client.PostJsonAsync("/api/profiles/demo/activate", """{ "pageId": "p2" }""");
        using var activateNoBody = await client.SendAsync(HttpMethod.Post, "/api/profiles/otro/activate");
        using var brightness = await client.SendAsync(HttpMethod.Put, "/api/device/brightness", ApiClient.Json("""{ "value": 35 }"""));
        using var test = await client.PostJsonAsync("/api/profiles/demo/test-action", """{ "pointer": "/pages/0/keys/1,1/onPress" }""");

        Assert.All(new[] { activate, activateNoBody, brightness, test }, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
        Assert.Equal(
            ["activate:demo:p2", "activate:otro:", "brightness:35", "test:demo:/pages/0/keys/1,1/onPress"],
            host.Runtime!.Calls);
    }

    [Theory]
    [InlineData("""{ "value": 101 }""")]
    [InlineData("""{ "value": -1 }""")]
    [InlineData("""{ }""")]
    public async Task Brillo_fuera_de_rango_responde_422_y_no_llega_al_runtime(string body)
    {
        await using var host = await TestHost.StartAsync(fakeRuntime: true);
        var client = await host.LoginAsync();
        using var response = await client.SendAsync(HttpMethod.Put, "/api/device/brightness", ApiClient.Json(body));
        Assert.Equal((HttpStatusCode)422, response.StatusCode);
        Assert.Empty(host.Runtime!.Calls);
    }

    [Theory]
    [InlineData("""{ "pointer": "sin-barra" }""")]
    [InlineData("""{ "pointer": "" }""")]
    [InlineData("""{ }""")]
    public async Task Probar_accion_con_un_puntero_invalido_responde_400(string body)
    {
        await using var host = await TestHost.StartAsync(fakeRuntime: true);
        var client = await host.LoginAsync();
        using var response = await client.PostJsonAsync("/api/profiles/demo/test-action", body);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(host.Runtime!.Calls);
    }

    [Fact]
    public async Task Activar_con_un_id_de_perfil_invalido_responde_404()
    {
        await using var host = await TestHost.StartAsync(fakeRuntime: true);
        var client = await host.LoginAsync();
        using var response = await client.SendAsync(HttpMethod.Post, "/api/profiles/MAL/activate");
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Empty(host.Runtime!.Calls);
    }

    [Fact]
    public async Task El_runtime_sin_conexion_emite_eventos_al_recargar()
    {
        await using var host = await TestHost.StartAsync();
        var offline = Assert.IsType<OfflineDeckRuntime>(host.Host.Services.Runtime);
        var events = new List<RuntimeEvent>();
        offline.EventRaised += events.Add;
        host.WriteProfile("demo", Profiles.WithCommand());

        var result = await offline.ReloadProfileAsync("demo");

        Assert.True(result.Ok);
        var reloaded = Assert.IsType<ProfileReloadedEvent>(Assert.Single(events));
        Assert.Equal("demo", reloaded.ProfileId);
        Assert.NotNull(reloaded.Revision);
        Assert.Equal(1, offline.GetStatus().Profiles.Single().PendingApprovals);
    }

    [Fact]
    public async Task El_runtime_sin_conexion_no_se_rompe_con_un_manejador_que_lanza_excepciones()
    {
        await using var host = await TestHost.StartAsync();
        var offline = (OfflineDeckRuntime)host.Host.Services.Runtime;
        offline.EventRaised += _ => throw new InvalidOperationException("falla");
        var result = await offline.ReloadProfileAsync("demo");
        Assert.True(result.Ok);
    }

    [Fact]
    public async Task Un_perfil_roto_en_disco_aparece_en_el_estado_con_errores()
    {
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();
        host.WriteProfile("roto", "no es json");
        // Saving any profile makes the offline runtime re-read every profile on disk.
        await client.CreateProfileAsync(Profiles.Plain());
        using var response = await client.GetAsync("/api/status");
        var profile = (await ApiClient.ReadAsync(response)).GetProperty("profiles").EnumerateArray().Single(p => p.GetProperty("id").GetString() == "roto");
        Assert.True(profile.GetProperty("errors").GetInt32() > 0);
    }
}
