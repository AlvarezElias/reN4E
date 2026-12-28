using System.Net;
using System.Text;
using System.Text.Json;
using ReN4.Host.OnlineIcons;
using SkiaSharp;

namespace ReN4.Host.Tests;

/// <summary>Plays the part of Iconify. Nothing here ever reaches the network: every answer is built by the test.</summary>
internal sealed class FakeIconifyHandler : HttpMessageHandler
{
    public const string Collections = """
        {
          "mdi":    { "name": "Material de prueba", "total": 3, "author": { "name": "Autora Uno", "url": "https://example.com/uno" },
                      "license": { "title": "Apache 2.0", "spdx": "Apache-2.0", "url": "https://example.com/apache" }, "palette": false },
          "lucide": { "name": "Lucide de prueba", "total": 2, "author": { "name": "Autor Dos" },
                      "license": { "title": "ISC", "spdx": "ISC", "url": "https://example.com/isc" }, "palette": false },
          "gpl":    { "name": "Con GPL", "total": 1, "author": { "name": "Otro" }, "license": { "title": "GPL 3", "spdx": "GPL-3.0-only" }, "palette": false },
          "flags":  { "name": "Banderas", "total": 1, "author": { "name": "Otro" }, "license": { "title": "MIT", "spdx": "MIT" }, "palette": true },
          "nolic":  { "name": "Sin licencia", "total": 1, "palette": false }
        }
        """;

    /// <summary>Body per <c>prefix:name</c>.</summary>
    public Dictionary<string, string> Icons { get; } = new()
    {
        ["mdi:circle"] = """<circle cx="12" cy="12" r="8"/>""",
        ["mdi:square"] = """<rect x="4" y="4" width="16" height="16"/>""",
        ["mdi:evil"] = """<path d="M0 0h4v4z"/><script>alert(1)</script>""",
        ["lucide:dot"] = """<circle cx="12" cy="12" r="3" fill="none" stroke="currentColor" stroke-width="2"/>""",
        ["gpl:a"] = """<circle cx="12" cy="12" r="8"/>""",
        ["flags:a"] = """<circle cx="12" cy="12" r="8"/>""",
    };

    public List<string> SearchHits { get; } = ["mdi:circle", "gpl:a", "flags:a", "mdi:evil", "lucide:dot", "mdi:square"];

    public List<HttpRequestMessage> Requests { get; } = [];

    public Func<HttpRequestMessage, HttpResponseMessage>? Override { get; set; }

    /// <summary>Paths (for example <c>/lucide.json</c>) that fail as if the connection dropped.</summary>
    public HashSet<string> FailPaths { get; } = [];

    /// <summary>Paths that never answer.</summary>
    public HashSet<string> HangPaths { get; } = [];

    public int Count(string pathPrefix) => Requests.Count(r => r.RequestUri!.AbsolutePath.StartsWith(pathPrefix, StringComparison.Ordinal));

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        lock (Requests)
        {
            Requests.Add(request);
        }

        await Task.Yield();
        if (Override is not null)
        {
            return Override(request);
        }

        var uri = request.RequestUri!;
        if (FailPaths.Contains(uri.AbsolutePath))
        {
            throw new HttpRequestException("sin red");
        }

        if (HangPaths.Contains(uri.AbsolutePath))
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
        }

        Assert.Equal("https", uri.Scheme);
        Assert.Equal("api.iconify.design", uri.Host);
        var path = uri.AbsolutePath;
        var query = System.Web.HttpUtility.ParseQueryString(uri.Query);
        if (path == "/collections")
        {
            return Json(Collections);
        }

        if (path == "/search")
        {
            var prefixes = query["prefixes"]?.Split(',');
            var hits = SearchHits.Where(h => prefixes is null || prefixes.Contains(h.Split(':')[0]));
            return Json(JsonSerializer.Serialize(new { icons = hits.ToArray(), total = SearchHits.Count }));
        }

        if (path.EndsWith(".json", StringComparison.Ordinal))
        {
            var prefix = path.Trim('/')[..^".json".Length];
            var wanted = (query["icons"] ?? "").Split(',');
            var icons = new Dictionary<string, object>();
            foreach (var name in wanted)
            {
                if (Icons.TryGetValue(prefix + ":" + name, out var body))
                {
                    icons[name] = new { body };
                }
            }

            return Json(JsonSerializer.Serialize(new { prefix, icons, width = 24, height = 24 }));
        }

        return new HttpResponseMessage(HttpStatusCode.NotFound);
    }

    public static HttpResponseMessage Json(string json) =>
        new(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
}

public class OnlineIconTests
{
    private static Task<TestHost> Start(FakeIconifyHandler handler, FakeRuntime? runtime = null) =>
        TestHost.StartAsync(configure: o => new HostOptions
        {
            Paths = o.Paths, Port = o.Port, Clock = o.Clock, Quiet = o.Quiet, WebRootPath = o.WebRootPath,
            StreamDockAppResources = o.StreamDockAppResources, OnlineIconsHandler = handler,
        });

    private static async Task<JsonElement> GetAsync(ApiClient client, string url, HttpStatusCode expected = HttpStatusCode.OK)
    {
        using var response = await client.GetAsync(url);
        Assert.Equal(expected, response.StatusCode);
        return await ApiClient.ReadAsync(response);
    }

    private static async Task<JsonElement> SaveAsync(ApiClient client, string prefix, string name, string? color = null, HttpStatusCode expected = HttpStatusCode.OK)
    {
        var body = color is null ? $$"""{ "prefix": "{{prefix}}", "name": "{{name}}" }""" : $$"""{ "prefix": "{{prefix}}", "name": "{{name}}", "color": "{{color}}" }""";
        using var response = await client.PostJsonAsync("/api/icons/online/save", body);
        Assert.Equal(expected, response.StatusCode);
        return await ApiClient.ReadAsync(response);
    }

    [Fact]
    public async Task Un_icono_guardado_desde_Iconify_aparece_al_buscar_en_espanol_sin_volver_a_consultar()
    {
        var handler = new FakeIconifyHandler();
        handler.Icons["mdi:music"] = """<circle cx="12" cy="12" r="8"/>""";
        await using var host = await Start(handler);
        var client = await host.LoginAsync();
        await SaveAsync(client, "mdi", "music");
        var asked = handler.Requests.Count;

        var page = await GetAsync(client, "/api/iconpacks/search?q=musica&alt=music");

        Assert.Equal("music", Assert.Single(page.GetProperty("items").EnumerateArray()).GetProperty("name").GetString());
        Assert.Equal(asked, handler.Requests.Count);
    }

    [Fact]
    public async Task Motion_search_preview_and_pack_use_animated_webp()
    {
        var handler = new FakeIconifyHandler();
        handler.Icons["mdi:ring"] = """
            <circle cx="12" cy="4" r="2">
                <animateTransform attributeName="transform" type="rotate" dur="1s" repeatCount="indefinite" values="0 12 12;360 12 12"/>
            </circle>
            """;
        handler.SearchHits.Insert(0, "mdi:ring");
        await using var host = await Start(handler);
        var client = await host.LoginAsync();
        var result = await GetAsync(client, "/api/icons/online/search?q=ring");
        Assert.True(result.GetProperty("icons")[0].GetProperty("animated").GetBoolean());
        using var response = await client.GetAsync("/api/icons/online/preview/mdi/ring.webp");
        Assert.Equal("image/webp", response.Content.Headers.ContentType?.MediaType);
        using var codec = SKCodec.Create(new SKMemoryStream(await response.Content.ReadAsByteArrayAsync()));
        Assert.Equal(12, codec.FrameCount);
        var saved = await SaveAsync(client, "mdi", "ring", "#00ff00");
        Assert.Equal("icons/ring-00ff00.webp", saved.GetProperty("path").GetString());
        using var file = SKCodec.Create(Path.Combine(PackRoot(host, "iconify-mdi"), "icons", "ring-00ff00.webp"));
        Assert.Equal(12, file.FrameCount);
        Assert.Equal(256, file.Info.Width);
    }

    private static string PackRoot(TestHost host, string id, string user = "owner") => Path.Combine(host.Db.Paths.IconPacksDirectory(user), id);

    [Fact]
    public async Task Las_colecciones_ofrecidas_son_solo_las_de_licencia_permitida_y_sin_paleta()
    {
        var handler = new FakeIconifyHandler();
        await using var host = await Start(handler);
        var client = await host.LoginAsync();

        var list = await GetAsync(client, "/api/icons/online/collections");

        var collections = list.GetProperty("collections").EnumerateArray().ToList();
        Assert.Equal(["lucide", "mdi"], collections.Select(c => c.GetProperty("prefix").GetString()!).Order());
        var mdi = collections.Single(c => c.GetProperty("prefix").GetString() == "mdi");
        Assert.Equal("Material de prueba", mdi.GetProperty("name").GetString());
        Assert.Equal("Autora Uno", mdi.GetProperty("author").GetProperty("name").GetString());
        Assert.Equal("Apache-2.0", mdi.GetProperty("license").GetProperty("spdx").GetString());
        Assert.Equal("Apache 2.0", mdi.GetProperty("license").GetProperty("title").GetString());
        Assert.Equal("https://example.com/apache", mdi.GetProperty("license").GetProperty("url").GetString());
        Assert.Equal(3, mdi.GetProperty("total").GetInt32());
    }

    [Theory]
    [InlineData("MIT")]
    [InlineData("Apache-2.0")]
    [InlineData("ISC")]
    [InlineData("BSD-2-Clause")]
    [InlineData("BSD-3-Clause")]
    [InlineData("CC0-1.0")]
    [InlineData("CC-BY-3.0")]
    [InlineData("CC-BY-4.0")]
    [InlineData("OFL-1.1")]
    [InlineData("Unlicense")]
    public void Cada_licencia_de_la_lista_se_acepta(string spdx) =>
        Assert.True(OnlineIconCatalog.IsAllowed(new RemoteCollection("x", "X", null, null, null, spdx, null, 1, false)));

    [Theory]
    [InlineData("GPL-3.0-only")]
    [InlineData("CC-BY-NC-4.0")]
    [InlineData("CC-BY-SA-4.0")]
    [InlineData(null)]
    public void Una_licencia_fuera_de_la_lista_se_omite(string? spdx) =>
        Assert.False(OnlineIconCatalog.IsAllowed(new RemoteCollection("x", "X", null, null, null, spdx, null, 1, false)));

    // The catalogue is tested on its own, with its own clock: moving the host's clock a day would also expire the editor's session.
    [Fact]
    public async Task La_lista_de_colecciones_se_guarda_24_horas()
    {
        var handler = new FakeIconifyHandler();
        var clock = new FakeClock();
        var catalog = new OnlineIconCatalog(new OnlineIconClient(handler), clock);

        await catalog.GetCollectionsAsync(CancellationToken.None);
        clock.Advance(TimeSpan.FromHours(23));
        await catalog.GetCollectionsAsync(CancellationToken.None);
        Assert.Equal(1, handler.Count("/collections"));

        clock.Advance(TimeSpan.FromHours(2));
        await catalog.GetCollectionsAsync(CancellationToken.None);
        Assert.Equal(2, handler.Count("/collections"));
    }

    [Fact]
    public async Task Si_el_servicio_cae_se_sigue_con_la_lista_vieja()
    {
        var handler = new FakeIconifyHandler();
        var clock = new FakeClock();
        var catalog = new OnlineIconCatalog(new OnlineIconClient(handler), clock);
        await catalog.GetCollectionsAsync(CancellationToken.None);

        clock.Advance(TimeSpan.FromHours(30));
        handler.Override = _ => throw new HttpRequestException("sin red");
        var list = await catalog.GetCollectionsAsync(CancellationToken.None);

        Assert.True(list.IsSuccess);
        Assert.Equal(2, list.Value!.Count);
    }

    [Fact]
    public async Task La_busqueda_omite_colecciones_no_permitidas_e_iconos_no_compatibles()
    {
        var handler = new FakeIconifyHandler();
        await using var host = await Start(handler);
        var client = await host.LoginAsync();

        var result = await GetAsync(client, "/api/icons/online/search?q=circulo");

        var icons = result.GetProperty("icons").EnumerateArray().Select(i => $"{i.GetProperty("prefix").GetString()}:{i.GetProperty("name").GetString()}").ToList();
        Assert.Equal(["mdi:circle", "lucide:dot", "mdi:square"], icons);
        Assert.DoesNotContain(handler.Requests, r => r.RequestUri!.AbsolutePath.StartsWith("/gpl", StringComparison.Ordinal) || r.RequestUri.AbsolutePath.StartsWith("/flags", StringComparison.Ordinal));
    }

    [Fact]
    public async Task La_busqueda_respeta_el_filtro_de_coleccion_y_el_limite()
    {
        var handler = new FakeIconifyHandler();
        await using var host = await Start(handler);
        var client = await host.LoginAsync();

        var onlyMdi = await GetAsync(client, "/api/icons/online/search?q=a&prefix=mdi&limit=1");
        Assert.Equal(["circle"], onlyMdi.GetProperty("icons").EnumerateArray().Select(i => i.GetProperty("name").GetString()));
        Assert.Contains(handler.Requests, r => r.RequestUri!.Query.Contains("prefixes=mdi", StringComparison.Ordinal));

        using var notOffered = await client.GetAsync("/api/icons/online/search?q=a&prefix=gpl");
        Assert.Equal(HttpStatusCode.NotFound, notOffered.StatusCode);
    }

    private static List<string> Names(JsonElement result) =>
        [.. result.GetProperty("icons").EnumerateArray().Select(i => $"{i.GetProperty("prefix").GetString()}:{i.GetProperty("name").GetString()}")];

    [Fact]
    public async Task La_busqueda_en_varias_colecciones_consulta_solo_las_que_se_ofrecen()
    {
        var handler = new FakeIconifyHandler();
        await using var host = await Start(handler);
        var client = await host.LoginAsync();

        var result = await GetAsync(client, "/api/icons/online/search?q=a&prefixes=lucide,gpl,flags,mdi,noexiste,lucide&limit=64");

        Assert.Equal(["mdi:circle", "lucide:dot", "mdi:square"], Names(result));
        var search = Assert.Single(handler.Requests, r => r.RequestUri!.AbsolutePath == "/search");
        Assert.Equal("?query=a&limit=84&prefixes=lucide,mdi", search.RequestUri!.Query);
        Assert.Equal(1, handler.Count("/mdi.json"));
        Assert.Equal(1, handler.Count("/lucide.json"));
        Assert.Equal(0, handler.Count("/gpl.json"));
        Assert.Equal(0, handler.Count("/flags.json"));
    }

    [Fact]
    public async Task La_lista_de_colecciones_no_trae_iconos_de_otras_aunque_el_servicio_los_mande()
    {
        var handler = new FakeIconifyHandler();
        handler.Override = request => request.RequestUri!.AbsolutePath switch
        {
            "/collections" => FakeIconifyHandler.Json(FakeIconifyHandler.Collections),
            "/search" => FakeIconifyHandler.Json("""{"icons":["lucide:dot","mdi:circle"]}"""),
            _ => FakeIconifyHandler.Json("""{"icons":{"circle":{"body":"<circle cx=\"12\" cy=\"12\" r=\"8\"/>"}},"width":24,"height":24}"""),
        };
        await using var host = await Start(handler);
        var client = await host.LoginAsync();

        var result = await GetAsync(client, "/api/icons/online/search?q=a&prefixes=mdi");

        Assert.Equal(["mdi:circle"], Names(result));
    }

    [Fact]
    public async Task Sin_ninguna_coleccion_ofrecida_la_lista_vuelve_vacia_sin_buscar()
    {
        var handler = new FakeIconifyHandler();
        await using var host = await Start(handler);
        var client = await host.LoginAsync();

        var result = await GetAsync(client, "/api/icons/online/search?q=a&prefixes=gpl,noexiste");

        Assert.Empty(Names(result));
        Assert.Equal(0, handler.Count("/search"));
    }

    [Theory]
    [InlineData("mdi,../x")]
    [InlineData("mdi,")]
    [InlineData(",")]
    [InlineData("MDI")]
    [InlineData("mdi%26limit=999")]
    [InlineData("a,b,c,d,e,f,g,h,i,j,k,l,m,n,o,p,q")]
    public async Task Una_lista_de_colecciones_mal_formada_o_muy_larga_se_rechaza_sin_salir_a_la_red(string prefixes)
    {
        var handler = new FakeIconifyHandler();
        await using var host = await Start(handler);
        var client = await host.LoginAsync();

        using var response = await client.GetAsync("/api/icons/online/search?q=a&prefixes=" + prefixes);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task No_se_admiten_prefix_y_prefixes_juntos_y_dieciseis_colecciones_si()
    {
        var handler = new FakeIconifyHandler();
        await using var host = await Start(handler);
        var client = await host.LoginAsync();

        using var both = await client.GetAsync("/api/icons/online/search?q=a&prefix=mdi&prefixes=lucide");
        Assert.Equal(HttpStatusCode.BadRequest, both.StatusCode);
        Assert.Empty(handler.Requests);

        var sixteen = await GetAsync(client, "/api/icons/online/search?q=a&prefixes=mdi,b,c,d,e,f,g,h,i,j,k,l,m,n,o,p");
        Assert.Equal(["mdi:circle", "mdi:square"], Names(sixteen));
    }

    [Theory]
    [InlineData("/api/icons/online/search")]
    [InlineData("/api/icons/online/search?q=")]
    [InlineData("/api/icons/online/search?q=a&limit=500")]
    [InlineData("/api/icons/online/search?q=a&limit=abc")]
    [InlineData("/api/icons/online/search?q=a&prefix=../x")]
    [InlineData("/api/icons/online/preview/mdi/circle.png?size=8")]
    [InlineData("/api/icons/online/preview/mdi/circle.png?color=rojo")]
    [InlineData("/api/icons/online/preview/mdi/circle.svg")]
    public async Task Los_parametros_mal_formados_se_rechazan_sin_salir_a_la_red(string url)
    {
        var handler = new FakeIconifyHandler();
        await using var host = await Start(handler);
        var client = await host.LoginAsync();

        using var response = await client.GetAsync(url);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task La_miniatura_se_dibuja_en_el_host_con_el_color_pedido()
    {
        var handler = new FakeIconifyHandler();
        await using var host = await Start(handler);
        var client = await host.LoginAsync();

        using var response = await client.GetAsync("/api/icons/online/preview/mdi/circle.png?size=48&color=%23ff0000");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("image/png", response.Content.Headers.ContentType!.MediaType);
        using var bitmap = SKBitmap.Decode(await response.Content.ReadAsByteArrayAsync());
        Assert.Equal((48, 48), (bitmap.Width, bitmap.Height));
        var center = bitmap.GetPixel(24, 24);
        Assert.Equal((255, 0, 0, 255), (center.Red, center.Green, center.Blue, center.Alpha));
        Assert.Equal(0, bitmap.GetPixel(1, 1).Alpha);
    }

    [Fact]
    public async Task La_miniatura_quieta_de_un_icono_que_se_dibuja_solo_es_un_PNG_con_dibujo()
    {
        var handler = new FakeIconifyHandler();
        handler.Icons["mdi:line"] = """
            <path fill="none" stroke="currentColor" stroke-width="2" stroke-dasharray="20" stroke-dashoffset="20" d="M2 12h20">
              <animate fill="freeze" attributeName="stroke-dashoffset" dur="0.5s" values="20;0"/>
            </path>
            """;
        await using var host = await Start(handler);
        var client = await host.LoginAsync();

        using var moving = await client.GetAsync("/api/icons/online/preview/mdi/line.webp");
        using var still = await client.GetAsync("/api/icons/online/preview/mdi/line.webp?still=true");

        Assert.Equal("image/webp", moving.Content.Headers.ContentType?.MediaType);
        Assert.Equal("image/png", still.Content.Headers.ContentType?.MediaType);
        using var first = SKBitmap.Decode(await moving.Content.ReadAsByteArrayAsync());
        using var frame = SKBitmap.Decode(await still.Content.ReadAsByteArrayAsync());
        Assert.Equal((byte)0, first.GetPixel(32, 32).Alpha);
        Assert.Equal((byte)255, frame.GetPixel(32, 32).Alpha);
    }

    [Fact]
    public async Task Un_icono_que_se_dibuja_solo_tambien_se_ve_quieto_una_vez_guardado_en_el_pack_y_en_el_perfil()
    {
        var handler = new FakeIconifyHandler();
        handler.Icons["mdi:line"] = """
            <path fill="none" stroke="currentColor" stroke-width="2" stroke-dasharray="20" stroke-dashoffset="20" d="M2 12h20">
              <animate fill="freeze" attributeName="stroke-dashoffset" dur="0.5s" values="20;0"/>
            </path>
            """;
        await using var host = await Start(handler);
        host.WriteProfile("demo", Profiles.Plain());
        var client = await host.LoginAsync();
        var saved = await SaveAsync(client, "mdi", "line");
        var file = $"/api/iconpacks/{saved.GetProperty("packId").GetString()}/files/{saved.GetProperty("path").GetString()}";
        using var original = await client.GetAsync(file);
        const string asset = "/api/profiles/demo/assets/assets/line.webp";
        using var put = await client.SendAsync(HttpMethod.Put, asset, ApiClient.Bytes(await original.Content.ReadAsByteArrayAsync()));
        Assert.Equal(HttpStatusCode.NoContent, put.StatusCode);

        foreach (var url in new[] { file + "?still=true", asset + "?still=true" })
        {
            using var response = await client.GetAsync(url);
            using var still = SKBitmap.Decode(await response.Content.ReadAsByteArrayAsync());
            Assert.True(still.GetPixel(still.Width / 2, still.Height / 2).Alpha == 255, url);
        }
    }

    [Fact]
    public async Task Pedir_quieta_una_miniatura_fija_no_la_cambia()
    {
        await using var host = await Start(new FakeIconifyHandler());
        var client = await host.LoginAsync();

        using var plain = await client.GetAsync("/api/icons/online/preview/mdi/circle.png");
        using var still = await client.GetAsync("/api/icons/online/preview/mdi/circle.png?still=true");

        Assert.Equal(await plain.Content.ReadAsByteArrayAsync(), await still.Content.ReadAsByteArrayAsync());
    }

    [Fact]
    public async Task La_miniatura_es_blanca_por_defecto()
    {
        var handler = new FakeIconifyHandler();
        await using var host = await Start(handler);
        var client = await host.LoginAsync();

        using var response = await client.GetAsync("/api/icons/online/preview/mdi/circle.png");

        using var bitmap = SKBitmap.Decode(await response.Content.ReadAsByteArrayAsync());
        Assert.Equal((64, 64), (bitmap.Width, bitmap.Height));
        var center = bitmap.GetPixel(32, 32);
        Assert.Equal((255, 255, 255, 255), (center.Red, center.Green, center.Blue, center.Alpha));
    }

    [Fact]
    public async Task Un_icono_no_compatible_o_inexistente_o_de_otra_licencia_no_se_dibuja()
    {
        var handler = new FakeIconifyHandler();
        await using var host = await Start(handler);
        var client = await host.LoginAsync();

        using var evil = await client.GetAsync("/api/icons/online/preview/mdi/evil.png");
        using var missing = await client.GetAsync("/api/icons/online/preview/mdi/nada.png");
        using var gpl = await client.GetAsync("/api/icons/online/preview/gpl/a.png");
        using var palette = await client.GetAsync("/api/icons/online/preview/flags/a.png");

        Assert.Equal(HttpStatusCode.UnprocessableEntity, evil.StatusCode);
        Assert.Contains("compatible", (await ApiClient.ReadAsync(evil)).GetProperty("error").GetString());
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, gpl.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, palette.StatusCode);
    }

    [Fact]
    public async Task Guardar_crea_el_pack_con_manifiesto_lista_y_licencia()
    {
        var handler = new FakeIconifyHandler();
        await using var host = await Start(handler);
        var client = await host.LoginAsync();

        var saved = await SaveAsync(client, "mdi", "circle", "#00ff00");

        Assert.Equal("iconify-mdi", saved.GetProperty("packId").GetString());
        Assert.Equal("icons/circle-00ff00.png", saved.GetProperty("path").GetString());
        var root = PackRoot(host, "iconify-mdi");
        using var bitmap = SKBitmap.Decode(Path.Combine(root, "icons", "circle-00ff00.png"));
        Assert.Equal((256, 256), (bitmap.Width, bitmap.Height));
        Assert.Equal((0, 255, 0), (bitmap.GetPixel(128, 128).Red, bitmap.GetPixel(128, 128).Green, bitmap.GetPixel(128, 128).Blue));

        var manifest = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(root, "manifest.json"))).RootElement;
        Assert.Equal("Material de prueba (Iconify)", manifest.GetProperty("Name").GetString());
        Assert.Equal("Autora Uno", manifest.GetProperty("Author").GetString());
        Assert.Equal("https://icon-sets.iconify.design/mdi/", manifest.GetProperty("URL").GetString());
        var license = await File.ReadAllTextAsync(Path.Combine(root, "license.txt"));
        Assert.Contains("Apache-2.0", license);
        Assert.Contains("Autora Uno", license);
        Assert.Contains("https://example.com/apache", license);
        Assert.Contains("2026-01-15", license);
        var list = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(root, "icons.json"))).RootElement;
        Assert.Equal("circle-00ff00.png", list[0].GetProperty("path").GetString());
        Assert.Equal("circle", list[0].GetProperty("name").GetString());
    }

    [Fact]
    public async Task El_pack_guardado_se_ve_y_se_sirve_como_cualquier_pack_local()
    {
        var handler = new FakeIconifyHandler();
        await using var host = await Start(handler);
        var client = await host.LoginAsync();
        var saved = await SaveAsync(client, "mdi", "circle");

        var packs = await GetAsync(client, "/api/iconpacks");
        var pack = packs.GetProperty("packs").EnumerateArray().Single();
        Assert.Equal("iconify-mdi", pack.GetProperty("id").GetString());
        Assert.True(pack.GetProperty("hasLicense").GetBoolean());
        Assert.Empty(packs.GetProperty("problems").EnumerateArray());

        using var file = await client.GetAsync($"/api/iconpacks/iconify-mdi/files/{saved.GetProperty("path").GetString()}");
        Assert.Equal(HttpStatusCode.OK, file.StatusCode);
        Assert.Equal("image/png", file.Content.Headers.ContentType!.MediaType);
        using var license = await client.GetAsync("/api/iconpacks/iconify-mdi/license");
        Assert.Contains("Apache-2.0", await license.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Guardar_dos_iconos_deja_un_solo_pack_con_los_dos()
    {
        var handler = new FakeIconifyHandler();
        await using var host = await Start(handler);
        var client = await host.LoginAsync();

        await SaveAsync(client, "mdi", "circle");
        await SaveAsync(client, "mdi", "square");

        Assert.Equal(["iconify-mdi"], Directory.EnumerateDirectories(host.Db.Paths.IconPacksDirectory("owner")).Select(Path.GetFileName));
        var page = await GetAsync(client, "/api/iconpacks/iconify-mdi/icons");
        Assert.Equal(2, page.GetProperty("total").GetInt32());
        Assert.Equal(["circle", "square"], page.GetProperty("icons").EnumerateArray().Select(i => i.GetProperty("name").GetString()!).Order());
        Assert.Contains("Apache-2.0", await File.ReadAllTextAsync(Path.Combine(PackRoot(host, "iconify-mdi"), "license.txt")));
        Assert.Empty(Directory.EnumerateFileSystemEntries(host.Db.Paths.IconPacksDirectory("owner"), ".*"));
    }

    [Fact]
    public async Task Otra_coleccion_es_otro_pack_con_su_propia_licencia()
    {
        var handler = new FakeIconifyHandler();
        await using var host = await Start(handler);
        var client = await host.LoginAsync();

        await SaveAsync(client, "mdi", "circle");
        await SaveAsync(client, "lucide", "dot");

        Assert.Equal(["iconify-lucide", "iconify-mdi"], Directory.EnumerateDirectories(host.Db.Paths.IconPacksDirectory("owner")).Select(d => Path.GetFileName(d)!).Order());
        Assert.Contains("ISC", await File.ReadAllTextAsync(Path.Combine(PackRoot(host, "iconify-lucide"), "license.txt")));
    }

    [Fact]
    public async Task El_mismo_icono_con_otro_color_es_otro_archivo_y_con_el_mismo_no_se_repite()
    {
        var handler = new FakeIconifyHandler();
        await using var host = await Start(handler);
        var client = await host.LoginAsync();

        var white = await SaveAsync(client, "mdi", "circle");
        var red = await SaveAsync(client, "mdi", "circle", "F00");
        var again = await SaveAsync(client, "mdi", "circle", "#FF0000");

        Assert.Equal("icons/circle-ffffff.png", white.GetProperty("path").GetString());
        Assert.Equal("icons/circle-ff0000.png", red.GetProperty("path").GetString());
        Assert.Equal(red.GetProperty("path").GetString(), again.GetProperty("path").GetString());
        var page = await GetAsync(client, "/api/iconpacks/iconify-mdi/icons");
        Assert.Equal(2, page.GetProperty("total").GetInt32());
        Assert.Equal(2, Directory.EnumerateFiles(Path.Combine(PackRoot(host, "iconify-mdi"), "icons")).Count());
    }

    [Theory]
    [InlineData("""{ "prefix": "mdi", "name": "../../x" }""", HttpStatusCode.BadRequest)]
    [InlineData("""{ "prefix": "../mdi", "name": "circle" }""", HttpStatusCode.BadRequest)]
    [InlineData("""{ "prefix": "mdi", "name": "circle", "color": "azul" }""", HttpStatusCode.BadRequest)]
    [InlineData("""{ "name": "circle" }""", HttpStatusCode.BadRequest)]
    [InlineData("""{ "prefix": "mdi", "name": "nada" }""", HttpStatusCode.NotFound)]
    [InlineData("""{ "prefix": "gpl", "name": "a" }""", HttpStatusCode.NotFound)]
    [InlineData("""{ "prefix": "mdi", "name": "evil" }""", HttpStatusCode.UnprocessableEntity)]
    public async Task Guardar_algo_invalido_no_deja_nada_en_disco(string body, HttpStatusCode expected)
    {
        var handler = new FakeIconifyHandler();
        await using var host = await Start(handler);
        var client = await host.LoginAsync();

        using var response = await client.PostJsonAsync("/api/icons/online/save", body);

        Assert.Equal(expected, response.StatusCode);
        Assert.False(Directory.Exists(host.Db.Paths.IconPacksDirectory("owner")) && Directory.EnumerateFileSystemEntries(host.Db.Paths.IconPacksDirectory("owner")).Any());
    }

    [Fact]
    public async Task Si_falla_una_coleccion_la_busqueda_sigue_con_las_demas()
    {
        var handler = new FakeIconifyHandler();
        handler.FailPaths.Add("/lucide.json");
        await using var host = await Start(handler);
        var client = await host.LoginAsync();

        var result = await GetAsync(client, "/api/icons/online/search?q=a");

        Assert.Equal(["mdi:circle", "mdi:square"], result.GetProperty("icons").EnumerateArray().Select(i => $"{i.GetProperty("prefix").GetString()}:{i.GetProperty("name").GetString()}"));
    }

    [Fact]
    public async Task Si_fallan_todas_las_colecciones_la_busqueda_da_el_error()
    {
        var handler = new FakeIconifyHandler();
        handler.FailPaths.Add("/lucide.json");
        handler.FailPaths.Add("/mdi.json");
        await using var host = await Start(handler);
        var client = await host.LoginAsync();

        using var response = await client.GetAsync("/api/icons/online/search?q=a");

        Assert.Equal(HttpStatusCode.BadGateway, response.StatusCode);
    }

    [Fact]
    public async Task La_busqueda_tiene_un_plazo_total()
    {
        var handler = new FakeIconifyHandler();
        handler.HangPaths.Add("/mdi.json");
        var catalog = new OnlineIconCatalog(new OnlineIconClient(handler), new FakeClock(), TimeSpan.FromMilliseconds(150));

        var result = await catalog.SearchAsync("a", null, 10, CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Contains("tardó demasiado", result.Error);
    }

    /// <summary>Every search finds eight icons of its own in each of two collections.</summary>
    private static FakeIconifyHandler Endless()
    {
        var handler = new FakeIconifyHandler();
        handler.Override = request =>
        {
            var uri = request.RequestUri!;
            var query = System.Web.HttpUtility.ParseQueryString(uri.Query);
            if (uri.AbsolutePath == "/collections") return FakeIconifyHandler.Json(FakeIconifyHandler.Collections);
            if (uri.AbsolutePath == "/search")
            {
                var hits = new[] { "mdi", "lucide" }.SelectMany(p => Enumerable.Range(0, 8).Select(i => $"{p}:{query["query"]}-{i}"));
                return FakeIconifyHandler.Json(JsonSerializer.Serialize(new { icons = hits.ToArray(), total = 16 }));
            }

            var icons = query["icons"]!.Split(',').ToDictionary(n => n, _ => new { body = """<circle cx="12" cy="12" r="8"/>""" });
            return FakeIconifyHandler.Json(JsonSerializer.Serialize(new { prefix = uri.AbsolutePath.Trim('/')[..^5], icons, width = 24, height = 24 }));
        };
        return handler;
    }

    [Theory]
    [InlineData(4)]
    [InlineData(20)]
    public async Task Busquedas_simultaneas_que_pasan_el_limite_de_la_cache_llegan_completas(int cacheSize)
    {
        var catalog = new OnlineIconCatalog(new OnlineIconClient(Endless()), new FakeClock(), cacheSize: cacheSize);

        var results = await Task.WhenAll(Enumerable.Range(0, 12).Select(i => catalog.SearchAsync($"q{i}", null, 40, CancellationToken.None)));

        Assert.All(results, r => Assert.Equal(16, r.Value!.Count));
    }

    [Fact]
    public async Task Al_pasar_el_limite_salen_de_la_cache_los_iconos_mas_viejos()
    {
        var handler = Endless();
        var clock = new FakeClock();
        var catalog = new OnlineIconCatalog(new OnlineIconClient(handler), clock, cacheSize: 40);
        async Task<int> Downloads(string query)
        {
            var before = handler.Count("/mdi.json") + handler.Count("/lucide.json");
            Assert.Equal(16, (await catalog.SearchAsync(query, null, 40, CancellationToken.None)).Value!.Count);
            clock.Advance(TimeSpan.FromMinutes(1));
            return handler.Count("/mdi.json") + handler.Count("/lucide.json") - before;
        }

        Assert.Equal(2, await Downloads("a"));
        Assert.Equal(2, await Downloads("b"));
        Assert.Equal(2, await Downloads("c"));

        Assert.Equal(0, await Downloads("c"));
        Assert.Equal(0, await Downloads("b"));
        Assert.NotEqual(0, await Downloads("a"));
    }

    [Fact]
    public async Task Un_pack_importado_con_el_mismo_id_no_se_toca_y_da_409()
    {
        using var source = new PackSource();
        var folder = source.Pack("iconify-mdi", ["circle-ffffff.png"]);
        var handler = new FakeIconifyHandler();
        await using var host = await Start(handler);
        var client = await host.LoginAsync();
        using var import = await client.PostJsonAsync("/api/iconpacks/import", JsonSerializer.Serialize(new { path = folder }));
        Assert.Equal(HttpStatusCode.OK, import.StatusCode);
        var root = PackRoot(host, "iconify-mdi");
        var before = Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories).Order().Select(f => (f, File.ReadAllBytes(f).Length)).ToList();

        var result = await SaveAsync(client, "mdi", "circle", expected: HttpStatusCode.Conflict);

        Assert.Equal("Ya hay un pack iconify-mdi que no viene de Iconify.", result.GetProperty("error").GetString());
        Assert.Equal(before, Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories).Order().Select(f => (f, File.ReadAllBytes(f).Length)).ToList());
        Assert.Contains("Licencia de prueba", await File.ReadAllTextAsync(Path.Combine(root, "license.txt")));
    }

    [Fact]
    public async Task Los_textos_de_la_coleccion_no_inventan_lineas_en_la_licencia()
    {
        var handler = new FakeIconifyHandler
        {
            Override = request => request.RequestUri!.AbsolutePath switch
            {
                "/collections" => FakeIconifyHandler.Json("""
                    { "mdi": { "name": "Uno\nLicencia: falsa\u202Efdp", "total": 1, "author": { "name": "Autora\r\nFalso: x" },
                      "license": { "title": "MIT", "spdx": "MIT" }, "palette": false } }
                    """),
                _ => FakeIconifyHandler.Json("""{ "prefix": "mdi", "width": 24, "height": 24, "icons": { "circle": { "body": "<circle cx=\"12\" cy=\"12\" r=\"8\"/>" } } }"""),
            },
        };
        await using var host = await Start(handler);
        var client = await host.LoginAsync();

        await SaveAsync(client, "mdi", "circle");

        var license = await File.ReadAllTextAsync(Path.Combine(PackRoot(host, "iconify-mdi"), "license.txt"));
        Assert.DoesNotContain('\u202E', license);
        Assert.Contains("Colección: Uno Licencia: falsafdp (mdi)", license);
        Assert.Contains("Autor: Autora Falso: x", license);
        Assert.Equal(1, license.Split('\n').Count(l => l.StartsWith("Licencia:", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task Sin_conexion_la_api_responde_un_mensaje_claro_y_no_una_excepcion()
    {
        var handler = new FakeIconifyHandler { Override = _ => throw new HttpRequestException("sin red") };
        await using var host = await Start(handler);
        var client = await host.LoginAsync();

        using var response = await client.GetAsync("/api/icons/online/collections");

        Assert.Equal(HttpStatusCode.BadGateway, response.StatusCode);
        Assert.StartsWith("No se pudo conectar con Iconify", (await ApiClient.ReadAsync(response)).GetProperty("error").GetString());
    }

    [Fact]
    public async Task Con_la_preferencia_desactivada_todo_responde_403_y_no_sale_a_la_red()
    {
        var handler = new FakeIconifyHandler();
        await using var host = await Start(handler);
        var client = await host.LoginAsync();
        using var off = await client.SendAsync(HttpMethod.Put, "/api/icons/online/settings", ApiClient.Json("""{ "enabled": false }"""));
        Assert.Equal(HttpStatusCode.OK, off.StatusCode);

        foreach (var url in new[] { "/api/icons/online/collections", "/api/icons/online/search?q=a", "/api/icons/online/preview/mdi/circle.png" })
        {
            using var response = await client.GetAsync(url);
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
            Assert.Equal("La búsqueda de iconos en internet está desactivada.", (await ApiClient.ReadAsync(response)).GetProperty("error").GetString());
        }

        await SaveAsync(client, "mdi", "circle", expected: HttpStatusCode.Forbidden);
        Assert.Empty(handler.Requests);
        Assert.False((await GetAsync(client, "/api/icons/online/settings")).GetProperty("enabled").GetBoolean());

        using var on = await client.SendAsync(HttpMethod.Put, "/api/icons/online/settings", ApiClient.Json("""{ "enabled": true }"""));
        Assert.Equal(HttpStatusCode.OK, on.StatusCode);
        await GetAsync(client, "/api/icons/online/collections");
    }

    [Fact]
    public async Task La_busqueda_viene_activada_por_defecto()
    {
        await using var host = await Start(new FakeIconifyHandler());
        var client = await host.LoginAsync();

        Assert.True((await GetAsync(client, "/api/icons/online/settings")).GetProperty("enabled").GetBoolean());
    }

    [Fact]
    public async Task La_preferencia_y_los_packs_son_de_cada_usuario()
    {
        var handler = new FakeIconifyHandler();
        await using var host = await Start(handler);
        var client = await host.LoginAsync();
        host.Db.Users.Create("ana", "Ana");
        await SaveAsync(client, "mdi", "circle");
        using var off = await client.SendAsync(HttpMethod.Put, "/api/icons/online/settings", ApiClient.Json("""{ "enabled": false }"""));
        Assert.Equal(HttpStatusCode.OK, off.StatusCode);

        using var switched = await client.SendAsync(HttpMethod.Put, "/api/users/active", ApiClient.Json("""{ "id": "ana" }"""));
        Assert.Equal(HttpStatusCode.OK, switched.StatusCode);

        Assert.True((await GetAsync(client, "/api/icons/online/settings")).GetProperty("enabled").GetBoolean());
        Assert.Empty((await GetAsync(client, "/api/iconpacks")).GetProperty("packs").EnumerateArray());
        await SaveAsync(client, "lucide", "dot");
        Assert.Equal(["iconify-mdi"], Directory.EnumerateDirectories(host.Db.Paths.IconPacksDirectory("owner")).Select(d => Path.GetFileName(d)!));
        Assert.Equal(["iconify-lucide"], Directory.EnumerateDirectories(host.Db.Paths.IconPacksDirectory("ana")).Select(d => Path.GetFileName(d)!));
    }

    [Fact]
    public async Task Sin_sesion_los_endpoints_no_responden_ni_salen_a_la_red()
    {
        var handler = new FakeIconifyHandler();
        await using var host = await Start(handler);
        var client = await host.LoginAsync();

        using var response = await client.SendAsync(HttpMethod.Get, "/api/icons/online/collections", session: false);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task Guardar_sin_el_token_csrf_se_rechaza()
    {
        var handler = new FakeIconifyHandler();
        await using var host = await Start(handler);
        var client = await host.LoginAsync();

        using var response = await client.SendAsync(
            HttpMethod.Post, "/api/icons/online/save", ApiClient.Json("""{ "prefix": "mdi", "name": "circle" }"""), csrfToken: null);

        Assert.True((int)response.StatusCode is 401 or 403);
        Assert.Empty(handler.Requests);
    }
}
