using System.Net;
using ReN4.Web.Api;

namespace ReN4.Web.Tests;

public class OnlineIconTests
{
    private const string Session = """{"userId":"owner","displayName":"Yo","csrfToken":"tok123","port":47821,"version":"0.1.0"}""";

    private static (ApiClient Client, FakeHandler Handler) Make()
    {
        var handler = new FakeHandler();
        return (new ApiClient(new HttpClient(handler) { BaseAddress = new Uri("http://127.0.0.1:47821/") }), handler);
    }

    [Fact]
    public void La_miniatura_se_pide_al_host_con_el_color_codificado()
    {
        Assert.Equal(
            "/api/icons/online/preview/material-symbols/arrow-left.png?size=64&color=%23ff0000",
            ApiClient.OnlinePreviewUrl("material-symbols", "arrow-left", "#ff0000"));
        Assert.Equal(
            "/api/icons/online/preview/mdi/a%2Fb.png?size=96&color=%23ffffff",
            ApiClient.OnlinePreviewUrl("mdi", "a/b", "#ffffff", 96));
    }

    [Theory]
    [InlineData("arrow-left", "#FFFFFF", "arrow-left-ffffff.png")]
    [InlineData("home", "#Ff0000", "home-ff0000.png")]
    public void El_nombre_del_archivo_lleva_el_color(string name, string color, string expected) =>
        Assert.Equal(expected, ApiClient.OnlineIconFileName(name, color));

    [Fact]
    public async Task Lee_las_colecciones_con_autor_y_licencia()
    {
        var (api, handler) = Make();
        handler.Json(HttpStatusCode.OK, """
            {"collections":[{"prefix":"mdi","name":"Material","author":{"name":"Autora","url":"https://example.com/a"},
              "license":{"title":"Apache 2.0","spdx":"Apache-2.0","url":"https://example.com/l"},"total":7000}]}
            """);

        var result = await api.GetOnlineCollectionsAsync();

        Assert.True(result.IsOk);
        var mdi = Assert.Single(result.Value!.Collections);
        Assert.Equal("Autora", mdi.Author.Name);
        Assert.Equal("Apache-2.0", mdi.License.Spdx);
        Assert.Equal("https://example.com/l", mdi.License.Url);
        Assert.Equal(7000, mdi.Total);
        Assert.Equal("/api/icons/online/collections", new Uri(handler.Requests[0].Url).AbsolutePath);
    }

    [Fact]
    public async Task La_busqueda_escapa_el_texto_y_filtra_por_coleccion()
    {
        var (api, handler) = Make();
        handler.Json(HttpStatusCode.OK, """{"icons":[{"prefix":"mdi","name":"home"}]}""")
            .Json(HttpStatusCode.OK, """{"icons":[]}""");

        var all = await api.SearchOnlineIconsAsync("casa & jardín", null);
        var one = await api.SearchOnlineIconsAsync("home", "mdi", 30);

        Assert.Equal("home", all.Value!.Icons[0].Name);
        Assert.Equal("/api/icons/online/search?q=casa%20%26%20jard%C3%ADn&limit=120", new Uri(handler.Requests[0].Url).PathAndQuery);
        Assert.Equal("/api/icons/online/search?q=home&limit=30&prefix=mdi", new Uri(handler.Requests[1].Url).PathAndQuery);
        Assert.Empty(one.Value!.Icons);
    }

    [Fact]
    public async Task Guardar_envia_prefijo_nombre_y_color_con_el_token_csrf()
    {
        var (api, handler) = Make();
        handler.Json(HttpStatusCode.OK, Session)
            .Json(HttpStatusCode.OK, """{"packId":"iconify-mdi","path":"icons/home-ffffff.png"}""");

        var result = await api.SaveOnlineIconAsync("mdi", "home", "#ffffff");

        Assert.True(result.IsOk);
        Assert.Equal("iconify-mdi", result.Value!.PackId);
        Assert.Equal("icons/home-ffffff.png", result.Value.Path);
        var request = handler.Requests[1];
        Assert.Equal("POST", request.Method);
        Assert.Equal("/api/icons/online/save", new Uri(request.Url).AbsolutePath);
        Assert.Equal("tok123", request.Headers[ApiClient.CsrfHeader]);
        Assert.Contains("\"prefix\":\"mdi\"", request.Body);
        Assert.Contains("\"color\":\"#ffffff\"", request.Body);
    }

    [Fact]
    public async Task Cambiar_la_preferencia_usa_put_con_el_estado_pedido()
    {
        var (api, handler) = Make();
        handler.Json(HttpStatusCode.OK, Session).Json(HttpStatusCode.OK, """{"enabled":false}""");

        var result = await api.SetOnlineIconsEnabledAsync(false);

        Assert.True(result.IsOk);
        Assert.False(result.Value!.Enabled);
        Assert.Equal("PUT", handler.Requests[1].Method);
        Assert.Equal("""{"enabled":false}""", handler.Requests[1].Body);
    }

    [Fact]
    public async Task Los_errores_del_host_llegan_con_su_mensaje()
    {
        var (api, handler) = Make();
        handler.Json(HttpStatusCode.Forbidden, """{"error":"La búsqueda de iconos en internet está desactivada."}""")
            .Json(HttpStatusCode.BadGateway, """{"error":"No se pudo conectar con Iconify. Revisa tu conexión a internet e inténtalo de nuevo."}""");

        var disabled = await api.GetOnlineCollectionsAsync();
        var offline = await api.SearchOnlineIconsAsync("home", null);

        Assert.Equal(ApiStatus.Forbidden, disabled.Status);
        Assert.Equal("La búsqueda de iconos en internet está desactivada.", disabled.Message);
        Assert.False(offline.IsOk);
        Assert.StartsWith("No se pudo conectar con Iconify", offline.Message);
    }

    [Fact]
    public async Task Lee_la_preferencia_actual()
    {
        var (api, handler) = Make();
        handler.Json(HttpStatusCode.OK, """{"enabled":true}""");

        var result = await api.GetOnlineIconSettingsAsync();

        Assert.True(result.Value!.Enabled);
        Assert.Equal("/api/icons/online/settings", new Uri(handler.Requests[0].Url).AbsolutePath);
    }
}
