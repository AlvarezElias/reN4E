using System.Net;
using System.Text;
using System.Text.Json;
using ReN4.Host.IconPacks;

namespace ReN4.Host.Tests;

/// <summary>Builds small <c>.sdIconPack</c> folders in a throwaway directory. Nothing here touches the real StreamDock folder.</summary>
internal sealed class PackSource : IDisposable
{
    public PackSource() => Root = Path.Combine(Path.GetTempPath(), "ren4-iconpack-src-" + Guid.NewGuid().ToString("N"));

    public string Root { get; }

    /// <summary>Creates <c>&lt;Root&gt;/&lt;folder&gt;.sdIconPack</c> with a manifest, an icons list and one PNG per name.</summary>
    public string Pack(
        string folder, string[] images, string? iconsJson = "auto", string manifest = """{ "Name": "Pack de prueba", "Author": "Autora", "Version": "1.2", "URL": "https://example.com/pack", "License": "license.txt" }""",
        bool license = true)
    {
        var root = Path.Combine(Root, folder + ".sdIconPack");
        Directory.CreateDirectory(Path.Combine(root, "icons"));
        File.WriteAllText(Path.Combine(root, "manifest.json"), manifest);
        foreach (var image in images)
        {
            var target = Path.Combine(root, "icons", image);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.WriteAllBytes(target, Profiles.Png);
        }

        if (iconsJson == "auto")
        {
            iconsJson = "[" + string.Join(",", images.Select(i => $$"""{ "path": "{{i}}", "name": "{{Path.GetFileNameWithoutExtension(i)}}", "tags": [] }""")) + "]";
        }

        if (iconsJson is not null)
        {
            File.WriteAllText(Path.Combine(root, "icons.json"), iconsJson);
        }

        if (license)
        {
            File.WriteAllText(Path.Combine(root, "license.txt"), "Licencia de prueba: uso libre.");
        }

        return root;
    }

    public void Dispose()
    {
        if (Directory.Exists(Root))
        {
            Directory.Delete(Root, recursive: true);
        }
    }
}

public class IconPackTests
{
    private static string ImportBody(string path) => JsonSerializer.Serialize(new { path });

    private static async Task<JsonElement> ImportAsync(ApiClient client, string path, HttpStatusCode expected = HttpStatusCode.OK)
    {
        using var response = await client.PostJsonAsync("/api/iconpacks/import", ImportBody(path));
        Assert.Equal(expected, response.StatusCode);
        return await ApiClient.ReadAsync(response);
    }

    private static async Task<JsonElement> GetAsync(ApiClient client, string url)
    {
        using var response = await client.GetAsync(url);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await ApiClient.ReadAsync(response);
    }

    private static string PacksDirectory(TestHost host, string user = "owner") => host.Db.Paths.IconPacksDirectory(user);

    private static IEnumerable<string> Reasons(JsonElement report) =>
        report.GetProperty("omitted").EnumerateArray().Select(o => o.GetProperty("reason").GetString()!);

    [Fact]
    public async Task Gif_search_matches_all_packs_by_name_or_tag_and_paginates_after_filtering()
    {
        using var source = new PackSource();
        foreach (var id in new[] { "verde", "azul" })
        {
            var pack = source.Pack(id, ["onda.gif", "onda.png"], """
                [{"path":"onda.gif","name":"Onda","tags":["música"]},{"path":"onda.png","name":"Onda","tags":["música"]}]
                """);
            File.WriteAllBytes(Path.Combine(pack, "icons", "onda.gif"), "GIF89a00000000"u8.ToArray());
        }
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();
        await ImportAsync(client, source.Root);
        var first = await GetAsync(client, "/api/iconpacks/gifs?q=musica%20onda&limit=1");
        Assert.Equal(2, first.GetProperty("total").GetInt32());
        var item = Assert.Single(first.GetProperty("items").EnumerateArray());
        Assert.Equal("icons/onda.gif", item.GetProperty("path").GetString());
        var next = await GetAsync(client, "/api/iconpacks/gifs?q=musica&offset=1");
        var other = Assert.Single(next.GetProperty("items").EnumerateArray());
        Assert.NotEqual(item.GetProperty("packId").GetString(), other.GetProperty("packId").GetString());
        using var bad = await client.GetAsync("/api/iconpacks/gifs?limit=101");
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
    }

    [Fact]
    public async Task Importa_un_pack_con_icons_json_y_lo_lista()
    {
        using var source = new PackSource();
        var pack = source.Pack("Animales", ["gato.png", "perro.png"], iconsJson: """[ { "path": "gato.png", "name": "Gato", "tags": ["animal", "felino"] }, { "path": "perro.png", "name": "Perro", "tags": ["animal"] } ]""");
        File.WriteAllBytes(Path.Combine(pack, "icon.png"), Profiles.Png);
        File.WriteAllText(Path.Combine(pack, "manifest.json"), """{ "Name": "Animales", "Author": "Autora", "Version": "1.2", "URL": "https://example.com/p", "Icon": "icon.png", "License": "license.txt" }""");
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();

        var report = await ImportAsync(client, pack);

        Assert.True(report.GetProperty("success").GetBoolean());
        Assert.Equal("animales", report.GetProperty("imported")[0].GetProperty("id").GetString());
        Assert.Equal(2, report.GetProperty("imported")[0].GetProperty("icons").GetInt32());
        var list = await GetAsync(client, "/api/iconpacks");
        var item = list.GetProperty("packs")[0];
        Assert.Equal("Animales", item.GetProperty("name").GetString());
        Assert.Equal("Autora", item.GetProperty("author").GetString());
        Assert.Equal("1.2", item.GetProperty("version").GetString());
        Assert.Equal("https://example.com/p", item.GetProperty("url").GetString());
        Assert.Equal(2, item.GetProperty("iconCount").GetInt32());
        Assert.Equal("/api/iconpacks/animales/files/icon.png", item.GetProperty("iconUrl").GetString());
        Assert.True(item.GetProperty("hasLicense").GetBoolean());
    }

    [Fact]
    public async Task Un_pack_sin_icons_json_lista_las_imagenes_con_el_nombre_del_archivo()
    {
        using var source = new PackSource();
        var pack = source.Pack("sin-lista", ["sol.png", "luna.png"], iconsJson: null);
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();

        await ImportAsync(client, pack);

        var page = await GetAsync(client, "/api/iconpacks/sin-lista/icons");
        Assert.Equal(2, page.GetProperty("total").GetInt32());
        Assert.Equal(["luna", "sol"], page.GetProperty("icons").EnumerateArray().Select(i => i.GetProperty("name").GetString()));
        Assert.Equal("icons/luna.png", page.GetProperty("icons")[0].GetProperty("path").GetString());
    }

    [Fact]
    public async Task Las_etiquetas_se_recortan()
    {
        using var source = new PackSource();
        var pack = source.Pack("etiquetas", ["a.png"], iconsJson: """[ { "path": "a.png", "name": "A", "tags": [" uno ", "  dos", ""] } ]""");
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();
        await ImportAsync(client, pack);

        var page = await GetAsync(client, "/api/iconpacks/etiquetas/icons");

        Assert.Equal(["uno", "dos"], page.GetProperty("icons")[0].GetProperty("tags").EnumerateArray().Select(t => t.GetString()));
    }

    [Fact]
    public async Task El_id_sale_del_nombre_de_la_carpeta_saneado()
    {
        using var source = new PackSource();
        var pack = source.Pack("Mi Pack Ñandú_1", ["a.png"]);
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();

        var report = await ImportAsync(client, pack);

        Assert.Equal("mi-pack-nandu-1", report.GetProperty("imported")[0].GetProperty("id").GetString());
        Assert.True(Directory.Exists(Path.Combine(PacksDirectory(host), "mi-pack-nandu-1")));
    }

    [Fact]
    public async Task Una_carpeta_con_varios_packs_los_importa_todos_y_omite_los_rotos()
    {
        using var source = new PackSource();
        source.Pack("uno", ["a.png"]);
        source.Pack("dos", ["b.png"]);
        var roto = source.Pack("roto", ["c.png"]);
        File.WriteAllText(Path.Combine(roto, "manifest.json"), "{ esto no es json");
        Directory.CreateDirectory(Path.Combine(source.Root, "otra-cosa"));
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();

        var report = await ImportAsync(client, source.Root);

        Assert.Equal(["dos", "uno"], report.GetProperty("imported").EnumerateArray().Select(p => p.GetProperty("id").GetString()).Order());
        Assert.Contains(report.GetProperty("omitted").EnumerateArray(), o => o.GetProperty("pack").GetString() == "roto.sdIconPack");
        Assert.False(Directory.Exists(Path.Combine(PacksDirectory(host), "roto")));
    }

    [Fact]
    public async Task Una_ruta_que_escapa_del_pack_se_omite()
    {
        using var source = new PackSource();
        var pack = source.Pack("escape", ["ok.png"], iconsJson: """[ { "path": "ok.png", "name": "Ok" }, { "path": "../../fuera.png", "name": "Fuera" }, { "path": "/etc/hosts.png", "name": "Abs" } ]""");
        File.WriteAllBytes(Path.Combine(source.Root, "fuera.png"), Profiles.Png);
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();

        var report = await ImportAsync(client, pack);

        Assert.Equal(1, report.GetProperty("imported")[0].GetProperty("icons").GetInt32());
        Assert.Equal(2, Reasons(report).Count());
        Assert.Empty(Directory.EnumerateFiles(PacksDirectory(host), "fuera*", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task Un_enlace_simbolico_se_omite()
    {
        using var source = new PackSource();
        var pack = source.Pack("enlaces", ["ok.png", "real.png"]);
        var secret = Path.Combine(source.Root, "secreto.png");
        File.WriteAllBytes(secret, Profiles.Png);
        File.Delete(Path.Combine(pack, "icons", "real.png"));
        File.CreateSymbolicLink(Path.Combine(pack, "icons", "real.png"), secret);
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();

        var report = await ImportAsync(client, pack);

        Assert.Equal(1, report.GetProperty("imported")[0].GetProperty("icons").GetInt32());
        Assert.Contains(report.GetProperty("omitted").EnumerateArray(), o => o.GetProperty("item").GetString() == "real.png");
        Assert.False(File.Exists(Path.Combine(PacksDirectory(host), "enlaces", "icons", "real.png")));
    }

    [Fact]
    public async Task Una_carpeta_de_pack_que_es_enlace_simbolico_se_omite()
    {
        using var source = new PackSource();
        var real = source.Pack("real", ["a.png"]);
        var link = Path.Combine(source.Root, "enlace.sdIconPack");
        Directory.CreateSymbolicLink(link, real);
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();

        var report = await ImportAsync(client, link);

        Assert.False(report.GetProperty("success").GetBoolean());
        Assert.Contains(Reasons(report), r => r.Contains("enlace simbólico"));
    }

    [Fact]
    public async Task Un_manifest_que_es_enlace_simbolico_se_rechaza()
    {
        using var source = new PackSource();
        var pack = source.Pack("manifiesto", ["a.png"]);
        var outside = Path.Combine(source.Root, "otro.json");
        File.WriteAllText(outside, """{ "Name": "Falso" }""");
        File.Delete(Path.Combine(pack, "manifest.json"));
        File.CreateSymbolicLink(Path.Combine(pack, "manifest.json"), outside);
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();

        var report = await ImportAsync(client, pack);

        Assert.False(report.GetProperty("success").GetBoolean());
    }

    [Fact]
    public async Task Un_formato_no_permitido_y_una_imagen_falsa_se_omiten()
    {
        using var source = new PackSource();
        var pack = source.Pack("formatos", ["ok.png", "dibujo.svg", "viejo.bmp"], iconsJson: null);
        File.WriteAllText(Path.Combine(pack, "icons", "falso.png"), "<script>alert(1)</script>");
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();

        var report = await ImportAsync(client, pack);

        Assert.Equal(1, report.GetProperty("imported")[0].GetProperty("icons").GetInt32());
        Assert.Contains(Reasons(report), r => r.Contains("no es una imagen válida", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(Directory.EnumerateFiles(PacksDirectory(host), "*", SearchOption.AllDirectories), f => f.EndsWith(".svg") || f.EndsWith(".bmp") || f.EndsWith("falso.png"));
    }

    [Fact]
    public async Task Una_imagen_demasiado_grande_se_omite()
    {
        using var source = new PackSource();
        var pack = source.Pack("grande", ["ok.png", "enorme.png"]);
        using (var big = new FileStream(Path.Combine(pack, "icons", "enorme.png"), FileMode.Create))
        {
            big.Write(Profiles.Png);
            big.SetLength(33L * 1024 * 1024);
        }

        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();

        var report = await ImportAsync(client, pack);

        Assert.Equal(1, report.GetProperty("imported")[0].GetProperty("icons").GetInt32());
        Assert.Contains(Reasons(report), r => r.Contains("32 MB"));
    }

    [Fact]
    public async Task Los_limites_de_iconos_y_de_tamano_por_pack_se_aplican()
    {
        using var source = new PackSource();
        var pack = source.Pack("limites", ["a.png", "b.png", "c.png"]);
        var directory = Path.Combine(Path.GetTempPath(), "ren4-iconpack-dst-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var byCount = await IconPackImporter.ImportAsync(pack, directory, new IconPackLimits(2, 1024, 1024), CancellationToken.None);
            Assert.Equal(2, byCount.Imported[0].Icons);
            Assert.Contains(byCount.Omitted, o => o.Reason.Contains("límite"));

            var bySize = await IconPackImporter.ImportAsync(pack, directory, new IconPackLimits(100, Profiles.Png.Length * 2, 1024), CancellationToken.None);
            Assert.Equal(2, bySize.Imported[0].Icons);

            var byImage = await IconPackImporter.ImportAsync(pack, directory, new IconPackLimits(100, 1024, 4), CancellationToken.None);
            Assert.False(byImage.Success);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task Solo_se_copian_los_archivos_del_pack()
    {
        using var source = new PackSource();
        var pack = source.Pack("limpio", ["a.png"]);
        File.WriteAllText(Path.Combine(pack, "notas.txt"), "no se copia");
        File.WriteAllText(Path.Combine(pack, "script.sh"), "echo hola");
        Directory.CreateDirectory(Path.Combine(pack, "otra"));
        File.WriteAllBytes(Path.Combine(pack, "otra", "b.png"), Profiles.Png);
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();

        await ImportAsync(client, pack);

        var copied = Directory.EnumerateFiles(Path.Combine(PacksDirectory(host), "limpio"), "*", SearchOption.AllDirectories)
            .Select(f => Path.GetRelativePath(Path.Combine(PacksDirectory(host), "limpio"), f)).Order().ToList();
        Assert.Equal(["icons.json", Path.Combine("icons", "a.png"), "license.txt", "manifest.json"], copied.Order(StringComparer.Ordinal).ToList());
        Assert.DoesNotContain(Directory.EnumerateDirectories(PacksDirectory(host)), d => Path.GetFileName(d).StartsWith('.'));
    }

    [Fact]
    public async Task La_carpeta_del_pack_es_solo_del_usuario()
    {
        using var source = new PackSource();
        var pack = source.Pack("permisos", ["a.png"]);
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();

        await ImportAsync(client, pack);

        if (!OperatingSystem.IsWindows())
        {
            var owner = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
            Assert.Equal(owner, File.GetUnixFileMode(PacksDirectory(host)));
            Assert.Equal(owner, File.GetUnixFileMode(Path.Combine(PacksDirectory(host), "permisos")));
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(Path.Combine(PacksDirectory(host), "permisos", "icons", "a.png")));
        }
    }

    [Fact]
    public async Task La_busqueda_ignora_mayusculas_y_tildes_y_mira_nombre_y_etiquetas()
    {
        using var source = new PackSource();
        var pack = source.Pack("busca", ["a.png", "b.png", "c.png"], iconsJson: """
            [ { "path": "a.png", "name": "Cámara", "tags": ["foto"] },
              { "path": "b.png", "name": "Reloj", "tags": [" Cámara web ", "tiempo"] },
              { "path": "c.png", "name": "Árbol", "tags": ["naturaleza"] } ]
            """);
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();
        await ImportAsync(client, pack);

        var accents = await GetAsync(client, "/api/iconpacks/busca/icons?q=C%C3%A1MARA");
        var plain = await GetAsync(client, "/api/iconpacks/busca/icons?q=camara");
        var tree = await GetAsync(client, "/api/iconpacks/busca/icons?q=arbol");
        var both = await GetAsync(client, "/api/iconpacks/busca/icons?q=camara%20web");
        var none = await GetAsync(client, "/api/iconpacks/busca/icons?q=zzz");

        Assert.Equal(2, accents.GetProperty("total").GetInt32());
        Assert.Equal(2, plain.GetProperty("total").GetInt32());
        Assert.Equal("Árbol", tree.GetProperty("icons")[0].GetProperty("name").GetString());
        Assert.Equal("Reloj", both.GetProperty("icons")[0].GetProperty("name").GetString());
        Assert.Equal(0, none.GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task La_lista_de_iconos_se_pagina()
    {
        using var source = new PackSource();
        var pack = source.Pack("paginas", Enumerable.Range(1, 25).Select(i => $"i{i:00}.png").ToArray());
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();
        await ImportAsync(client, pack);

        var first = await GetAsync(client, "/api/iconpacks/paginas/icons?limit=10");
        var last = await GetAsync(client, "/api/iconpacks/paginas/icons?offset=20&limit=10");

        Assert.Equal(25, first.GetProperty("total").GetInt32());
        Assert.Equal(10, first.GetProperty("icons").GetArrayLength());
        Assert.Equal("i01", first.GetProperty("icons")[0].GetProperty("name").GetString());
        Assert.Equal(5, last.GetProperty("icons").GetArrayLength());
        Assert.Equal(20, last.GetProperty("offset").GetInt32());
    }

    [Theory]
    [InlineData("limit=501")]
    [InlineData("limit=0")]
    [InlineData("limit=abc")]
    [InlineData("offset=-1")]
    public async Task Los_parametros_de_paginacion_invalidos_se_rechazan(string query)
    {
        using var source = new PackSource();
        var pack = source.Pack("param", ["a.png"]);
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();
        await ImportAsync(client, pack);

        using var response = await client.GetAsync("/api/iconpacks/param/icons?" + query);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Sirve_la_imagen_con_su_tipo_y_el_icono_del_pack()
    {
        using var source = new PackSource();
        var pack = source.Pack("imagenes", ["a.png"]);
        File.WriteAllBytes(Path.Combine(pack, "cover.png"), Profiles.Png);
        File.WriteAllText(Path.Combine(pack, "manifest.json"), """{ "Name": "X", "Icon": "cover.png" }""");
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();
        await ImportAsync(client, pack);

        using var image = await client.GetAsync("/api/iconpacks/imagenes/files/icons/a.png");
        using var cover = await client.GetAsync("/api/iconpacks/imagenes/files/cover.png");

        Assert.Equal(HttpStatusCode.OK, image.StatusCode);
        Assert.Equal("image/png", image.Content.Headers.ContentType!.MediaType);
        Assert.Equal(Profiles.Png, await image.Content.ReadAsByteArrayAsync());
        Assert.Equal(HttpStatusCode.OK, cover.StatusCode);
    }

    [Theory]
    [InlineData("manifest.json")]
    [InlineData("icons.json")]
    [InlineData("license.txt")]
    [InlineData("icons/no-existe.png")]
    [InlineData("icons/../manifest.json")]
    [InlineData("..%2Fmanifest.json")]
    [InlineData("icons/%2e%2e/manifest.json")]
    [InlineData("otra/a.png")]
    public async Task Un_archivo_no_declarado_o_fuera_de_la_carpeta_de_imagenes_da_404(string path)
    {
        using var source = new PackSource();
        var pack = source.Pack("cerrado", ["a.png"]);
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();
        await ImportAsync(client, pack);
        Directory.CreateDirectory(Path.Combine(PacksDirectory(host), "cerrado", "otra"));
        File.WriteAllBytes(Path.Combine(PacksDirectory(host), "cerrado", "otra", "a.png"), Profiles.Png);

        using var response = await client.GetAsync("/api/iconpacks/cerrado/files/" + path);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task La_licencia_se_sirve_como_texto_plano_y_sin_licencia_da_404()
    {
        using var source = new PackSource();
        var con = source.Pack("con-licencia", ["a.png"]);
        var sin = source.Pack("sin-licencia", ["a.png"], manifest: """{ "Name": "Sin" }""", license: false);
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();
        await ImportAsync(client, con);
        await ImportAsync(client, sin);

        using var license = await client.GetAsync("/api/iconpacks/con-licencia/license");
        using var missing = await client.GetAsync("/api/iconpacks/sin-licencia/license");

        Assert.Equal(HttpStatusCode.OK, license.StatusCode);
        Assert.Equal("text/plain", license.Content.Headers.ContentType!.MediaType);
        Assert.Equal("Licencia de prueba: uso libre.", await license.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }

    [Fact]
    public async Task Eliminar_un_pack_borra_su_carpeta()
    {
        using var source = new PackSource();
        var pack = source.Pack("borrar", ["a.png"]);
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();
        await ImportAsync(client, pack);

        using var deleted = await client.DeleteAsync("/api/iconpacks/borrar");
        using var again = await client.DeleteAsync("/api/iconpacks/borrar");

        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        Assert.False(Directory.Exists(Path.Combine(PacksDirectory(host), "borrar")));
        Assert.Equal(HttpStatusCode.NotFound, again.StatusCode);
        Assert.Equal(0, (await GetAsync(client, "/api/iconpacks")).GetProperty("packs").GetArrayLength());
    }

    [Theory]
    [InlineData("../otro")]
    [InlineData("..")]
    [InlineData("%2e%2e")]
    [InlineData("NoExiste")]
    public async Task Un_id_invalido_o_inexistente_da_404(string id)
    {
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();

        using var icons = await client.GetAsync($"/api/iconpacks/{id}/icons");
        using var delete = await client.DeleteAsync($"/api/iconpacks/{id}");

        Assert.Equal(HttpStatusCode.NotFound, icons.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, delete.StatusCode);
    }

    [Fact]
    public async Task Reimportar_reemplaza_el_pack()
    {
        using var source = new PackSource();
        var pack = source.Pack("version", ["viejo.png"]);
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();
        await ImportAsync(client, pack);

        Directory.Delete(Path.Combine(pack, "icons"), recursive: true);
        Directory.CreateDirectory(Path.Combine(pack, "icons"));
        File.WriteAllBytes(Path.Combine(pack, "icons", "nuevo.png"), Profiles.Png);
        File.WriteAllText(Path.Combine(pack, "icons.json"), """[ { "path": "nuevo.png", "name": "Nuevo" } ]""");
        await ImportAsync(client, pack);

        var page = await GetAsync(client, "/api/iconpacks/version/icons");
        Assert.Equal(1, page.GetProperty("total").GetInt32());
        Assert.Equal("Nuevo", page.GetProperty("icons")[0].GetProperty("name").GetString());
        Assert.False(File.Exists(Path.Combine(PacksDirectory(host), "version", "icons", "viejo.png")));
        Assert.Single(Directory.EnumerateDirectories(PacksDirectory(host)));
    }

    [Fact]
    public async Task Cada_usuario_ve_solo_sus_packs()
    {
        using var source = new PackSource();
        var pack = source.Pack("mio", ["a.png"]);
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();
        host.Db.Users.Create("ana", "Ana");
        await ImportAsync(client, pack);

        using var switched = await client.SendAsync(HttpMethod.Put, "/api/users/active", ApiClient.Json("""{ "id": "ana" }"""));
        Assert.Equal(HttpStatusCode.OK, switched.StatusCode);

        Assert.Equal(0, (await GetAsync(client, "/api/iconpacks")).GetProperty("packs").GetArrayLength());
        using var icons = await client.GetAsync("/api/iconpacks/mio/icons");
        using var file = await client.GetAsync("/api/iconpacks/mio/files/icons/a.png");
        using var delete = await client.DeleteAsync("/api/iconpacks/mio");
        Assert.Equal(HttpStatusCode.NotFound, icons.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, file.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, delete.StatusCode);
        Assert.True(Directory.Exists(Path.Combine(PacksDirectory(host, "owner"), "mio")));
    }

    [Fact]
    public async Task Un_pack_instalado_con_errores_se_informa_y_no_rompe_la_lista()
    {
        using var source = new PackSource();
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();
        await ImportAsync(client, source.Pack("sano", ["a.png"]));
        await ImportAsync(client, source.Pack("danado", ["a.png"]));
        File.WriteAllText(Path.Combine(PacksDirectory(host), "danado", "manifest.json"), "no es json");

        var list = await GetAsync(client, "/api/iconpacks");

        Assert.Equal(["sano"], list.GetProperty("packs").EnumerateArray().Select(p => p.GetProperty("id").GetString()));
        Assert.Equal("danado", list.GetProperty("problems")[0].GetProperty("id").GetString());
    }

    [Fact]
    public async Task La_url_del_manifiesto_solo_puede_ser_web()
    {
        using var source = new PackSource();
        var pack = source.Pack("enlace-malo", ["a.png"], manifest: """{ "Name": "X", "URL": "javascript:alert(1)" }""");
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();
        await ImportAsync(client, pack);

        var list = await GetAsync(client, "/api/iconpacks");

        Assert.False(list.GetProperty("packs")[0].TryGetProperty("url", out _));
    }

    [Fact]
    public async Task Importar_valida_la_ruta()
    {
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();

        await ImportAsync(client, "", HttpStatusCode.BadRequest);
        await ImportAsync(client, "relativa/pack.sdIconPack", HttpStatusCode.BadRequest);
        await ImportAsync(client, Path.Combine(Path.GetTempPath(), "ren4-no-existe-" + Guid.NewGuid().ToString("N")), HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Una_carpeta_sin_packs_informa_que_no_hay_nada_que_importar()
    {
        using var source = new PackSource();
        Directory.CreateDirectory(source.Root);
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();

        var report = await ImportAsync(client, source.Root);

        Assert.False(report.GetProperty("success").GetBoolean());
        Assert.Contains(Reasons(report), r => r.Contains(".sdIconPack"));
    }

    [Fact]
    public async Task Sin_sesion_o_sin_token_csrf_todo_se_rechaza()
    {
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();

        using var noSession = await client.SendAsync(HttpMethod.Get, "/api/iconpacks", session: false);
        using var noCsrf = await client.SendAsync(HttpMethod.Post, "/api/iconpacks/import", ApiClient.Json(ImportBody("/tmp")), csrfToken: null);
        using var noCsrfDelete = await client.SendAsync(HttpMethod.Delete, "/api/iconpacks/x", csrfToken: null);
        using var noSessionFile = await client.SendAsync(HttpMethod.Get, "/api/iconpacks/x/files/icons/a.png", session: false);

        Assert.Equal(HttpStatusCode.Unauthorized, noSession.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, noCsrf.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, noCsrfDelete.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, noSessionFile.StatusCode);
    }

    [Fact]
    public async Task Elegir_un_icono_del_pack_lo_copia_al_perfil_con_la_api_de_assets()
    {
        using var source = new PackSource();
        var pack = source.Pack("para-perfil", ["a.png"]);
        await using var host = await TestHost.StartAsync();
        host.WriteProfile("demo", Profiles.Plain());
        var client = await host.LoginAsync();
        await ImportAsync(client, pack);

        using var image = await client.GetAsync("/api/iconpacks/para-perfil/files/icons/a.png");
        var bytes = await image.Content.ReadAsByteArrayAsync();
        using var put = await client.SendAsync(HttpMethod.Put, "/api/profiles/demo/assets/assets/a-1234abcd.png", ApiClient.Bytes(bytes));

        Assert.Equal(HttpStatusCode.NoContent, put.StatusCode);
        Assert.Equal(Profiles.Png, await File.ReadAllBytesAsync(Path.Combine(host.ProfilesDirectory, "demo", "assets", "a-1234abcd.png")));
    }

    private static bool TryMakeFifo(string path)
    {
        if (!File.Exists("/usr/bin/mkfifo"))
        {
            return false;
        }

        using var process = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("/usr/bin/mkfifo", [path]) { UseShellExecute = false });
        process!.WaitForExit();
        return process.ExitCode == 0;
    }

    [Fact]
    public async Task Un_fifo_dentro_del_pack_no_cuelga_la_importacion()
    {
        using var source = new PackSource();
        var pack = source.Pack("fifo", ["ok.png"], iconsJson: """[ { "path": "ok.png", "name": "Ok" }, { "path": "tuberia.png", "name": "Tuberia" } ]""");
        if (!TryMakeFifo(Path.Combine(pack, "icons", "tuberia.png")))
        {
            return;
        }

        var directory = Path.Combine(Path.GetTempPath(), "ren4-iconpack-dst-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var import = IconPackImporter.ImportAsync(pack, directory, IconPackLimits.Default, CancellationToken.None);
            Assert.Same(import, await Task.WhenAny(import, Task.Delay(TimeSpan.FromSeconds(15))));
            var result = await import;
            Assert.Equal(1, result.Imported[0].Icons);
            Assert.Contains(result.Omitted, o => o.Item == "tuberia.png");

            // The gate was released: a second import still runs.
            var again = IconPackImporter.ImportAsync(pack, directory, IconPackLimits.Default, CancellationToken.None);
            Assert.Same(again, await Task.WhenAny(again, Task.Delay(TimeSpan.FromSeconds(15))));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task Un_manifest_que_es_fifo_se_rechaza_sin_colgarse()
    {
        using var source = new PackSource();
        var pack = source.Pack("fifo-manifiesto", ["ok.png"]);
        File.Delete(Path.Combine(pack, "manifest.json"));
        if (!TryMakeFifo(Path.Combine(pack, "manifest.json")))
        {
            return;
        }

        var directory = Path.Combine(Path.GetTempPath(), "ren4-iconpack-dst-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var import = IconPackImporter.ImportAsync(pack, directory, IconPackLimits.Default, CancellationToken.None);
            Assert.Same(import, await Task.WhenAny(import, Task.Delay(TimeSpan.FromSeconds(15))));
            Assert.False((await import).Success);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Theory]
    [InlineData("Foo..Bar", "foo.bar")]
    [InlineData("..Foo...", "foo")]
    [InlineData("a.-b", "a-b")]
    public void El_id_nunca_tiene_puntos_seguidos_ni_extremos_raros(string folder, string expected)
    {
        var id = IconPackFormat.IdFromFolderName(folder + ".sdIconPack");
        Assert.Equal(expected, id);
        Assert.True(IconPackFormat.IsValidId(id));
    }

    [Fact]
    public async Task Un_pack_con_dos_puntos_en_el_nombre_se_ve_y_se_puede_borrar()
    {
        using var source = new PackSource();
        var pack = source.Pack("Foo..Bar", ["a.png"]);
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();

        await ImportAsync(client, pack);

        Assert.Equal("foo.bar", (await GetAsync(client, "/api/iconpacks")).GetProperty("packs")[0].GetProperty("id").GetString());
        using var deleted = await client.DeleteAsync("/api/iconpacks/foo.bar");
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
    }

    [Fact]
    public async Task Una_licencia_con_extension_de_imagen_se_omite_y_files_no_sirve_la_licencia()
    {
        using var source = new PackSource();
        var pack = source.Pack("licencia-img", ["a.png"], manifest: """{ "Name": "X", "License": "icons/a.png" }""", license: false);
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();

        var report = await ImportAsync(client, pack);

        Assert.Contains(Reasons(report), r => r.Contains("licencia", StringComparison.OrdinalIgnoreCase));
        using var license = await client.GetAsync("/api/iconpacks/licencia-img/license");
        Assert.Equal(HttpStatusCode.NotFound, license.StatusCode);
        using var text = await client.GetAsync("/api/iconpacks/licencia-img/files/license.txt");
        Assert.Equal(HttpStatusCode.NotFound, text.StatusCode);
    }

    [Fact]
    public async Task Al_importar_se_borran_los_restos_de_importaciones_cortadas()
    {
        using var source = new PackSource();
        var pack = source.Pack("limpieza", ["a.png"]);
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();
        var packs = host.Db.Paths.EnsureIconPacksDirectory("owner");
        Directory.CreateDirectory(Path.Combine(packs, ".tmp-viejo", "icons"));
        Directory.CreateDirectory(Path.Combine(packs, ".old-viejo"));

        await ImportAsync(client, pack);

        Assert.Equal(["limpieza"], Directory.EnumerateDirectories(packs).Select(Path.GetFileName));
    }

    [Fact]
    public async Task Un_archivo_que_supera_el_limite_durante_la_copia_no_se_acepta()
    {
        using var source = new PackSource();
        var pack = source.Pack("tope", ["a.png"]);
        var directory = Path.Combine(Path.GetTempPath(), "ren4-iconpack-dst-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var result = await IconPackImporter.ImportAsync(pack, directory, new IconPackLimits(10, 1024, Profiles.Png.Length - 1), CancellationToken.None);
            Assert.False(result.Success);
            Assert.Empty(Directory.EnumerateDirectories(directory));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}
