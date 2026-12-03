using System.Net;
using System.Text.Json;
using ReN4.Core.Actions;
using ReN4.Core.Json;
using ReN4.Core.Runtime;

namespace ReN4.Host.Tests;

public class ApprovalTests
{
    private const string Pointer = "/pages/0/keys/1,1/onPress";

    private static string Body(string path = Pointer, string profileId = "demo") =>
        $$"""{ "profileId": "{{profileId}}", "path": "{{path}}" }""";

    private static async Task<JsonElement> ListAsync(ApiClient client, string profileId = "demo")
    {
        using var response = await client.GetAsync($"/api/profiles/{profileId}/approvals");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await ApiClient.ReadAsync(response);
    }

    [Fact]
    public async Task Lista_las_acciones_sensibles_con_ruta_tipo_y_resumen()
    {
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();
        await client.CreateProfileAsync(Profiles.WithCommand(command: "ls -la"));

        var items = await ListAsync(client);
        var item = Assert.Single(items.EnumerateArray());
        Assert.Equal(Pointer, item.GetProperty("path").GetString());
        Assert.Equal("terminal.run", item.GetProperty("type").GetString());
        Assert.Equal("keys/1,1", item.GetProperty("control").GetString());
        Assert.Equal("onPress", item.GetProperty("slot").GetString());
        Assert.Contains("ls -la", item.GetProperty("summary").GetString());
        Assert.False(item.GetProperty("approved").GetBoolean());
        Assert.True(item.GetProperty("approvable").GetBoolean());
    }

    [Fact]
    public async Task Un_perfil_sin_acciones_sensibles_devuelve_una_lista_vacia()
    {
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();
        await client.CreateProfileAsync(Profiles.Plain());
        Assert.Equal(0, (await ListAsync(client)).GetArrayLength());
    }

    [Fact]
    public async Task Aprobar_guarda_la_clave_de_ApprovalKey_en_la_base_para_el_usuario()
    {
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();
        await client.CreateProfileAsync(Profiles.WithCommand());

        using var response = await client.PostJsonAsync("/api/approvals", Body());
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var profile = ProfileJson.Deserialize(await File.ReadAllTextAsync(Path.Combine(host.ProfilesDirectory, "demo", "profile.json")))!;
        var action = profile.Pages[0].Keys!["1,1"].OnPress!;
        Assert.True(host.Db.Approvals.IsApproved("owner", ApprovalKey.Compute(action, profile.Variables)));
        Assert.True((await ListAsync(client))[0].GetProperty("approved").GetBoolean());
    }

    [Fact]
    public async Task Revocar_quita_la_aprobacion()
    {
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();
        await client.CreateProfileAsync(Profiles.WithCommand());
        await client.PostJsonAsync("/api/approvals", Body());

        using var response = await client.SendAsync(HttpMethod.Delete, "/api/approvals", ApiClient.Json(Body()));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.False((await ApiClient.ReadAsync(response)).GetProperty("approved").GetBoolean());
        Assert.False((await ListAsync(client))[0].GetProperty("approved").GetBoolean());
        Assert.Empty(host.Db.Approvals.List("owner"));
    }

    [Fact]
    public async Task Editar_la_accion_invalida_la_aprobacion()
    {
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();
        var revision = await client.CreateProfileAsync(Profiles.WithCommand(command: "echo hola"));
        await client.PostJsonAsync("/api/approvals", Body());
        Assert.True((await ListAsync(client))[0].GetProperty("approved").GetBoolean());

        using var save = await client.PutJsonAsync("/api/profiles/demo", Profiles.WithCommand(command: "rm -rf algo"), revision);
        Assert.Equal(HttpStatusCode.OK, save.StatusCode);
        Assert.False((await ListAsync(client))[0].GetProperty("approved").GetBoolean());

        // Editing it back to the approved text makes the old approval valid again: it is tied to the content.
        var current = (await ApiClient.ReadAsync(save)).GetProperty("revision").GetString();
        using var back = await client.PutJsonAsync("/api/profiles/demo", Profiles.WithCommand(command: "echo hola"), current);
        Assert.Equal(HttpStatusCode.OK, back.StatusCode);
        Assert.True((await ListAsync(client))[0].GetProperty("approved").GetBoolean());
    }

    [Fact]
    public async Task Cambiar_una_variable_que_usa_la_accion_invalida_la_aprobacion()
    {
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();
        string WithVariable(string value) =>
            $$"""
            { "schemaVersion": 1, "id": "demo", "name": "Demo", "variables": { "repo": "{{value}}" },
              "pages": [ { "id": "p1", "keys": { "1,1": { "onPress": { "type": "terminal.run", "command": "cd ${repo}" } } } } ] }
            """;
        var revision = await client.CreateProfileAsync(WithVariable("/uno"));
        await client.PostJsonAsync("/api/approvals", Body());

        using var save = await client.PutJsonAsync("/api/profiles/demo", WithVariable("/dos"), revision);
        Assert.Equal(HttpStatusCode.OK, save.StatusCode);
        Assert.False((await ListAsync(client))[0].GetProperty("approved").GetBoolean());
    }

    [Fact]
    public async Task Mover_la_tecla_conserva_la_aprobacion()
    {
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();
        var revision = await client.CreateProfileAsync(Profiles.WithCommand(coordinate: "1,1"));
        await client.PostJsonAsync("/api/approvals", Body());

        using var save = await client.PutJsonAsync("/api/profiles/demo", Profiles.WithCommand(coordinate: "2,3"), revision);
        Assert.Equal(HttpStatusCode.OK, save.StatusCode);
        var item = (await ListAsync(client))[0];
        Assert.Equal("/pages/0/keys/2,3/onPress", item.GetProperty("path").GetString());
        Assert.True(item.GetProperty("approved").GetBoolean());
    }

    [Fact]
    public async Task La_aprobacion_de_un_usuario_no_vale_para_otro()
    {
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();
        await client.CreateProfileAsync(Profiles.WithCommand());
        await client.PostJsonAsync("/api/approvals", Body());
        host.Db.Users.Create("ana", "Ana");

        using var switched = await client.SendAsync(HttpMethod.Put, "/api/users/active", ApiClient.Json("""{ "id": "ana" }"""));
        Assert.Equal(HttpStatusCode.OK, switched.StatusCode);
        host.WriteProfile("demo", Profiles.WithCommand());
        Assert.False((await ListAsync(client))[0].GetProperty("approved").GetBoolean());
    }

    [Fact]
    public async Task Aprobar_una_ruta_que_no_es_una_accion_sensible_responde_404()
    {
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();
        await client.CreateProfileAsync(Profiles.Plain());
        using var response = await client.PostJsonAsync("/api/approvals", Body());
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Empty(host.Db.Approvals.List("owner"));
    }

    [Fact]
    public async Task Aprobar_sin_perfil_o_ruta_responde_400_y_con_perfil_inexistente_404()
    {
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();
        using var missing = await client.PostJsonAsync("/api/approvals", """{ "profileId": "demo" }""");
        using var unknown = await client.PostJsonAsync("/api/approvals", Body());
        using var malformed = await client.PostJsonAsync("/api/approvals", "no es json");
        Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, malformed.StatusCode);
    }

    [Fact]
    public async Task Una_accion_de_tipo_desconocido_se_lista_pero_no_se_puede_aprobar()
    {
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();
        host.WriteProfile("demo", Profiles.Plain().Replace("{ \"type\": \"media\", \"command\": \"playpause\" }", "{ \"type\": \"teletransportar\", \"destino\": \"luna\" }"));

        var item = (await ListAsync(client))[0];
        Assert.False(item.GetProperty("approvable").GetBoolean());
        Assert.Equal("teletransportar", item.GetProperty("type").GetString());

        using var response = await client.PostJsonAsync("/api/approvals", Body());
        Assert.Equal((HttpStatusCode)422, response.StatusCode);
        Assert.Empty(host.Db.Approvals.List("owner"));
    }

    [Fact]
    public async Task Aprobar_o_revocar_recarga_el_perfil_en_el_runtime()
    {
        await using var host = await TestHost.StartAsync(fakeRuntime: true);
        var client = await host.LoginAsync();
        await client.CreateProfileAsync(Profiles.WithCommand());
        host.Runtime!.Calls.Clear();

        await client.PostJsonAsync("/api/approvals", Body());
        await client.SendAsync(HttpMethod.Delete, "/api/approvals", ApiClient.Json(Body()));
        Assert.Equal(["reload:demo", "reload:demo"], host.Runtime.Calls);
    }

    [Fact]
    public async Task El_resumen_de_perfiles_cuenta_las_aprobaciones_pendientes()
    {
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();
        await client.CreateProfileAsync(Profiles.WithCommand());

        async Task<int> Pending()
        {
            using var response = await client.GetAsync("/api/profiles");
            return (await ApiClient.ReadAsync(response))[0].GetProperty("pendingApprovals").GetInt32();
        }

        Assert.Equal(1, await Pending());
        await client.PostJsonAsync("/api/approvals", Body());
        Assert.Equal(0, await Pending());
    }

    [Fact]
    public async Task Una_secuencia_con_acciones_sensibles_se_aprueba_como_una_sola_accion()
    {
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();
        const string json = """
            { "schemaVersion": 1, "id": "demo", "name": "Demo",
              "pages": [ { "id": "p1", "keys": { "1,1": { "onPress": { "type": "sequence", "steps": [
                { "type": "hotkey", "keys": "cmd+c" }, { "type": "delay", "milliseconds": 100 }, { "type": "text.type", "text": "hola" } ] } } } } ] }
            """;
        await client.CreateProfileAsync(json);

        var items = await ListAsync(client);
        var item = Assert.Single(items.EnumerateArray());
        Assert.Equal("sequence", item.GetProperty("type").GetString());
        Assert.Contains("hotkey", item.GetProperty("summary").GetString());
    }

    [Fact]
    public async Task El_resumen_de_text_type_no_incluye_el_texto_escrito()
    {
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();
        const string json = """
            { "schemaVersion": 1, "id": "demo", "name": "Demo",
              "pages": [ { "id": "p1", "knobs": { "1": { "onPress": { "type": "text.type", "text": "clave-secreta-123" } } } } ] }
            """;
        await client.CreateProfileAsync(json);
        await client.PostJsonAsync("/api/approvals", Body("/pages/0/knobs/1/onPress"));

        var summary = (await ListAsync(client))[0].GetProperty("summary").GetString();
        Assert.DoesNotContain("clave-secreta", summary);
        Assert.All(host.Db.Approvals.List("owner"), a => Assert.DoesNotContain("clave-secreta", a.Summary));
    }
}
