using System.IO.Compression;
using System.Net;
using System.Text.Json;
using ReN4.Core.Runtime;
using ReN4.Host.Profiles;

namespace ReN4.Host.Tests;

public class TemplateTests
{
    private const string Private = """
        { "schemaVersion": 1, "id": "demo", "name": "Demo", "variables": { "clave": "valor-privado" },
          "activateWhen": { "apps": ["org.example.Editor"] },
          "pages": [ { "id": "p1", "keys": {
            "1,1": { "title": "A", "icon": { "file": "assets/usado.png" },
                     "onPress": { "type": "sequence", "steps": [
                       { "type": "process.run", "executable": "/bin/echo", "env": { "TOKEN": "entorno-privado" } } ] } },
            "1,2": { "title": "Yo", "onPress": { "type": "profile.switch", "profile": "demo" } } } } ] }
        """;

    private static async Task<JsonElement> ListAsync(ApiClient client) =>
        await ApiClient.ReadAsync(await client.GetAsync("/api/templates"));

    private static async Task<JsonElement> FindAsync(ApiClient client, string source, string id) =>
        (await ListAsync(client)).GetProperty("templates").EnumerateArray()
            .Single(t => t.GetProperty("source").GetString() == source && t.GetProperty("id").GetString() == id);

    private static async Task SaveOwnAsync(TestHost host, ApiClient client, string extra = "")
    {
        host.WriteProfile("demo", Private);
        Directory.CreateDirectory(Path.Combine(host.ProfilesDirectory, "demo", "assets"));
        File.WriteAllBytes(Path.Combine(host.ProfilesDirectory, "demo", "assets", "usado.png"), Profiles.Png);
        File.WriteAllBytes(Path.Combine(host.ProfilesDirectory, "demo", "assets", "suelto.png"), Profiles.Png);
        using var saved = await client.PostJsonAsync("/api/templates", $$"""{ "profileId": "demo", "id": "mia", "name": " Mía " {{extra}} }""");
        Assert.Equal(HttpStatusCode.Created, saved.StatusCode);
    }

    private static string OwnFile(TestHost host, params string[] path) =>
        Path.Combine([host.Db.Paths.TemplatesDirectory("owner"), .. path]);

    [Fact]
    public async Task La_plantilla_incluida_trae_su_perfil_y_todas_sus_imagenes()
    {
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();

        var template = await FindAsync(client, TemplateService.BuiltIn, "escritorio");

        Assert.Equal("Escritorio", template.GetProperty("name").GetString());
        Assert.NotEmpty(template.GetProperty("description").GetString()!);
        Assert.Equal(3, template.GetProperty("profile").GetProperty("pages").GetArrayLength());
        var icons = template.GetProperty("profile").GetProperty("pages")[0].GetProperty("keys").EnumerateObject()
            .Select(k => k.Value.GetProperty("icon").GetProperty("file").GetString()!).ToList();
        Assert.Equal(9, icons.Count);
        foreach (var icon in icons)
        {
            using var image = await client.GetAsync($"/api/templates/builtin/escritorio/assets/{icon}");
            Assert.Equal(HttpStatusCode.OK, image.StatusCode);
            Assert.Equal("image/png", image.Content.Headers.ContentType!.MediaType);
        }
    }

    [Fact]
    public void El_paquete_incluido_coincide_con_el_JSON_del_repositorio()
    {
        var examples = Path.Combine(TestHost.RepoRoot, "examples");
        using var zip = ZipFile.OpenRead(Path.Combine(examples, "escritorio.ren4"));
        using var reader = new StreamReader(zip.GetEntry("profiles/escritorio/profile.json")!.Open());
        Assert.True(JsonElement.DeepEquals(
            JsonDocument.Parse(File.ReadAllText(Path.Combine(examples, "profiles", "escritorio", "profile.json"))).RootElement,
            JsonDocument.Parse(reader.ReadToEnd()).RootElement));
    }

    [Fact]
    public async Task Usar_una_plantilla_crea_una_copia_editable_sin_aprobar_nada()
    {
        await using var host = await TestHost.StartAsync(fakeRuntime: true);
        var client = await host.LoginAsync();

        using var response = await client.PostJsonAsync("/api/templates/builtin/escritorio/use", """{ "id": "mi-mac", "name": "Mi Mac" }""");

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Contains("reload:mi-mac", host.Runtime!.Calls);
        Assert.DoesNotContain(host.Runtime.Calls, c => c.StartsWith("activate", StringComparison.Ordinal));
        var created = await ApiClient.ReadAsync(await client.GetAsync("/api/profiles/mi-mac"));
        Assert.Equal("loaded", created.GetProperty("status").GetString());
        Assert.Equal("Mi Mac", created.GetProperty("profile").GetProperty("name").GetString());
        Assert.Equal(created.GetProperty("revision").GetString(), (await ApiClient.ReadAsync(response)).GetProperty("revision").GetString());
        var approvals = await ApiClient.ReadAsync(await client.GetAsync("/api/profiles/mi-mac/approvals"));
        Assert.NotEmpty(approvals.EnumerateArray());
        Assert.All(approvals.EnumerateArray(), a => Assert.False(a.GetProperty("approved").GetBoolean()));
        using var image = await client.GetAsync("/api/profiles/mi-mac/assets/assets/editor.png");
        Assert.Equal(HttpStatusCode.OK, image.StatusCode);
    }

    [Fact]
    public async Task Usar_una_plantilla_nunca_reemplaza_un_perfil()
    {
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();
        await client.CreateProfileAsync(Profiles.Plain());
        var before = File.ReadAllText(Path.Combine(host.ProfilesDirectory, "demo", "profile.json"));

        using var response = await client.PostJsonAsync("/api/templates/builtin/escritorio/use", """{ "id": "demo", "name": "Otra" }""");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(before, File.ReadAllText(Path.Combine(host.ProfilesDirectory, "demo", "profile.json")));
        Assert.False(Directory.Exists(Path.Combine(host.ProfilesDirectory, "demo", "assets")));
    }

    [Theory]
    [InlineData("/api/templates/builtin/nada/use", """{ "id": "a", "name": "A" }""", HttpStatusCode.NotFound)]
    [InlineData("/api/templates/otra/escritorio/use", """{ "id": "a", "name": "A" }""", HttpStatusCode.NotFound)]
    [InlineData("/api/templates/builtin/escritorio/use", """{ "id": "../a", "name": "A" }""", HttpStatusCode.UnprocessableEntity)]
    [InlineData("/api/templates/builtin/escritorio/use", """{ "id": "a", "name": " " }""", HttpStatusCode.UnprocessableEntity)]
    [InlineData("/api/templates", """{ "profileId": "nada", "id": "a", "name": "A" }""", HttpStatusCode.NotFound)]
    public async Task Un_pedido_que_no_corresponde_se_rechaza_sin_escribir(string path, string body, HttpStatusCode expected)
    {
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();

        using var response = await client.PostJsonAsync(path, body);

        Assert.Equal(expected, response.StatusCode);
        Assert.Empty(Directory.EnumerateFileSystemEntries(host.ProfilesDirectory));
    }

    [Fact]
    public async Task Una_plantilla_propia_no_guarda_valores_privados_ni_lo_que_no_usa()
    {
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();

        await SaveOwnAsync(host, client);

        var text = File.ReadAllText(OwnFile(host, "mia", "profile.json"));
        Assert.DoesNotContain("privado", text);
        Assert.DoesNotContain("activateWhen", text);
        Assert.Contains("TOKEN", text);
        Assert.True(File.Exists(OwnFile(host, "mia", "assets", "usado.png")));
        Assert.False(File.Exists(OwnFile(host, "mia", "assets", "suelto.png")));
        Assert.Contains("valor-privado", File.ReadAllText(Path.Combine(host.ProfilesDirectory, "demo", "profile.json")));
        var template = await FindAsync(client, TemplateService.Own, "mia");
        Assert.Equal("Mía", template.GetProperty("name").GetString());
        Assert.Equal("mia", template.GetProperty("profile").GetProperty("pages")[0].GetProperty("keys").GetProperty("1,2")
            .GetProperty("onPress").GetProperty("profile").GetString());
    }

    [Fact]
    public async Task Los_valores_se_guardan_si_el_usuario_lo_pide()
    {
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();
        await SaveOwnAsync(host, client, """, "includeValues": true""");
        var text = File.ReadAllText(OwnFile(host, "mia", "profile.json"));
        Assert.Contains("valor-privado", text);
        Assert.Contains("entorno-privado", text);
    }

    [Fact]
    public async Task Una_plantilla_propia_muestra_solo_sus_imagenes()
    {
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();
        await SaveOwnAsync(host, client);
        File.WriteAllBytes(OwnFile(host, "mia", "assets", "extra.png"), Profiles.Png);

        async Task<HttpStatusCode> Get(string path)
        {
            using var response = await client.GetAsync("/api/templates/user/mia/assets/" + path);
            return response.StatusCode;
        }

        Assert.Equal(HttpStatusCode.OK, await Get("assets/usado.png"));
        Assert.Equal(HttpStatusCode.NotFound, await Get("assets/extra.png"));
        Assert.Equal(HttpStatusCode.BadRequest, await Get("profile.json"));
        Assert.Equal(HttpStatusCode.BadRequest, await Get("assets/%2e%2e%2f%2e%2e%2fotro.png"));

        var outside = Path.Combine(host.Root, "afuera.png");
        File.WriteAllBytes(outside, Profiles.Png);
        File.Delete(OwnFile(host, "mia", "assets", "usado.png"));
        File.CreateSymbolicLink(OwnFile(host, "mia", "assets", "usado.png"), outside);
        Assert.Equal(HttpStatusCode.NotFound, await Get("assets/usado.png"));

        // Using it, or saving a profile whose image is a link, is refused as if the image were missing.
        using var use = await client.PostJsonAsync("/api/templates/user/mia/use", """{ "id": "copia", "name": "Copia" }""");
        Assert.False(Directory.Exists(Path.Combine(host.ProfilesDirectory, "copia")));
        var image = Path.Combine(host.ProfilesDirectory, "demo", "assets", "usado.png");
        File.Delete(image);
        File.CreateSymbolicLink(image, outside);
        using var save = await client.PostJsonAsync("/api/templates", """{ "profileId": "demo", "id": "otra", "name": "Otra" }""");
        Assert.False(Directory.Exists(OwnFile(host, "otra")));
        Assert.Equal((HttpStatusCode.UnprocessableEntity, HttpStatusCode.UnprocessableEntity), (use.StatusCode, save.StatusCode));
    }

    [Fact]
    public async Task Eliminar_una_plantilla_propia_la_mueve_a_las_copias()
    {
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();
        await SaveOwnAsync(host, client);

        using var builtIn = await client.DeleteAsync("/api/templates/builtin/escritorio");
        Assert.Equal(HttpStatusCode.NotFound, builtIn.StatusCode);
        using var deleted = await client.DeleteAsync("/api/templates/user/mia");

        Assert.Equal(HttpStatusCode.OK, deleted.StatusCode);
        var backup = (await ApiClient.ReadAsync(deleted)).GetProperty("backup").GetString()!;
        Assert.True(File.Exists(Path.Combine(host.Db.Paths.BackupsDirectory, backup, "profile.json")));
        Assert.Single((await ListAsync(client)).GetProperty("templates").EnumerateArray());
    }

    [Fact]
    public async Task Una_plantilla_propia_ilegible_figura_con_su_error()
    {
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();
        await SaveOwnAsync(host, client);
        File.WriteAllText(OwnFile(host, "mia", "profile.json"), "{ roto");

        var template = await FindAsync(client, TemplateService.Own, "mia");

        Assert.NotEmpty(template.GetProperty("error").GetString()!);
        Assert.False(template.TryGetProperty("profile", out var profile) && profile.ValueKind != JsonValueKind.Null);
    }

    [Fact]
    public async Task Las_apps_solo_se_comprueban_con_permiso()
    {
        var scans = 0;
        await using var host = await TestHost.StartAsync(configure: o => o with
        {
            AppScanner = _ =>
            {
                scans++;
                return [("VS Code", "com.microsoft.vscode")];
            },
        });
        var client = await host.LoginAsync();

        var before = await ListAsync(client);
        Assert.False(before.GetProperty("appsChecked").GetBoolean());
        Assert.Equal(0, scans);
        Assert.All(before.GetProperty("templates")[0].GetProperty("apps").EnumerateArray(),
            app => Assert.False(app.TryGetProperty("installed", out var installed) && installed.ValueKind != JsonValueKind.Null));

        using var consent = await client.PutJsonAsync("/api/apps/settings", """{"enabled":true}""");
        consent.EnsureSuccessStatusCode();
        var after = await ListAsync(client);
        Assert.True(after.GetProperty("appsChecked").GetBoolean());
        Assert.Equal(1, scans);
        var apps = after.GetProperty("templates")[0].GetProperty("apps").EnumerateArray()
            .ToDictionary(a => a.GetProperty("app").GetString()!, a => a.GetProperty("installed").GetBoolean());
        Assert.True(apps["com.microsoft.VSCode"]);
        Assert.False(apps["com.apple.Music"]);
    }

    [Fact]
    public async Task Las_acciones_sensibles_indican_si_ya_estaban_aprobadas()
    {
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();
        await SaveOwnAsync(host, client, """, "includeValues": true""");

        var pending = Assert.Single((await FindAsync(client, TemplateService.Own, "mia")).GetProperty("sensitive").EnumerateArray());
        Assert.False(pending.GetProperty("approved").GetBoolean());

        using var approve = await client.PostJsonAsync("/api/approvals", $$"""{ "profileId": "demo", "path": "{{pending.GetProperty("path").GetString()}}" }""");
        approve.EnsureSuccessStatusCode();
        var approved = Assert.Single((await FindAsync(client, TemplateService.Own, "mia")).GetProperty("sensitive").EnumerateArray());
        Assert.True(approved.GetProperty("approved").GetBoolean());
    }

    [Fact]
    public async Task Las_plantillas_exigen_sesion_y_token()
    {
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();
        using var list = await client.SendAsync(HttpMethod.Get, "/api/templates", session: false);
        Assert.Equal(HttpStatusCode.Unauthorized, list.StatusCode);
        using var use = await client.SendAsync(HttpMethod.Post, "/api/templates/builtin/escritorio/use",
            ApiClient.Json("""{ "id": "a", "name": "A" }"""), csrfToken: null);
        Assert.Equal(HttpStatusCode.Forbidden, use.StatusCode);
    }
}
