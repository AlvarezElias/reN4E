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
            { "Name": "Ejemplo", "DeviceModel": "N4E", "DeviceUUID": "MBox-N4E", "Actions": {
                "0,1": { "Name": "Web", "UUID": "com.hotspot.streamdock.system.website", "Settings": { "path": "https://example.com" }, "Title": "Web" } } }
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

    // ---- StreamDock 2: analizar, elegir y reemplazar -----------------------------------------

    private sealed class SdFolder : IDisposable
    {
        public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "ren4-sd-api-" + Guid.NewGuid().ToString("N"));

        public SdFolder(params (string Uuid, string Name, string Device)[] profiles)
        {
            Directory.CreateDirectory(Path);
            foreach (var (uuid, name, device) in profiles)
            {
                var directory = System.IO.Path.Combine(Path, uuid + ".sdProfile");
                Directory.CreateDirectory(directory);
                File.WriteAllText(System.IO.Path.Combine(directory, "manifest.json"), $$"""
                    { "Name": "{{name}}", "DeviceUUID": "{{device}}", "DeviceSerialNumber": "SERIE-0000",
                      "AppIdentifier": "/Applications/Editor Ficticio.app", "Pages": { "Current": "P", "Pages": [] },
                      "Actions": {
                        "0,0": { "UUID": "com.hotspot.streamdock.page.change", "Name": "Cambio", "Controller": "", "States": [ { "Title": "P" } ], "Settings": {} },
                        "0,1": { "UUID": "com.hotspot.streamdock.system.website", "Name": "Web", "Controller": "Keypad", "States": [ { "Title": "Web" } ], "Settings": { "path": "https://example.org/{{name.Replace(' ', '-')}}" } } } }
                    """);
            }
        }

        public void Dispose() => Directory.Delete(Path, recursive: true);
    }

    [Fact]
    public async Task Analizar_lista_los_candidatos_con_su_equipo_y_no_escribe_nada()
    {
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();
        using var folder = new SdFolder(("a1", "Para mi N4E", "MBox-N4E"), ("k1", "De fabrica", "K1ProUS "));

        using var response = await client.PostJsonAsync("/api/import/streamdock/analyze", JsonSerializer.Serialize(new { path = folder.Path }));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await ApiClient.ReadAsync(response);
        Assert.True(body.GetProperty("success").GetBoolean());
        var candidates = body.GetProperty("candidates").EnumerateArray().ToList();
        Assert.Equal(["a1", "k1"], candidates.Select(c => c.GetProperty("sourceId").GetString()));
        Assert.True(candidates[0].GetProperty("isN4Family").GetBoolean());
        Assert.Equal("N4E", candidates[0].GetProperty("deviceName").GetString());
        Assert.Equal(1, candidates[0].GetProperty("pages").GetInt32());
        Assert.Equal(1, candidates[0].GetProperty("keys").GetInt32());
        Assert.Equal(1, candidates[0].GetProperty("knobs").GetInt32());
        Assert.Equal("Editor Ficticio", candidates[0].GetProperty("apps")[0].GetString());
        Assert.False(candidates[1].GetProperty("isN4Family").GetBoolean());
        Assert.Equal("K1ProUS", candidates[1].GetProperty("deviceType").GetString());
        Assert.False(candidates[0].GetProperty("assignedToN4E").GetBoolean());
        Assert.DoesNotContain("SERIE-0000", JsonSerializer.Serialize(body));
        Assert.Empty(Directory.GetDirectories(host.ProfilesDirectory));
    }

    [Fact]
    public async Task Analizar_pide_una_ruta_absoluta_y_una_carpeta_sin_perfiles_no_es_un_error_del_servidor()
    {
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();
        using var empty = new SdFolder();

        using var none = await client.PostJsonAsync("/api/import/streamdock/analyze", """{"path":""}""");
        using var relative = await client.PostJsonAsync("/api/import/streamdock/analyze", """{"path":"../otra"}""");
        using var noProfiles = await client.PostJsonAsync("/api/import/streamdock/analyze", JsonSerializer.Serialize(new { path = empty.Path }));

        Assert.Equal(HttpStatusCode.BadRequest, none.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, relative.StatusCode);
        Assert.Equal(HttpStatusCode.OK, noProfiles.StatusCode);
        var body = await ApiClient.ReadAsync(noProfiles);
        Assert.False(body.GetProperty("success").GetBoolean());
        Assert.Contains("streamdock.not-found", body.GetProperty("messages").EnumerateArray().Select(m => m.GetProperty("code").GetString()));
    }

    [Fact]
    public async Task Analizar_exige_la_sesion_y_el_token_como_cualquier_cambio()
    {
        await using var host = await TestHost.StartAsync();
        using var folder = new SdFolder(("a1", "Uno", "MBox-N4E"));

        using var anonymous = await host.Http.PostAsync("/api/import/streamdock/analyze",
            new StringContent(JsonSerializer.Serialize(new { path = folder.Path }), Encoding.UTF8, "application/json"));

        Assert.True(anonymous.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden, anonymous.StatusCode.ToString());
    }

    [Fact]
    public async Task Analizar_con_sesion_pero_sin_token_csrf_se_rechaza_y_no_lee_nada()
    {
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();
        using var folder = new SdFolder(("a1", "Uno", "MBox-N4E"));

        using var response = await client.SendAsync(
            HttpMethod.Post, "/api/import/streamdock/analyze",
            ApiClient.Json(JsonSerializer.Serialize(new { path = folder.Path })), csrfToken: null);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Analizar_marca_como_conectado_solo_lo_que_dice_la_configuracion()
    {
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();
        using var folder = new SdFolder(("a1", "Para mi N4E", "MBox-N4E"), ("p1", "Pro de fábrica", "N4Pro"));

        using var response = await client.PostJsonAsync("/api/import/streamdock/analyze", JsonSerializer.Serialize(new { path = folder.Path }));

        var candidates = (await ApiClient.ReadAsync(response)).GetProperty("candidates").EnumerateArray().ToList();
        Assert.True(candidates[0].GetProperty("connected").GetBoolean());
        Assert.False(candidates[1].GetProperty("connected").GetBoolean());
        Assert.True(candidates[1].GetProperty("isN4Family").GetBoolean());
    }

    [Fact]
    public void Los_avisos_de_la_respuesta_tienen_tope_y_los_errores_nunca_se_pierden()
    {
        var messages = Enumerable.Range(1, 1200).Select(i => new ReN4.Interchange.ReportMessage(ReN4.Interchange.MessageSeverity.Warning, "w", $"aviso {i}")).ToList();
        messages.Add(new(ReN4.Interchange.MessageSeverity.Error, "e", "falló al final"));

        var capped = ReN4.Host.Api.InterchangeEndpoints.CapMessages(messages);

        Assert.Equal(ReN4.Host.Api.InterchangeEndpoints.MaxMessages + 1, capped.Count);
        Assert.Contains(capped, m => m.Code == "e");
        Assert.Equal("aviso 1", capped[0].Text);
        var last = capped[^1];
        Assert.Equal("import.messages-omitted", last.Code);
        Assert.Contains("701", last.Text);   // 1200 warnings, 499 kept
        Assert.Equal(500, ReN4.Host.Api.InterchangeEndpoints.CapMessages(messages.Take(500).ToList()).Count);
    }

    [Fact]
    public async Task Importar_sin_lista_trae_solo_la_familia_N4_y_con_la_lista_trae_lo_elegido()
    {
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();
        using var folder = new SdFolder(("a1", "Para mi N4E", "MBox-N4E"), ("k1", "De fabrica", "K1ProUS"));

        using var byDefault = await client.PostJsonAsync("/api/import/streamdock", JsonSerializer.Serialize(new { path = folder.Path }));
        var first = await ApiClient.ReadAsync(byDefault);
        Assert.Equal(["para-mi-n4e"], first.GetProperty("profiles").EnumerateArray().Select(p => p.GetProperty("id").GetString()));
        Assert.Contains(first.GetProperty("messages").EnumerateArray(), m => m.GetProperty("code").GetString() == "streamdock.omitted");

        using var chosen = await client.PostJsonAsync("/api/import/streamdock", JsonSerializer.Serialize(new { path = folder.Path, profiles = new[] { "k1" } }));
        var second = await ApiClient.ReadAsync(chosen);
        Assert.Equal(["de-fabrica"], second.GetProperty("profiles").EnumerateArray().Select(p => p.GetProperty("id").GetString()));
        var counts = second.GetProperty("profiles")[0].GetProperty("actions");
        Assert.Equal(2, counts.GetProperty("converted").GetInt32());
    }

    [Fact]
    public async Task Importar_con_replace_reemplaza_guarda_un_respaldo_y_recarga_el_perfil()
    {
        await using var host = await TestHost.StartAsync(fakeRuntime: true);
        var client = await host.LoginAsync();
        using var folder = new SdFolder(("a1", "Para mi N4E", "MBox-N4E"));
        using (await client.PostJsonAsync("/api/import/streamdock", JsonSerializer.Serialize(new { path = folder.Path }))) { }

        using var again = await client.PostJsonAsync("/api/import/streamdock", JsonSerializer.Serialize(new { path = folder.Path, replace = true }));

        var body = await ApiClient.ReadAsync(again);
        Assert.True(body.GetProperty("success").GetBoolean());
        var profile = Assert.Single(body.GetProperty("profiles").EnumerateArray());
        Assert.Equal("para-mi-n4e", profile.GetProperty("id").GetString());
        Assert.True(profile.GetProperty("replaced").GetBoolean());
        var backup = body.GetProperty("backup").GetString()!;
        Assert.StartsWith("backups/importacion-", backup);
        var file = Path.Combine(host.Root, backup);
        Assert.True(File.Exists(file));
        if (!OperatingSystem.IsWindows())
        {
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(file));
        }

        using var zip = ZipFile.OpenRead(file);
        Assert.Contains(zip.Entries, e => e.FullName == "profiles/para-mi-n4e/profile.json");
        Assert.Equal(["para-mi-n4e"], Directory.GetDirectories(host.ProfilesDirectory).Select(d => Path.GetFileName(d)!));
        Assert.Contains("reload:para-mi-n4e", host.Runtime!.Calls);
        Assert.Contains(body.GetProperty("messages").EnumerateArray(), m => m.GetProperty("code").GetString() == "import.backup");
    }

    [Fact]
    public async Task Importar_sin_replace_renombra_y_no_deja_respaldo()
    {
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();
        using var folder = new SdFolder(("a1", "Para mi N4E", "MBox-N4E"));
        using (await client.PostJsonAsync("/api/import/streamdock", JsonSerializer.Serialize(new { path = folder.Path }))) { }

        using var again = await client.PostJsonAsync("/api/import/streamdock", JsonSerializer.Serialize(new { path = folder.Path }));

        var body = await ApiClient.ReadAsync(again);
        Assert.Equal("para-mi-n4e-2", body.GetProperty("profiles")[0].GetProperty("id").GetString());
        Assert.False(body.TryGetProperty("backup", out _));
        Assert.False(Directory.Exists(Path.Combine(host.Root, "backups")) && Directory.GetFiles(Path.Combine(host.Root, "backups")).Length > 0);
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
    public async Task El_modelo_3D_y_su_biblioteca_se_sirven_desde_reN4()
    {
        await using var host = await TestHost.StartAsync();
        using var model = await host.Http.GetAsync("/models/n4e.glb");
        Assert.Equal(HttpStatusCode.OK, model.StatusCode);
        Assert.Equal("model/gltf-binary", model.Content.Headers.ContentType?.MediaType);

        foreach (var path in (string[])["/js/deck3d.js", "/lib/three/three.module.js", "/lib/three/three.core.js", "/lib/three/GLTFLoader.js"])
        {
            using var script = await host.Http.GetAsync(path);
            Assert.Equal("text/javascript", script.Content.Headers.ContentType?.MediaType);
            // A bare import needs an import map, which the CSP does not allow.
            Assert.DoesNotMatch(@"(?m)^(\} |import .*)from '[^./]", await script.Content.ReadAsStringAsync());
        }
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
