using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.Json;

namespace ReN4.Host.Tests;

public class InterchangeApiTests
{
    private static async Task<byte[]> ExportAsync(ApiClient client, string path)
    {
        using var response = await client.GetAsync(path);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadAsByteArrayAsync();
    }

    [Fact]
    public async Task Exportar_un_perfil_descarga_un_ren4_con_su_nombre()
    {
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();
        await client.CreateProfileAsync(Profiles.Plain());

        using var response = await client.GetAsync("/api/profiles/demo/export");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/zip", response.Content.Headers.ContentType!.MediaType);
        Assert.Equal("demo.ren4", response.Content.Headers.ContentDisposition!.FileName);
        using var zip = new ZipArchive(new MemoryStream(await response.Content.ReadAsByteArrayAsync()));
        Assert.Contains(zip.Entries, e => e.FullName == "manifest.json");
        Assert.Contains(zip.Entries, e => e.FullName == "profiles/demo/profile.json");
    }

    [Fact]
    public async Task Exportar_un_perfil_que_no_existe_da_422_en_json()
    {
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();
        using var response = await client.GetAsync("/api/profiles/nada/export");
        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Contains("nada", (await ApiClient.ReadAsync(response)).GetProperty("error").GetString());
    }

    [Fact]
    public async Task Exportar_exige_sesion()
    {
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();
        using var response = await client.SendAsync(HttpMethod.Get, "/api/profiles/demo/export", session: false);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Exportar_todo_incluye_todos_los_perfiles()
    {
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();
        await client.CreateProfileAsync(Profiles.Plain("uno"));
        await client.CreateProfileAsync(Profiles.Plain("dos"));
        using var zip = new ZipArchive(new MemoryStream(await ExportAsync(client, "/api/export")));
        Assert.Contains(zip.Entries, e => e.FullName == "profiles/uno/profile.json");
        Assert.Contains(zip.Entries, e => e.FullName == "profiles/dos/profile.json");
    }

    [Fact]
    public async Task Importar_el_paquete_exportado_crea_el_perfil_con_otro_id_si_ya_existe()
    {
        await using var host = await TestHost.StartAsync(fakeRuntime: true);
        var client = await host.LoginAsync();
        await client.CreateProfileAsync(Profiles.WithCommand());
        var package = await ExportAsync(client, "/api/profiles/demo/export");

        using var response = await client.SendAsync(HttpMethod.Post, "/api/import/ren4", ApiClient.Bytes(package, "application/zip"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await ApiClient.ReadAsync(response);
        Assert.True(body.GetProperty("success").GetBoolean());
        var imported = body.GetProperty("profiles")[0];
        Assert.Equal("demo-2", imported.GetProperty("id").GetString());
        Assert.True(imported.GetProperty("renamed").GetBoolean());
        Assert.Equal(1, body.GetProperty("sensitiveActions").GetInt32());
        Assert.True(File.Exists(Path.Combine(host.ProfilesDirectory, "demo-2", "profile.json")));
        Assert.Contains("reload:demo-2", host.Runtime!.Calls);
    }

    [Fact]
    public async Task Un_paquete_que_no_es_zip_se_informa_sin_crear_nada()
    {
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();

        using var response = await client.SendAsync(HttpMethod.Post, "/api/import/ren4", ApiClient.Bytes(Encoding.UTF8.GetBytes("no soy un zip")));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await ApiClient.ReadAsync(response);
        Assert.False(body.GetProperty("success").GetBoolean());
        Assert.Equal("error", body.GetProperty("messages")[0].GetProperty("severity").GetString());
        Assert.Empty(Directory.GetDirectories(host.ProfilesDirectory));
    }

    [Fact]
    public async Task Importar_exige_el_token_csrf()
    {
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();
        using var response = await client.SendAsync(HttpMethod.Post, "/api/import/ren4", ApiClient.Bytes([1]), csrfToken: null);
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Un_paquete_mayor_que_el_limite_da_413()
    {
        await using var host = await TestHost.StartAsync(configure: o => o with { MaxPackageBytes = 1024 });
        var client = await host.LoginAsync();
        using var response = await client.SendAsync(HttpMethod.Post, "/api/import/ren4", ApiClient.Bytes(new byte[4096]));
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
    }

    [Fact]
    public async Task Importar_streamdock_desde_una_carpeta_inventada_informa_las_acciones()
    {
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();
        var source = Path.Combine(Path.GetTempPath(), "ren4-sd-" + Guid.NewGuid().ToString("N"));
        var profile = Path.Combine(source, "AAAA0000-0000-0000-0000-000000000001.sdProfile");
        Directory.CreateDirectory(profile);
        await File.WriteAllTextAsync(Path.Combine(profile, "manifest.json"), """
            { "Name": "Ejemplo", "DeviceModel": "N4E", "Actions": {
                "0,0": { "Name": "Web", "UUID": "com.hotspot.streamdock.system.website", "Settings": { "path": "https://example.com" }, "Title": "Web" } } }
            """);
        try
        {
            using var response = await client.PostJsonAsync("/api/import/streamdock", JsonSerializer.Serialize(new { path = source, reflow = true }));

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var body = await ApiClient.ReadAsync(response);
            Assert.True(body.TryGetProperty("actions", out var counts));
            Assert.True(counts.GetProperty("converted").GetInt32() + counts.GetProperty("unsupported").GetInt32() + counts.GetProperty("convertedWithWarning").GetInt32() >= 1);
            Assert.False(string.IsNullOrEmpty(body.GetProperty("summary").GetString()));
        }
        finally
        {
            Directory.Delete(source, recursive: true);
        }
    }

    [Fact]
    public async Task Importar_streamdock_sin_ruta_o_con_ruta_relativa_es_400()
    {
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();
        using var empty = await client.PostJsonAsync("/api/import/streamdock", """{"path":""}""");
        Assert.Equal(HttpStatusCode.BadRequest, empty.StatusCode);
        using var relative = await client.PostJsonAsync("/api/import/streamdock", """{"path":"../otra"}""");
        Assert.Equal(HttpStatusCode.BadRequest, relative.StatusCode);
    }

    [Fact]
    public async Task Importar_streamdock_de_una_carpeta_sin_perfiles_no_es_un_error_del_servidor()
    {
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();
        var empty = Path.Combine(Path.GetTempPath(), "ren4-sd-vacio-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(empty);
        try
        {
            using var response = await client.PostJsonAsync("/api/import/streamdock", JsonSerializer.Serialize(new { path = empty }));
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.False((await ApiClient.ReadAsync(response)).GetProperty("success").GetBoolean());
        }
        finally
        {
            Directory.Delete(empty);
        }
    }

    [Fact]
    public async Task Duplicar_copia_el_perfil_y_sus_imagenes_con_id_y_nombre_nuevos()
    {
        await using var host = await TestHost.StartAsync(fakeRuntime: true);
        var client = await host.LoginAsync();
        await client.CreateProfileAsync(Profiles.Plain());
        using var upload = await client.SendAsync(HttpMethod.Put, "/api/profiles/demo/assets/assets/a.png", ApiClient.Bytes(Profiles.Png));
        Assert.Equal(HttpStatusCode.NoContent, upload.StatusCode);

        using var response = await client.PostJsonAsync("/api/profiles/demo/duplicate", """{"id":"copia","name":"Mi copia"}""");

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.True(File.Exists(Path.Combine(host.ProfilesDirectory, "copia", "assets", "a.png")));
        using var read = await client.GetAsync("/api/profiles/copia");
        var body = await ApiClient.ReadAsync(read);
        Assert.Equal("Mi copia", body.GetProperty("profile").GetProperty("name").GetString());
        Assert.Equal("copia", body.GetProperty("profile").GetProperty("id").GetString());
        Assert.Contains("reload:copia", host.Runtime!.Calls);
    }

    [Fact]
    public async Task Duplicar_sobre_un_id_existente_es_conflicto_y_no_toca_el_otro()
    {
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();
        await client.CreateProfileAsync(Profiles.Plain("uno"));
        await client.CreateProfileAsync(Profiles.Plain("dos", "Otro"));
        using var response = await client.PostJsonAsync("/api/profiles/uno/duplicate", """{"id":"dos","name":"x"}""");
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        using var read = await client.GetAsync("/api/profiles/dos");
        Assert.Equal("Otro", (await ApiClient.ReadAsync(read)).GetProperty("profile").GetProperty("pages")[0].GetProperty("keys").GetProperty("1,1").GetProperty("title").GetString());
    }

    [Fact]
    public async Task Duplicar_con_id_invalido_o_perfil_inexistente_falla_con_mensaje()
    {
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();
        await client.CreateProfileAsync(Profiles.Plain());
        using var invalid = await client.PostJsonAsync("/api/profiles/demo/duplicate", """{"id":"Mal Id","name":"x"}""");
        Assert.Equal(HttpStatusCode.UnprocessableEntity, invalid.StatusCode);
        using var missing = await client.PostJsonAsync("/api/profiles/nada/duplicate", """{"id":"otro","name":"x"}""");
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }

    [Fact]
    public async Task La_politica_de_seguridad_ya_no_permite_estilos_en_linea()
    {
        await using var host = await TestHost.StartAsync();
        using var page = await host.Http.GetAsync("/");
        var csp = page.Headers.GetValues("Content-Security-Policy").Single();
        Assert.DoesNotContain("unsafe-inline", csp);
        Assert.Contains("style-src 'self'", csp);
    }

    [Fact]
    public async Task El_editor_se_sirve_sin_sesion_y_con_revalidacion()
    {
        await using var host = await TestHost.StartAsync();
        using var page = await host.Http.GetAsync("/");
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        Assert.Contains("blazor.webassembly", await page.Content.ReadAsStringAsync());
        Assert.Equal("no-cache", page.Headers.CacheControl?.ToString());

        using var script = await host.Http.GetAsync("/_framework/blazor.webassembly.js");
        Assert.Equal(HttpStatusCode.OK, script.StatusCode);
    }

    [Fact]
    public async Task Una_ruta_del_editor_sin_archivo_devuelve_el_index_para_que_el_router_la_resuelva()
    {
        await using var host = await TestHost.StartAsync();
        using var page = await host.Http.GetAsync("/perfil/demo");
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        Assert.Contains("blazor.webassembly", await page.Content.ReadAsStringAsync());
    }
}
