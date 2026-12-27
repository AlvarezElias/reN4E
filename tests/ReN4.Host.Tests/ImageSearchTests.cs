using System.Net;
using System.Text.Json;
using SkiaSharp;

namespace ReN4.Host.Tests;

/// <summary>The search over every pack and the still thumbnails. Packs and images are made up in temporary folders.</summary>
public class ImageSearchTests
{
    /// <summary>A real 1×1 GIF, red.</summary>
    private static readonly byte[] Gif = Convert.FromBase64String("R0lGODlhAQABAIAAAP8AAAAAACwAAAAAAQABAAACAkQBADs=");

    /// <summary>Only the header matters to know whether a WebP moves.</summary>
    private static byte[] Webp(bool animated) =>
        [.. "RIFF"u8, 22, 0, 0, 0, .. "WEBPVP8X"u8, 10, 0, 0, 0, (byte)(animated ? 0x02 : 0x10), 0, 0, 0, 0, 0, 0, 0, 0, 0];

    private static byte[] RealPng(int width, int height)
    {
        using var bitmap = new SKBitmap(width, height);
        bitmap.Erase(SKColors.Blue);
        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    /// <summary>Two packs: «Sonidos» with still and moving images, and «Luces» with one of each.</summary>
    private static PackSource Packs()
    {
        var source = new PackSource();
        var sounds = source.Pack("sonidos", ["onda.gif", "music.png", "eco.webp", "foto.webp", "grande.png", "roto.png"], """
            [{"path":"onda.gif","name":"Onda","tags":["Música"]},{"path":"music.png","name":"music","tags":[]},
             {"path":"eco.webp","name":"Eco","tags":["bucle"]},{"path":"foto.webp","name":"Foto","tags":[]},
             {"path":"grande.png","name":"Cartel","tags":[]},{"path":"roto.png","name":"Dañada","tags":[]}]
            """, """{ "Name": "Sonidos" }""");
        File.WriteAllBytes(Path.Combine(sounds, "icons", "onda.gif"), Gif);
        File.WriteAllBytes(Path.Combine(sounds, "icons", "eco.webp"), Webp(animated: true));
        File.WriteAllBytes(Path.Combine(sounds, "icons", "foto.webp"), Webp(animated: false));
        File.WriteAllBytes(Path.Combine(sounds, "icons", "grande.png"), RealPng(400, 200));
        var lights = source.Pack("luces", ["sol.gif", "farol.png"], """
            [{"path":"sol.gif","name":"Sol","tags":[]},{"path":"farol.png","name":"Farol","tags":["calle"]}]
            """, """{ "Name": "Luces de Árbol" }""");
        File.WriteAllBytes(Path.Combine(lights, "icons", "sol.gif"), Gif);
        return source;
    }

    private static async Task<(TestHost Host, ApiClient Client, PackSource Source)> StartAsync(Func<HostOptions, HostOptions>? configure = null)
    {
        var source = Packs();
        var host = await TestHost.StartAsync(configure: configure);
        var client = await host.LoginAsync();
        using var response = await client.PostJsonAsync("/api/iconpacks/import", JsonSerializer.Serialize(new { path = source.Root }));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (host, client, source);
    }

    private static async Task<JsonElement> SearchAsync(ApiClient client, string query)
    {
        using var response = await client.GetAsync("/api/iconpacks/search" + query);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await ApiClient.ReadAsync(response);
    }

    private static IEnumerable<string> Names(JsonElement page) =>
        page.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("name").GetString()!);

    [Theory]
    [InlineData("musica", "Onda")]
    [InlineData("MÚSICA%20onda", "Onda")]
    [InlineData("bucle", "Eco")]
    [InlineData("farol.png", "Farol")]
    [InlineData("arbol%20calle", "Farol")]
    public async Task Busca_en_nombre_etiquetas_ruta_y_pack_sin_tildes_ni_mayusculas(string query, string expected)
    {
        var (host, client, source) = await StartAsync();
        await using var _ = host;
        using var __ = source;

        var page = await SearchAsync(client, "?q=" + query);

        Assert.Equal([expected], Names(page));
        Assert.Equal(1, page.GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task Coincide_con_todas_las_palabras_de_la_busqueda_o_todas_las_de_la_traduccion()
    {
        var (host, client, source) = await StartAsync();
        await using var _ = host;
        using var __ = source;

        Assert.Equal(["Onda", "music"], Names(await SearchAsync(client, "?q=musica&alt=music")).Order(StringComparer.Ordinal));
        Assert.Empty(Names(await SearchAsync(client, "?q=musica%20calle&alt=music%20calle")));
        Assert.Equal(8, (await SearchAsync(client, "?q=")).GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task Los_tipos_separan_las_imagenes_animadas_y_cada_resultado_lo_dice()
    {
        var (host, client, source) = await StartAsync();
        await using var _ = host;
        using var __ = source;

        var gifs = await SearchAsync(client, "?type=gifs");
        var icons = await SearchAsync(client, "?type=icons");
        var all = await SearchAsync(client, "");

        Assert.Equal(["Eco", "Onda", "Sol"], Names(gifs).Order(StringComparer.Ordinal));
        Assert.Equal(["Cartel", "Dañada", "Farol", "Foto", "music"], Names(icons).Order(StringComparer.Ordinal));
        Assert.All(gifs.GetProperty("items").EnumerateArray(), i => Assert.True(i.GetProperty("animated").GetBoolean()));
        Assert.All(icons.GetProperty("items").EnumerateArray(), i => Assert.False(i.GetProperty("animated").GetBoolean()));
        Assert.Equal(3, all.GetProperty("items").EnumerateArray().Count(i => i.GetProperty("animated").GetBoolean()));
    }

    [Fact]
    public async Task Filtra_por_pack_y_pagina_despues_de_filtrar()
    {
        var (host, client, source) = await StartAsync();
        await using var _ = host;
        using var __ = source;

        var first = await SearchAsync(client, "?pack=luces&limit=1");
        var next = await SearchAsync(client, "?pack=luces&limit=1&offset=1");

        Assert.Equal(2, first.GetProperty("total").GetInt32());
        Assert.Equal(["Sol"], Names(first));
        Assert.Equal(["Farol"], Names(next));
        Assert.Equal(1, next.GetProperty("offset").GetInt32());
        var item = first.GetProperty("items")[0];
        Assert.Equal("luces", item.GetProperty("packId").GetString());
        Assert.Equal("Luces de Árbol", item.GetProperty("packName").GetString());
        Assert.Equal("icons/sol.gif", item.GetProperty("path").GetString());
    }

    [Theory]
    [InlineData("?limit=101", HttpStatusCode.BadRequest)]
    [InlineData("?offset=-1", HttpStatusCode.BadRequest)]
    [InlineData("?type=videos", HttpStatusCode.BadRequest)]
    [InlineData("?pack=no-existe", HttpStatusCode.NotFound)]
    [InlineData("?pack=..%2F..", HttpStatusCode.NotFound)]
    public async Task Rechaza_parametros_que_no_valen(string query, HttpStatusCode expected)
    {
        var (host, client, source) = await StartAsync();
        await using var _ = host;
        using var __ = source;

        using var response = await client.GetAsync("/api/iconpacks/search" + query);

        Assert.Equal(expected, response.StatusCode);
    }

    [Fact]
    public async Task Un_pack_roto_o_que_es_un_enlace_no_rompe_la_busqueda()
    {
        var (host, client, source) = await StartAsync();
        await using var _ = host;
        using var __ = source;
        var installed = host.Db.Paths.IconPacksDirectory("owner");
        Directory.CreateDirectory(Path.Combine(installed, "roto"));
        File.WriteAllText(Path.Combine(installed, "roto", "manifest.json"), "{ no es json");
        Directory.CreateSymbolicLink(Path.Combine(installed, "enlace"), Path.Combine(installed, "luces"));

        var page = await SearchAsync(client, "?q=farol");

        Assert.Equal(["Farol"], Names(page));
    }

    [Fact]
    public async Task Buscar_y_pedir_miniaturas_no_sale_a_internet()
    {
        var iconify = new FakeIconifyHandler();
        var (host, client, source) = await StartAsync(o => o with { OnlineIconsHandler = iconify });
        await using var _ = host;
        using var __ = source;

        await SearchAsync(client, "?q=musica&alt=music");
        using var still = await client.GetAsync("/api/iconpacks/sonidos/files/icons/onda.gif?still=true");

        Assert.Equal(HttpStatusCode.OK, still.StatusCode);
        Assert.Empty(iconify.Requests);
    }

    [Fact]
    public async Task La_busqueda_y_las_miniaturas_piden_sesion()
    {
        var (host, client, source) = await StartAsync();
        await using var _ = host;
        using var __ = source;

        foreach (var url in new[] { "/api/iconpacks/search", "/api/iconpacks/sonidos/files/icons/onda.gif?still=true", "/api/profiles/demo/assets/assets/a.gif?still=true" })
        {
            using var response = await client.SendAsync(HttpMethod.Get, url, session: false);
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }
    }

    [Theory]
    [InlineData("icons/onda.gif", 1, 1, "true")]
    [InlineData("icons/grande.png", 128, 64, "false")]
    public async Task La_miniatura_de_un_pack_es_un_png_de_hasta_128(string path, int width, int height, string animated)
    {
        var (host, client, source) = await StartAsync();
        await using var _ = host;
        using var __ = source;

        using var response = await client.GetAsync($"/api/iconpacks/sonidos/files/{path}?still=true");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("image/png", response.Content.Headers.ContentType!.MediaType);
        Assert.Equal(animated, response.Headers.GetValues("X-ReN4-Animated").Single());
        using var bitmap = SKBitmap.Decode(await response.Content.ReadAsByteArrayAsync());
        Assert.Equal((width, height), (bitmap.Width, bitmap.Height));
    }

    [Theory]
    [InlineData("icons/roto.png", HttpStatusCode.UnprocessableEntity)]
    [InlineData("icons/eco.webp", HttpStatusCode.UnprocessableEntity)]
    [InlineData("icons/no-esta.png", HttpStatusCode.NotFound)]
    [InlineData("manifest.json", HttpStatusCode.NotFound)]
    public async Task Una_imagen_que_no_se_puede_leer_o_no_existe_da_un_error_claro(string path, HttpStatusCode expected)
    {
        var (host, client, source) = await StartAsync();
        await using var _ = host;
        using var __ = source;

        using var response = await client.GetAsync($"/api/iconpacks/sonidos/files/{path}?still=true");

        Assert.Equal(expected, response.StatusCode);
        Assert.NotEmpty((await ApiClient.ReadAsync(response)).GetProperty("error").GetString()!);
    }

    [Fact]
    public async Task La_miniatura_de_un_asset_del_perfil_sigue_las_reglas_de_sus_rutas()
    {
        await using var host = await TestHost.StartAsync();
        host.WriteProfile("demo", Profiles.Plain());
        var assets = Path.Combine(host.ProfilesDirectory, "demo", "assets");
        Directory.CreateDirectory(assets);
        File.WriteAllBytes(Path.Combine(assets, "a.gif"), Gif);
        File.WriteAllBytes(Path.Combine(assets, "roto.png"), Profiles.Png);
        File.WriteAllBytes(Path.Combine(assets, "vacio.png"), []);
        var outside = Path.Combine(host.Root, "afuera.png");
        File.WriteAllBytes(outside, RealPng(10, 10));
        File.CreateSymbolicLink(Path.Combine(assets, "enlace.png"), outside);
        var client = await host.LoginAsync();

        async Task<HttpStatusCode> Status(string path)
        {
            using var response = await client.GetAsync($"/api/profiles/demo/assets/{path}?still=true");
            return response.StatusCode;
        }

        Assert.Equal(HttpStatusCode.OK, await Status("assets/a.gif"));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, await Status("assets/roto.png"));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, await Status("assets/vacio.png"));
        Assert.Equal(HttpStatusCode.BadRequest, await Status("assets/enlace.png"));
        Assert.Equal(HttpStatusCode.NotFound, await Status("assets/no-esta.png"));
        Assert.Equal(HttpStatusCode.BadRequest, await Status("profile.json"));
        Assert.Equal(HttpStatusCode.BadRequest, await Status("assets/.oculto.png"));
    }

    private static bool TryMakeFifo(string path)
    {
        if (!File.Exists("/usr/bin/mkfifo")) return false;
        using var process = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("/usr/bin/mkfifo", [path]) { UseShellExecute = false });
        process!.WaitForExit();
        return process.ExitCode == 0;
    }

    /// <summary>A file just over the limit that takes no room on disk.</summary>
    private static void WriteTooBig(string path)
    {
        using var stream = File.Create(path);
        stream.SetLength(32L * 1024 * 1024 + 1);
    }

    private static async Task<(HttpStatusCode Status, string Error)> FailureAsync(ApiClient client, string path)
    {
        // Opening a FIFO blocks until someone writes: without the guard this would never answer.
        using var response = await client.GetAsync(path).WaitAsync(TimeSpan.FromSeconds(20));
        return (response.StatusCode, (await ApiClient.ReadAsync(response)).GetProperty("error").GetString()!);
    }

    [Fact]
    public async Task Un_fifo_en_el_lugar_de_una_imagen_no_cuelga_la_miniatura_ni_la_busqueda()
    {
        var (host, client, source) = await StartAsync();
        await using var _ = host;
        using var __ = source;
        var icons = Path.Combine(host.Db.Paths.IconPacksDirectory("owner"), "sonidos", "icons");
        File.Delete(Path.Combine(icons, "eco.webp"));
        if (!TryMakeFifo(Path.Combine(icons, "eco.webp"))) return;
        host.WriteProfile("demo", Profiles.Plain());
        var assets = Path.Combine(host.ProfilesDirectory, "demo", "assets");
        Directory.CreateDirectory(assets);
        Assert.True(TryMakeFifo(Path.Combine(assets, "tuberia.png")));

        foreach (var path in new[] { "/api/iconpacks/sonidos/files/icons/eco.webp", "/api/profiles/demo/assets/assets/tuberia.png" })
        {
            var (status, error) = await FailureAsync(client, path + "?still=true");

            Assert.Equal(HttpStatusCode.UnprocessableEntity, status);
            Assert.Equal("La imagen está vacía o no es un archivo normal.", error);
        }

        var moving = await SearchAsync(client, "?type=gifs").WaitAsync(TimeSpan.FromSeconds(20));
        Assert.DoesNotContain("Eco", Names(moving));
    }

    [Fact]
    public async Task Una_imagen_de_mas_de_32_MB_no_se_lee_para_la_miniatura()
    {
        var (host, client, source) = await StartAsync();
        await using var _ = host;
        using var __ = source;
        WriteTooBig(Path.Combine(host.Db.Paths.IconPacksDirectory("owner"), "sonidos", "icons", "grande.png"));
        host.WriteProfile("demo", Profiles.Plain());
        var assets = Path.Combine(host.ProfilesDirectory, "demo", "assets");
        Directory.CreateDirectory(assets);
        WriteTooBig(Path.Combine(assets, "enorme.png"));

        foreach (var path in new[] { "/api/iconpacks/sonidos/files/icons/grande.png", "/api/profiles/demo/assets/assets/enorme.png" })
        {
            var (status, error) = await FailureAsync(client, path + "?still=true");

            Assert.Equal(HttpStatusCode.UnprocessableEntity, status);
            Assert.Equal("La imagen es demasiado grande.", error);
        }
    }
}
