using System.Net;
using System.Text;
using ReN4.Web.Api;
using ReN4.Web.Editing;

namespace ReN4.Web.Tests;

public class IconPackTests
{
    private const string Session = """{"userId":"owner","displayName":"Yo","csrfToken":"tok123","port":47821,"version":"0.1.0"}""";

    private static (ApiClient Client, FakeHandler Handler) Make()
    {
        var handler = new FakeHandler();
        return (new ApiClient(new HttpClient(handler) { BaseAddress = new Uri("http://127.0.0.1:47821/") }), handler);
    }

    [Fact]
    public async Task Lee_la_lista_de_packs_y_sus_problemas()
    {
        var (api, handler) = Make();
        handler.Json(HttpStatusCode.OK, """
            {"packs":[{"id":"animales","name":"Animales","author":"Autora","version":"1.2","url":"https://example.com","iconCount":3,"iconUrl":"/api/iconpacks/animales/files/icon.png","hasLicense":true}],
             "problems":[{"id":"roto","message":"Falta manifest.json."}]}
            """);

        var result = await api.GetIconPacksAsync();

        Assert.True(result.IsOk);
        var pack = Assert.Single(result.Value!.Packs);
        Assert.Equal("Animales", pack.Name);
        Assert.Equal(3, pack.IconCount);
        Assert.True(pack.HasLicense);
        Assert.Equal("roto", Assert.Single(result.Value.Problems).Id);
        Assert.Equal("GET /api/iconpacks", $"{handler.Requests[0].Method} {new Uri(handler.Requests[0].Url).PathAndQuery}");
    }

    [Fact]
    public async Task Busca_en_todos_los_packs_escapando_y_paginando()
    {
        var (api, handler) = Make();
        handler.Json(HttpStatusCode.OK, """{"total":25,"offset":24,"items":[{"packId":"mio","packName":"Mío","path":"icons/gato.gif","name":"Gato","animated":true}]}""");

        var result = await api.SearchImagesAsync("cámara & foto", "camera & photo", ImageFilter.Gifs, "mi pack", 24, 24);

        Assert.True(result.IsOk);
        Assert.Equal(25, result.Value!.Total);
        var image = Assert.Single(result.Value.Items);
        Assert.Equal(("mio", "Mío", "Gato", true), (image.PackId, image.PackName, image.Name, image.Animated));
        Assert.Equal(
            "/api/iconpacks/search?q=c%C3%A1mara%20%26%20foto&alt=camera%20%26%20photo&type=gifs&pack=mi%20pack&offset=24&limit=24",
            new Uri(handler.Requests[0].Url).PathAndQuery);
    }

    [Fact]
    public void La_direccion_de_una_imagen_escapa_cada_segmento()
    {
        Assert.Equal("/api/iconpacks/animales/files/icons/gato%20negro.png", ApiClient.IconFileUrl("animales", "icons/gato negro.png"));
        Assert.Equal("/api/iconpacks/a%2Fb/files/icons/x.png", ApiClient.IconFileUrl("a/b", "icons/x.png"));
        Assert.Equal("/api/iconpacks/animales/license", ApiClient.IconPackLicenseUrl("animales"));
        Assert.Equal("/api/iconpacks/animales/files/icons/x.gif?still=true", ApiClient.IconStillUrl("animales", "icons/x.gif"));
    }

    [Fact]
    public async Task Importar_envia_la_ruta_con_el_token_csrf()
    {
        var (api, handler) = Make();
        handler.Json(HttpStatusCode.OK, Session)
            .Json(HttpStatusCode.OK, """{"success":true,"imported":[{"id":"a","name":"A","icons":2}],"omitted":[{"pack":"b.sdIconPack","reason":"Falta manifest.json."}],"summary":"Se importaron 1 pack con 2 iconos."}""");

        var result = await api.ImportIconPacksAsync(ApiClient.StreamDockIconsFolder);

        Assert.True(result.IsOk);
        Assert.True(result.Value!.Success);
        Assert.Equal("Falta manifest.json.", result.Value.Omitted[0].Reason);
        var request = handler.Requests[1];
        Assert.Equal("POST", request.Method);
        Assert.Equal("/api/iconpacks/import", new Uri(request.Url).AbsolutePath);
        Assert.Equal("tok123", request.Headers[ApiClient.CsrfHeader]);
        Assert.Contains("HotSpot/StreamDock/icons", request.Body);
    }

    [Fact]
    public async Task Un_error_al_importar_llega_con_el_mensaje_del_host()
    {
        var (api, handler) = Make();
        handler.Json(HttpStatusCode.OK, Session).Json(HttpStatusCode.NotFound, """{"error":"No existe esa carpeta."}""");

        var result = await api.ImportIconPacksAsync("/no/existe");

        Assert.Equal(ApiStatus.NotFound, result.Status);
        Assert.Equal("No existe esa carpeta.", result.Message);
    }

    [Fact]
    public async Task Descarga_los_bytes_de_un_icono()
    {
        var (api, handler) = Make();
        byte[] png = [0x89, 0x50, 0x4E, 0x47];
        handler.Enqueue(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(png) });

        var result = await api.DownloadIconAsync("animales", "icons/gato.png");

        Assert.True(result.IsOk);
        Assert.Equal(png, result.Value);
        Assert.Equal("GET", handler.Requests[0].Method);
        Assert.False(handler.Requests[0].Headers.ContainsKey(ApiClient.CsrfHeader));
    }

    [Fact]
    public async Task Un_icono_que_no_existe_da_not_found_y_una_sesion_perdida_avisa()
    {
        var (api, handler) = Make();
        var lost = 0;
        api.SessionLost += () => lost++;
        handler.Json(HttpStatusCode.NotFound, """{"error":"No existe esa imagen en el pack."}""")
            .Status(HttpStatusCode.Unauthorized);

        var missing = await api.DownloadIconAsync("a", "icons/x.png");
        var unauthorized = await api.DownloadIconAsync("a", "icons/x.png");

        Assert.Equal(ApiStatus.NotFound, missing.Status);
        Assert.Equal(ApiStatus.Unauthorized, unauthorized.Status);
        Assert.Equal(1, lost);
    }

    [Fact]
    public async Task Eliminar_un_pack_usa_delete_y_espera_sin_contenido()
    {
        var (api, handler) = Make();
        handler.Json(HttpStatusCode.OK, Session).Status(HttpStatusCode.NoContent);

        var result = await api.DeleteIconPackAsync("animales");

        Assert.True(result.IsOk);
        Assert.Equal("DELETE", handler.Requests[1].Method);
        Assert.Equal("/api/iconpacks/animales", new Uri(handler.Requests[1].Url).AbsolutePath);
    }

    [Fact]
    public async Task Un_icono_elegido_se_guarda_con_la_api_de_assets_del_perfil_con_nombre_estable()
    {
        byte[] png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3];
        var path = IconNaming.PathFor("Gato Negro.png", png);
        var again = IconNaming.PathFor("Gato Negro.png", png);

        Assert.Matches("^assets/gato-negro-[0-9a-f]{8}\\.png$", path);
        Assert.Equal(path, again);

        var (api, handler) = Make();
        handler.Json(HttpStatusCode.OK, Session).Status(HttpStatusCode.NoContent);
        var upload = await api.UploadAssetAsync("demo", path!, png);

        Assert.True(upload.IsOk);
        Assert.Equal("PUT", handler.Requests[1].Method);
        Assert.StartsWith("/api/profiles/demo/assets/assets/gato-negro-", new Uri(handler.Requests[1].Url).AbsolutePath);
    }

    [Theory]
    [InlineData(0, "ArrowRight", 1)]
    [InlineData(1, "ArrowLeft", 0)]
    [InlineData(0, "ArrowLeft", 0)]
    [InlineData(2, "ArrowDown", 8)]
    [InlineData(8, "ArrowUp", 2)]
    [InlineData(2, "ArrowUp", 0)]
    [InlineData(9, "ArrowRight", 9)]
    [InlineData(5, "ArrowDown", 9)]
    [InlineData(9, "ArrowDown", 9)]
    [InlineData(4, "Home", 0)]
    [InlineData(4, "End", 9)]
    public void Las_flechas_mueven_el_foco_dentro_de_la_rejilla(int current, string key, int expected)
    {
        Assert.Equal(expected, IconGridNavigation.Move(current, key, columns: 6, count: 10));
    }

    [Theory]
    [InlineData("Enter")]
    [InlineData("Tab")]
    [InlineData("a")]
    public void Otras_teclas_no_mueven_el_foco(string key)
    {
        Assert.Null(IconGridNavigation.Move(3, key, 6, 10));
    }

    [Fact]
    public void Una_rejilla_vacia_no_se_mueve()
    {
        Assert.Null(IconGridNavigation.Move(0, "ArrowRight", 6, 0));
    }

    [Fact]
    public void La_ruta_de_StreamDock_esta_prellenada()
    {
        Assert.Equal("~/Library/Application Support/HotSpot/StreamDock/icons", ApiClient.StreamDockIconsFolder);
    }
}
