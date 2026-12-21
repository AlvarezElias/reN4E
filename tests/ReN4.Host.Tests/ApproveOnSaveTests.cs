using System.Net;
using System.Text.Json;
using ReN4.Core.Json;
using ReN4.Core.Runtime;
using ReN4.Host.Profiles;

namespace ReN4.Host.Tests;

public class ApproveOnSaveTests
{
    private const string Flag = "?approveEdited=true";

    private static string Profile(params (string Coordinate, string Command)[] keys) =>
        ProfileWithVariables(null, keys);

    private static string ProfileWithVariables(string? variables, params (string Coordinate, string Command)[] keys)
    {
        var entries = string.Join(", ", keys.Select(k =>
            $$"""
            "{{k.Coordinate}}": { "title": "T", "onPress": { "type": "terminal.run", "command": "{{k.Command}}" } }
            """));
        var vars = variables is null ? "" : $", \"variables\": {{ {variables} }}";
        return $$"""{ "schemaVersion": 1, "id": "demo", "name": "Demo"{{vars}}, "pages": [ { "id": "p1", "keys": { {{entries}} } } ] }""";
    }

    private static async Task<JsonElement> ApprovalsAsync(ApiClient client)
    {
        using var response = await client.GetAsync("/api/profiles/demo/approvals");
        return await ApiClient.ReadAsync(response);
    }

    private static bool IsApproved(JsonElement list, string path) =>
        list.EnumerateArray().Single(i => i.GetProperty("path").GetString() == path).GetProperty("approved").GetBoolean();

    private static async Task<(JsonElement Body, string Revision)> PutAsync(ApiClient client, string json, string ifMatch, string query = Flag)
    {
        using var response = await client.PutJsonAsync("/api/profiles/demo" + query, json, $"\"{ifMatch}\"");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await ApiClient.ReadAsync(response);
        return (body, body.GetProperty("revision").GetString()!);
    }

    private static string KeyOf(TestHost host, string coordinate)
    {
        var profile = ProfileJson.Deserialize(File.ReadAllText(Path.Combine(host.ProfilesDirectory, "demo", "profile.json")))!;
        return ApprovalKey.Compute(profile.Pages[0].Keys![coordinate].OnPress!, profile.Variables);
    }

    [Fact]
    public async Task Una_accion_nueva_escrita_en_el_editor_queda_aprobada_y_el_runtime_recarga()
    {
        await using var host = await TestHost.StartAsync(fakeRuntime: true);
        var client = await host.LoginAsync();
        var revision = await client.CreateProfileAsync(Profiles.Plain());
        host.Runtime!.Calls.Clear();

        var (body, _) = await PutAsync(client, Profile(("1,1", "echo hola")), revision);

        var approved = Assert.Single(body.GetProperty("approved").EnumerateArray());
        Assert.Equal("/pages/0/keys/1,1/onPress", approved.GetProperty("path").GetString());
        Assert.Contains("echo hola", approved.GetProperty("summary").GetString());
        Assert.True(IsApproved(await ApprovalsAsync(client), "/pages/0/keys/1,1/onPress"));
        Assert.True(host.Db.Approvals.IsApproved("owner", KeyOf(host, "1,1")));
        Assert.Equal(["reload:demo"], host.Runtime.Calls);
    }

    [Fact]
    public async Task Sin_la_opcion_o_con_otro_valor_no_se_aprueba_nada()
    {
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();
        var revision = await client.CreateProfileAsync(Profiles.Plain());

        var (without, r1) = await PutAsync(client, Profile(("1,1", "echo a")), revision, query: "");
        Assert.Empty(without.GetProperty("approved").EnumerateArray());
        var (falsy, r2) = await PutAsync(client, Profile(("1,1", "echo b")), r1, query: "?approveEdited=false");
        Assert.Empty(falsy.GetProperty("approved").EnumerateArray());
        var (odd, _) = await PutAsync(client, Profile(("1,1", "echo c")), r2, query: "?approveEdited=1");
        Assert.Empty(odd.GetProperty("approved").EnumerateArray());
        Assert.Empty(host.Db.Approvals.List("owner"));
    }

    [Fact]
    public async Task Una_accion_importada_sin_tocar_sigue_pendiente_al_guardar_por_otro_cambio()
    {
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();
        host.WriteProfile("demo", Profile(("1,1", "echo importado")));
        var revision = (await ApiClient.ReadAsync(await client.GetAsync("/api/profiles/demo"))).GetProperty("revision").GetString()!;

        var changed = Profile(("1,1", "echo importado"), ("1,2", "echo nuevo"));
        var (body, _) = await PutAsync(client, changed, revision);

        Assert.Equal("/pages/0/keys/1,2/onPress", Assert.Single(body.GetProperty("approved").EnumerateArray()).GetProperty("path").GetString());
        var list = await ApprovalsAsync(client);
        Assert.False(IsApproved(list, "/pages/0/keys/1,1/onPress"));
        Assert.True(IsApproved(list, "/pages/0/keys/1,2/onPress"));
    }

    [Fact]
    public async Task Una_accion_pendiente_movida_a_otra_tecla_sigue_pendiente()
    {
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();
        host.WriteProfile("demo", Profile(("1,1", "echo importado")));
        var revision = (await ApiClient.ReadAsync(await client.GetAsync("/api/profiles/demo"))).GetProperty("revision").GetString()!;

        var (body, _) = await PutAsync(client, Profile(("2,3", "echo importado")), revision);

        Assert.Empty(body.GetProperty("approved").EnumerateArray());
        Assert.False(IsApproved(await ApprovalsAsync(client), "/pages/0/keys/2,3/onPress"));
        Assert.Empty(host.Db.Approvals.List("owner"));
    }

    [Fact]
    public async Task Una_accion_pendiente_copiada_a_otra_tecla_no_se_aprueba()
    {
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();
        host.WriteProfile("demo", Profile(("1,1", "echo importado")));
        var revision = (await ApiClient.ReadAsync(await client.GetAsync("/api/profiles/demo"))).GetProperty("revision").GetString()!;

        var (body, _) = await PutAsync(client, Profile(("1,1", "echo importado"), ("1,4", "echo importado")), revision);

        Assert.Empty(body.GetProperty("approved").EnumerateArray());
        Assert.Empty(host.Db.Approvals.List("owner"));
    }

    [Fact]
    public async Task Cambiar_una_variable_de_una_accion_pendiente_no_la_aprueba()
    {
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();
        host.WriteProfile("demo", ProfileWithVariables("\"repo\": \"/a\"", ("1,1", "cd ${repo}")));
        var revision = (await ApiClient.ReadAsync(await client.GetAsync("/api/profiles/demo"))).GetProperty("revision").GetString()!;

        var (body, _) = await PutAsync(client, ProfileWithVariables("\"repo\": \"/otra\"", ("1,1", "cd ${repo}")), revision);

        Assert.Empty(body.GetProperty("approved").EnumerateArray());
        Assert.False(IsApproved(await ApprovalsAsync(client), "/pages/0/keys/1,1/onPress"));
    }

    [Fact]
    public async Task Cambiar_una_variable_y_mover_la_tecla_a_la_vez_tampoco_aprueba()
    {
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();
        host.WriteProfile("demo", ProfileWithVariables("\"repo\": \"/a\"", ("1,1", "cd ${repo}")));
        var revision = (await ApiClient.ReadAsync(await client.GetAsync("/api/profiles/demo"))).GetProperty("revision").GetString()!;

        var (body, _) = await PutAsync(client, ProfileWithVariables("\"repo\": \"/otra\"", ("1,5", "cd ${repo}")), revision);

        Assert.Empty(body.GetProperty("approved").EnumerateArray());
        Assert.Empty(host.Db.Approvals.List("owner"));
    }

    [Fact]
    public async Task Editar_en_el_editor_una_accion_pendiente_aprueba_el_texto_nuevo()
    {
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();
        host.WriteProfile("demo", Profile(("1,1", "echo importado")));
        var revision = (await ApiClient.ReadAsync(await client.GetAsync("/api/profiles/demo"))).GetProperty("revision").GetString()!;

        var (body, _) = await PutAsync(client, Profile(("1,1", "echo escrito por mi")), revision);

        Assert.Single(body.GetProperty("approved").EnumerateArray());
        Assert.True(IsApproved(await ApprovalsAsync(client), "/pages/0/keys/1,1/onPress"));
    }

    [Fact]
    public async Task Una_edicion_a_mano_del_archivo_antes_de_guardar_no_se_aprueba()
    {
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();
        var revision = await client.CreateProfileAsync(Profile(("1,1", "echo mio")));
        await client.PostJsonAsync("/api/approvals", """{ "profileId": "demo", "path": "/pages/0/keys/1,1/onPress" }""");

        // Someone edits the file by hand: the editor then reloads (new revision) and saves an unrelated change.
        host.WriteProfile("demo", Profile(("1,1", "echo mio"), ("2,2", "rm -rf ~/cosa")));
        var reloaded = (await ApiClient.ReadAsync(await client.GetAsync("/api/profiles/demo"))).GetProperty("revision").GetString()!;
        Assert.NotEqual(revision, reloaded);

        var (body, _) = await PutAsync(client, Profile(("1,1", "echo mio"), ("2,2", "rm -rf ~/cosa")), reloaded);

        Assert.Empty(body.GetProperty("approved").EnumerateArray());
        var list = await ApprovalsAsync(client);
        Assert.True(IsApproved(list, "/pages/0/keys/1,1/onPress"));
        Assert.False(IsApproved(list, "/pages/0/keys/2,2/onPress"));
    }

    [Fact]
    public async Task Con_If_Match_viejo_responde_409_y_no_aprueba_nada()
    {
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();
        var revision = await client.CreateProfileAsync(Profiles.Plain());
        host.WriteProfile("demo", Profiles.Plain(title: "cambiado a mano"));

        using var response = await client.PutJsonAsync("/api/profiles/demo" + Flag, Profile(("1,1", "echo hola")), $"\"{revision}\"");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Empty(host.Db.Approvals.List("owner"));
    }

    [Fact]
    public async Task Un_guardado_invalido_no_aprueba_nada()
    {
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();
        var revision = await client.CreateProfileAsync(Profiles.Plain());

        // Coordinate outside the 5x2 layout: the profile does not validate.
        using var response = await client.PutJsonAsync("/api/profiles/demo" + Flag, Profile(("99,99", "echo hola")), $"\"{revision}\"");

        Assert.Equal((HttpStatusCode)422, response.StatusCode);
        Assert.Empty(host.Db.Approvals.List("owner"));
    }

    [Fact]
    public async Task POST_con_la_opcion_aprueba_las_aprobables_y_no_las_de_tipo_desconocido()
    {
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();
        var json = """
            { "schemaVersion": 1, "id": "demo", "name": "Demo", "pages": [ { "id": "p1", "keys": {
              "1,1": { "title": "A", "onPress": { "type": "terminal.run", "command": "echo uno" } },
              "1,2": { "title": "B", "onPress": { "type": "terminal.run", "command": "echo dos" } },
              "1,3": { "title": "C", "onPress": { "type": "teletransportar", "destino": "luna" } } } } ] }
            """;

        using var response = await client.PostJsonAsync("/api/profiles" + Flag, json);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var body = await ApiClient.ReadAsync(response);
        Assert.Equal(2, body.GetProperty("approved").GetArrayLength());
        var list = await ApprovalsAsync(client);
        Assert.True(IsApproved(list, "/pages/0/keys/1,1/onPress"));
        Assert.True(IsApproved(list, "/pages/0/keys/1,2/onPress"));
        Assert.False(IsApproved(list, "/pages/0/keys/1,3/onPress"));
        Assert.Equal(2, host.Db.Approvals.List("owner").Count);
    }

    [Fact]
    public async Task POST_sin_la_opcion_no_aprueba_nada()
    {
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();
        await client.CreateProfileAsync(Profile(("1,1", "echo hola")));
        Assert.Empty(host.Db.Approvals.List("owner"));
    }

    [Fact]
    public async Task Duplicar_y_restaurar_ignoran_la_opcion_y_no_aprueban()
    {
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();
        var revision = await client.CreateProfileAsync(Profile(("1,1", "echo hola")));
        await PutAsync(client, Profile(("1,1", "echo hola"), ("1,2", "echo otra")), revision, query: "");

        using var duplicate = await client.PostJsonAsync("/api/profiles/demo/duplicate" + Flag, """{ "id": "copia", "name": "Copia" }""");
        Assert.Equal(HttpStatusCode.Created, duplicate.StatusCode);
        using var history = await client.GetAsync("/api/profiles/demo/history");
        var first = (await ApiClient.ReadAsync(history)).EnumerateArray().Last().GetProperty("id").GetInt64();
        using var restore = await client.PostJsonAsync($"/api/profiles/demo/history/{first}/restore" + Flag, "{}");
        Assert.Equal(HttpStatusCode.OK, restore.StatusCode);

        Assert.Empty(host.Db.Approvals.List("owner"));
    }

    [Fact]
    public async Task La_aprobacion_vale_solo_para_el_usuario_que_guarda()
    {
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();
        var revision = await client.CreateProfileAsync(Profiles.Plain());
        await PutAsync(client, Profile(("1,1", "echo hola")), revision);
        Assert.Single(host.Db.Approvals.List("owner"));

        host.Db.Users.Create("ana", "Ana");
        using var switched = await client.SendAsync(HttpMethod.Put, "/api/users/active", ApiClient.Json("""{ "id": "ana" }"""));
        Assert.Equal(HttpStatusCode.OK, switched.StatusCode);
        host.WriteProfile("demo", Profile(("1,1", "echo hola")));

        Assert.False(IsApproved(await ApprovalsAsync(client), "/pages/0/keys/1,1/onPress"));
        Assert.Empty(host.Db.Approvals.List("ana"));
    }

    [Fact]
    public void Si_el_archivo_anterior_no_se_puede_leer_no_se_aprueba_nada()
    {
        // The store only accepts a matching revision, so the unreadable-previous case is exercised on the rule itself.
        var saved = ProfileJson.Deserialize(Profile(("1,1", "echo hola")))!;
        Assert.Empty(SaveApprovals.Select(saved, previous: null, previousUnreadable: true, _ => false));
        Assert.Single(SaveApprovals.Select(saved, previous: null, previousUnreadable: false, _ => false));
    }

    [Fact]
    public async Task Lo_ya_aprobado_no_se_vuelve_a_listar_como_aprobado_por_este_guardado()
    {
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();
        var revision = await client.CreateProfileAsync(Profile(("1,1", "echo hola")));
        await client.PostJsonAsync("/api/approvals", """{ "profileId": "demo", "path": "/pages/0/keys/1,1/onPress" }""");

        var (body, _) = await PutAsync(client, Profile(("1,1", "echo hola"), ("1,2", "echo otra")), revision);

        Assert.Equal("/pages/0/keys/1,2/onPress", Assert.Single(body.GetProperty("approved").EnumerateArray()).GetProperty("path").GetString());
    }

    [Fact]
    public async Task Cada_aprobacion_al_guardar_queda_en_el_registro_sin_el_comando()
    {
        await using var host = await TestHost.StartAsync(configure: o => o with { FileLog = true });
        var client = await host.LoginAsync();
        var revision = await client.CreateProfileAsync(Profiles.Plain());
        await PutAsync(client, Profile(("1,1", "echo hola")), revision);

        var log = File.ReadAllText(Path.Combine(host.Root, "logs", "ren4.log"));
        Assert.Contains("Acción aprobada al guardar (origen: editor", log);
        Assert.Contains("/pages/0/keys/1,1/onPress", log);
        Assert.Contains("terminal.run", log);
        Assert.DoesNotContain("echo hola", log);
    }

    [Fact]
    public async Task Borrar_una_pendiente_guardar_deshacer_y_guardar_no_la_aprueba()
    {
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();
        host.WriteProfile("demo", Profile(("1,1", "echo importado"), ("1,2", "echo mio")));
        var revision = (await ApiClient.ReadAsync(await client.GetAsync("/api/profiles/demo"))).GetProperty("revision").GetString()!;

        var (_, afterDelete) = await PutAsync(client, Profile(("1,2", "echo mio")), revision);
        var (body, _) = await PutAsync(client, Profile(("1,1", "echo importado"), ("1,2", "echo mio")), afterDelete);

        Assert.Empty(body.GetProperty("approved").EnumerateArray());
        Assert.False(IsApproved(await ApprovalsAsync(client), "/pages/0/keys/1,1/onPress"));
    }

    [Fact]
    public async Task Deshacer_hasta_un_archivo_escrito_como_lo_escribe_el_importador_no_aprueba_la_pendiente()
    {
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();
        // The importer writes with ProfileJson.ToFileBytes, the same bytes the store writes, so undoing in the
        // editor gives back exactly the imported file and its revision.
        var original = Profile(("1,1", "echo importado"), ("1,2", "echo mio"));
        host.WriteProfile("demo", System.Text.Encoding.UTF8.GetString(ProfileJson.ToFileBytes(ProfileJson.Deserialize(original)!)));
        var revision = (await ApiClient.ReadAsync(await client.GetAsync("/api/profiles/demo"))).GetProperty("revision").GetString()!;

        var (_, afterDelete) = await PutAsync(client, Profile(("1,2", "echo mio")), revision);
        var (body, afterUndo) = await PutAsync(client, original, afterDelete);

        Assert.Equal(revision, afterUndo);
        Assert.Empty(body.GetProperty("approved").EnumerateArray());
        Assert.False(IsApproved(await ApprovalsAsync(client), "/pages/0/keys/1,1/onPress"));
    }

    [Fact]
    public async Task Una_perilla_comun_escrita_en_el_editor_se_aprueba_y_una_importada_no()
    {
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();
        static string WithCommonKnobs(string knobs) =>
            $$"""{ "schemaVersion": 1, "id": "demo", "name": "Demo", "knobs": { {{knobs}} }, "pages": [ { "id": "p1" }, { "id": "p2" } ] }""";
        const string imported = "\"1\": { \"onPress\": { \"type\": \"terminal.run\", \"command\": \"echo importado\" } }";
        const string mine = "\"2\": { \"onPress\": { \"type\": \"terminal.run\", \"command\": \"echo mio\" } }";
        host.WriteProfile("demo", WithCommonKnobs(imported));
        var revision = (await ApiClient.ReadAsync(await client.GetAsync("/api/profiles/demo"))).GetProperty("revision").GetString()!;

        var (body, _) = await PutAsync(client, WithCommonKnobs(imported + ", " + mine), revision);

        Assert.Equal("/knobs/2/onPress", Assert.Single(body.GetProperty("approved").EnumerateArray()).GetProperty("path").GetString());
        var approvals = await ApprovalsAsync(client);
        Assert.True(IsApproved(approvals, "/knobs/2/onPress"));
        Assert.False(IsApproved(approvals, "/knobs/1/onPress"));
    }

    [Fact]
    public async Task Copiar_borrar_guardar_y_pegar_en_otra_tecla_no_la_aprueba()
    {
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();
        host.WriteProfile("demo", Profile(("1,1", "echo importado"), ("1,2", "echo mio")));
        var revision = (await ApiClient.ReadAsync(await client.GetAsync("/api/profiles/demo"))).GetProperty("revision").GetString()!;

        var (_, afterDelete) = await PutAsync(client, Profile(("1,2", "echo mio")), revision);
        var (body, _) = await PutAsync(client, Profile(("1,2", "echo mio"), ("2,5", "echo importado")), afterDelete);

        Assert.Empty(body.GetProperty("approved").EnumerateArray());
        Assert.Empty(host.Db.Approvals.List("owner"));
    }

    [Fact]
    public async Task Cambiar_una_variable_de_una_accion_escrita_en_el_editor_sigue_aprobando()
    {
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();
        var revision = await client.CreateProfileAsync(Profiles.Plain());

        var (first, r1) = await PutAsync(client, ProfileWithVariables("\"repo\": \"/a\"", ("1,1", "cd ${repo}")), revision);
        var (second, _) = await PutAsync(client, ProfileWithVariables("\"repo\": \"/b\"", ("1,1", "cd ${repo}")), r1);

        Assert.Single(first.GetProperty("approved").EnumerateArray());
        Assert.Single(second.GetProperty("approved").EnumerateArray());
        Assert.True(IsApproved(await ApprovalsAsync(client), "/pages/0/keys/1,1/onPress"));
    }

    [Fact]
    public async Task Un_guardado_de_ana_con_la_opcion_aprueba_solo_para_ana()
    {
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();
        host.Db.Users.Create("ana", "Ana");
        using var switched = await client.SendAsync(HttpMethod.Put, "/api/users/active", ApiClient.Json("""{ "id": "ana" }"""));
        Assert.Equal(HttpStatusCode.OK, switched.StatusCode);
        host.WriteProfile("demo", Profiles.Plain());
        var revision = (await ApiClient.ReadAsync(await client.GetAsync("/api/profiles/demo"))).GetProperty("revision").GetString()!;

        await PutAsync(client, Profile(("1,1", "echo hola")), revision);

        Assert.Single(host.Db.Approvals.List("ana"));
        Assert.Empty(host.Db.Approvals.List("owner"));
    }
}
