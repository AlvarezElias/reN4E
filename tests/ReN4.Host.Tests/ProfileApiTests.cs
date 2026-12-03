using System.Net;
using System.Text;
using System.Text.Json;

namespace ReN4.Host.Tests;

public class ProfileApiTests
{
    private static string Path(TestHost host, string id) => System.IO.Path.Combine(host.ProfilesDirectory, id, "profile.json");

    [Fact]
    public async Task Sin_perfiles_la_lista_esta_vacia()
    {
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();
        using var response = await client.GetAsync("/api/profiles");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(0, (await ApiClient.ReadAsync(response)).GetArrayLength());
    }

    [Fact]
    public async Task Crear_perfil_responde_201_escribe_el_archivo_y_aparece_en_la_lista()
    {
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();

        using var created = await client.PostJsonAsync("/api/profiles", Profiles.Plain());
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.Equal("/api/profiles/demo", created.Headers.Location!.OriginalString);
        Assert.True(File.Exists(Path(host, "demo")));

        using var list = await client.GetAsync("/api/profiles");
        var items = await ApiClient.ReadAsync(list);
        Assert.Equal("demo", items[0].GetProperty("id").GetString());
        Assert.Equal(0, items[0].GetProperty("errors").GetInt32());
    }

    [Fact]
    public async Task Obtener_perfil_devuelve_el_perfil_la_revision_y_el_ETag()
    {
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();
        var revision = await client.CreateProfileAsync(Profiles.Plain());

        using var response = await client.GetAsync("/api/profiles/demo");
        var body = await ApiClient.ReadAsync(response);
        Assert.Equal("loaded", body.GetProperty("status").GetString());
        Assert.Equal(revision, body.GetProperty("revision").GetString());
        Assert.Equal($"\"{revision}\"", response.Headers.ETag!.Tag);
        Assert.Equal("Demo", body.GetProperty("profile").GetProperty("name").GetString());
        Assert.Equal("A", body.GetProperty("profile").GetProperty("pages")[0].GetProperty("keys").GetProperty("1,1").GetProperty("title").GetString());
    }

    [Fact]
    public async Task Obtener_un_perfil_inexistente_o_con_id_invalido_responde_404()
    {
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();
        foreach (var id in new[] { "nada", "..", "Mayusculas" })
        {
            using var response = await client.GetAsync($"/api/profiles/{id}");
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        }
    }

    [Fact]
    public async Task Guardar_con_If_Match_correcto_actualiza_el_archivo_y_cambia_la_revision()
    {
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();
        var first = await client.CreateProfileAsync(Profiles.Plain(title: "A"));

        using var response = await client.PutJsonAsync("/api/profiles/demo", Profiles.Plain(title: "B"), $"\"{first}\"");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var second = (await ApiClient.ReadAsync(response)).GetProperty("revision").GetString();
        Assert.NotEqual(first, second);
        Assert.Contains("\"B\"", await File.ReadAllTextAsync(Path(host, "demo")));
    }

    [Fact]
    public async Task Guardar_con_revision_vieja_responde_409_y_no_toca_el_archivo()
    {
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();
        var first = await client.CreateProfileAsync(Profiles.Plain(title: "A"));
        File.WriteAllText(Path(host, "demo"), Profiles.Plain(title: "editado a mano"));

        using var response = await client.PutJsonAsync("/api/profiles/demo", Profiles.Plain(title: "B"), first);
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Contains("cambió en disco", (await ApiClient.ReadAsync(response)).GetProperty("error").GetString());
        Assert.Contains("editado a mano", await File.ReadAllTextAsync(Path(host, "demo")));
    }

    [Fact]
    public async Task Guardar_sin_If_Match_responde_428()
    {
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();
        await client.CreateProfileAsync(Profiles.Plain());
        using var response = await client.PutJsonAsync("/api/profiles/demo", Profiles.Plain(title: "B"));
        Assert.Equal((HttpStatusCode)428, response.StatusCode);
    }

    [Fact]
    public async Task Guardar_un_perfil_con_errores_responde_422_con_los_problemas_y_no_guarda()
    {
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();
        var revision = await client.CreateProfileAsync(Profiles.Plain(title: "A"));
        var broken = Profiles.Plain().Replace("\"1,1\"", "\"9,9\"");

        using var response = await client.PutJsonAsync("/api/profiles/demo", broken, revision);
        Assert.Equal((HttpStatusCode)422, response.StatusCode);
        var body = await ApiClient.ReadAsync(response);
        var issue = body.GetProperty("issues").EnumerateArray().First();
        Assert.Equal("Error", issue.GetProperty("severity").GetString());
        Assert.Contains("/pages/0/keys/9,9", issue.GetProperty("path").GetString());
        Assert.Contains("\"A\"", await File.ReadAllTextAsync(Path(host, "demo")));
    }

    [Fact]
    public async Task Guardar_con_otro_id_en_el_cuerpo_responde_422()
    {
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();
        var revision = await client.CreateProfileAsync(Profiles.Plain());
        using var response = await client.PutJsonAsync("/api/profiles/demo", Profiles.Plain(id: "otro"), revision);
        Assert.Equal((HttpStatusCode)422, response.StatusCode);
        Assert.Equal("id.mismatch", (await ApiClient.ReadAsync(response)).GetProperty("issues")[0].GetProperty("code").GetString());
    }

    [Fact]
    public async Task Crear_un_perfil_que_ya_existe_responde_409()
    {
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();
        await client.CreateProfileAsync(Profiles.Plain());
        using var response = await client.PostJsonAsync("/api/profiles", Profiles.Plain(title: "otro"));
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Contains("\"A\"", await File.ReadAllTextAsync(Path(host, "demo")));
    }

    [Fact]
    public async Task Crear_con_JSON_roto_responde_422_con_un_problema_en_espanol()
    {
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();
        using var response = await client.PostJsonAsync("/api/profiles", "{ esto no es json");
        Assert.Equal((HttpStatusCode)422, response.StatusCode);
        var issue = (await ApiClient.ReadAsync(response)).GetProperty("issues")[0];
        Assert.Equal("json.invalid", issue.GetProperty("code").GetString());
        Assert.Contains("JSON", issue.GetProperty("message").GetString());
    }

    [Fact]
    public async Task Perfil_mas_grande_que_el_limite_responde_413()
    {
        await using var host = await TestHost.StartAsync(configure: o => o with { MaxProfileBytes = 4096 });
        var client = await host.LoginAsync();
        var big = Profiles.Plain(title: new string('x', 10_000));
        using var response = await client.PostJsonAsync("/api/profiles", big);
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
        Assert.False(Directory.Exists(System.IO.Path.Combine(host.ProfilesDirectory, "demo")));
    }

    [Fact]
    public async Task Validar_no_guarda_nada_y_devuelve_los_problemas()
    {
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();

        using var bad = await client.PostJsonAsync("/api/profiles/demo/validate", Profiles.Plain().Replace("\"1,1\"", "\"7,7\""));
        Assert.Equal(HttpStatusCode.OK, bad.StatusCode);
        var body = await ApiClient.ReadAsync(bad);
        Assert.False(body.GetProperty("valid").GetBoolean());
        Assert.NotEmpty(body.GetProperty("issues").EnumerateArray());

        using var good = await client.PostJsonAsync("/api/profiles/demo/validate", Profiles.Plain());
        Assert.True((await ApiClient.ReadAsync(good)).GetProperty("valid").GetBoolean());
        Assert.False(Directory.Exists(System.IO.Path.Combine(host.ProfilesDirectory, "demo")));
    }

    [Fact]
    public async Task Validar_avisa_de_una_imagen_que_no_existe()
    {
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();
        var json = Profiles.Plain().Replace("\"title\": \"A\"", "\"title\": \"A\", \"icon\": { \"file\": \"assets/falta.png\" }");
        using var response = await client.PostJsonAsync("/api/profiles/demo/validate", json);
        var body = await ApiClient.ReadAsync(response);
        Assert.Contains(body.GetProperty("issues").EnumerateArray(), i => i.GetProperty("code").GetString() == "asset.missing");
    }

    [Fact]
    public async Task Borrar_mueve_la_carpeta_a_backups_y_nunca_la_elimina()
    {
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();
        await client.CreateProfileAsync(Profiles.Plain());
        Directory.CreateDirectory(System.IO.Path.Combine(host.ProfilesDirectory, "demo", "assets"));
        File.WriteAllBytes(System.IO.Path.Combine(host.ProfilesDirectory, "demo", "assets", "a.png"), Profiles.Png);

        using var response = await client.DeleteAsync("/api/profiles/demo");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var backup = (await ApiClient.ReadAsync(response)).GetProperty("backup").GetString()!;

        Assert.False(Directory.Exists(System.IO.Path.Combine(host.ProfilesDirectory, "demo")));
        var moved = System.IO.Path.Combine(host.Host.Services.Options.Paths.BackupsDirectory, backup);
        Assert.True(File.Exists(System.IO.Path.Combine(moved, "profile.json")));
        Assert.True(File.Exists(System.IO.Path.Combine(moved, "assets", "a.png")));

        using var after = await client.GetAsync("/api/profiles/demo");
        Assert.Equal(HttpStatusCode.NotFound, after.StatusCode);
    }

    [Fact]
    public async Task Borrar_un_perfil_inexistente_responde_404()
    {
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();
        using var response = await client.DeleteAsync("/api/profiles/nada");
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Perfil_roto_a_mano_se_informa_con_su_texto_y_los_problemas()
    {
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();
        host.WriteProfile("roto", "{ \"id\": ");

        using var response = await client.GetAsync("/api/profiles/roto");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await ApiClient.ReadAsync(response);
        Assert.Equal("failed", body.GetProperty("status").GetString());
        Assert.Equal("{ \"id\": ", body.GetProperty("raw").GetString());
        Assert.NotEmpty(body.GetProperty("issues").EnumerateArray());

        using var list = await client.GetAsync("/api/profiles");
        Assert.True((await ApiClient.ReadAsync(list))[0].GetProperty("errors").GetInt32() > 0);
    }

    [Fact]
    public async Task Cada_guardado_agrega_una_entrada_al_historial()
    {
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();
        var first = await client.CreateProfileAsync(Profiles.Plain(title: "A"));
        using var save = await client.PutJsonAsync("/api/profiles/demo", Profiles.Plain(title: "B"), first);
        Assert.Equal(HttpStatusCode.OK, save.StatusCode);

        using var response = await client.GetAsync("/api/profiles/demo/history");
        var entries = (await ApiClient.ReadAsync(response)).EnumerateArray().ToList();
        Assert.Equal(2, entries.Count);
        Assert.All(entries, e => Assert.Equal("editor", e.GetProperty("source").GetString()));
        Assert.Equal(first, entries[1].GetProperty("revision").GetString());
    }

    [Fact]
    public async Task Restaurar_una_entrada_devuelve_esa_version_y_registra_otra_entrada()
    {
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();
        var first = await client.CreateProfileAsync(Profiles.Plain(title: "A"));
        using var save = await client.PutJsonAsync("/api/profiles/demo", Profiles.Plain(title: "B"), first);
        Assert.Equal(HttpStatusCode.OK, save.StatusCode);

        using var history = await client.GetAsync("/api/profiles/demo/history");
        var oldest = (await ApiClient.ReadAsync(history)).EnumerateArray().Last().GetProperty("id").GetInt64();
        using var restore = await client.SendAsync(HttpMethod.Post, $"/api/profiles/demo/history/{oldest}/restore");

        Assert.Equal(HttpStatusCode.OK, restore.StatusCode);
        Assert.Equal(first, (await ApiClient.ReadAsync(restore)).GetProperty("revision").GetString());
        Assert.Contains("\"A\"", await File.ReadAllTextAsync(Path(host, "demo")));
        using var after = await client.GetAsync("/api/profiles/demo/history");
        Assert.Equal(3, (await ApiClient.ReadAsync(after)).GetArrayLength());
    }

    [Fact]
    public async Task Restaurar_una_entrada_inexistente_o_de_otro_perfil_responde_404()
    {
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();
        await client.CreateProfileAsync(Profiles.Plain(id: "uno"));
        await client.CreateProfileAsync(Profiles.Plain(id: "dos"));
        using var history = await client.GetAsync("/api/profiles/uno/history");
        var entry = (await ApiClient.ReadAsync(history))[0].GetProperty("id").GetInt64();

        using var wrongProfile = await client.SendAsync(HttpMethod.Post, $"/api/profiles/dos/history/{entry}/restore");
        using var missing = await client.SendAsync(HttpMethod.Post, "/api/profiles/uno/history/99999/restore");
        using var notNumber = await client.SendAsync(HttpMethod.Post, "/api/profiles/uno/history/abc/restore");
        Assert.Equal(HttpStatusCode.NotFound, wrongProfile.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, notNumber.StatusCode);
    }

    [Fact]
    public async Task Guardar_conserva_en_el_historial_la_version_editada_a_mano()
    {
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();
        var first = await client.CreateProfileAsync(Profiles.Plain(title: "A"));
        var handEdited = Profiles.Plain(title: "a mano");
        File.WriteAllText(Path(host, "demo"), handEdited);
        var handRevision = ReN4.Core.Storage.ProfileStore.ComputeRevision(Encoding.UTF8.GetBytes(handEdited));

        using var save = await client.PutJsonAsync("/api/profiles/demo", Profiles.Plain(title: "B"), handRevision);
        Assert.Equal(HttpStatusCode.OK, save.StatusCode);

        using var history = await client.GetAsync("/api/profiles/demo/history");
        var entries = (await ApiClient.ReadAsync(history)).EnumerateArray().ToList();
        Assert.Contains(entries, e => e.GetProperty("revision").GetString() == handRevision && e.GetProperty("source").GetString() == "file");
        Assert.NotEqual(first, handRevision);
    }

    [Fact]
    public async Task Guardar_o_borrar_avisa_al_runtime_para_recargar_el_perfil()
    {
        await using var host = await TestHost.StartAsync(fakeRuntime: true);
        var client = await host.LoginAsync();
        var revision = await client.CreateProfileAsync(Profiles.Plain());
        using var save = await client.PutJsonAsync("/api/profiles/demo", Profiles.Plain(title: "B"), revision);
        using var delete = await client.DeleteAsync("/api/profiles/demo");

        Assert.Equal(["reload:demo", "reload:demo", "reload:demo"], host.Runtime!.Calls);
    }

    [Fact]
    public async Task Un_perfil_no_puede_escribir_fuera_de_la_carpeta_del_usuario_con_un_id_con_puntos()
    {
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();
        var evil = Profiles.Plain(id: "..").Replace("\"id\": \"..\"", "\"id\": \"../escapado\"");
        using var response = await client.PostJsonAsync("/api/profiles", evil);
        Assert.Equal((HttpStatusCode)422, response.StatusCode);
        Assert.False(Directory.Exists(System.IO.Path.Combine(host.Root, "users", "escapado")));
        Assert.False(Directory.Exists(System.IO.Path.Combine(host.ProfilesDirectory, "..", "escapado")));
    }

    [Fact]
    public async Task Cuerpo_que_no_es_un_objeto_se_rechaza_con_422()
    {
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();
        using var response = await client.PostJsonAsync("/api/profiles", "[1, 2]");
        Assert.Equal((HttpStatusCode)422, response.StatusCode);
        var _ = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
    }
}
