using System.Net;
using System.Text;
using ReN4.Web.Api;
using ReN4.Web.Editing;

namespace ReN4.Web.Tests;

/// <summary>The host as the online sources see it: it answers by address, and a path can be held until the test lets it go.</summary>
internal sealed class SourcesHandler : HttpMessageHandler
{
    private readonly List<(string Path, TaskCompletionSource Gate)> _held = [];

    public bool Iconify { get; set; } = true;
    public bool Giphy { get; set; } = true;
    public HashSet<string> Down { get; } = [];
    public int Icons { get; set; } = 3;
    public int Gifs { get; set; } = 2;
    public List<string> Requests { get; } = [];

    /// <summary>What a search of icons answers, as <c>prefix:name</c>, from its text and its list of collections.</summary>
    public Func<string, string?, string[]>? Found { get; set; }

    /// <summary>Searches of icons answering at the same time, at most.</summary>
    public int MostAtOnce { get; private set; }

    private int _atOnce;

    /// <summary>The searches and previews: what reaches the internet through the host.</summary>
    public IReadOnlyList<string> Outgoing => [.. Requests.Where(r => r.StartsWith("GET ", StringComparison.Ordinal)
        && (r.Contains("/search?", StringComparison.Ordinal) && r.Contains("/api/giphy/", StringComparison.Ordinal)
            || r.Contains("/api/icons/online/", StringComparison.Ordinal) && !r.Contains("/settings", StringComparison.Ordinal)))];

    public IReadOnlyList<string> Searches(string path) => [.. Requests.Where(r => r.Contains(path + "/search?", StringComparison.Ordinal))];

    /// <summary>The next request whose address contains <paramref name="path"/> waits for the returned source.</summary>
    public TaskCompletionSource Hold(string path)
    {
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _held.Add((path, gate));
        return gate;
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var url = request.RequestUri!.PathAndQuery;
        var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken);
        Requests.Add($"{request.Method.Method} {url}");
        var searching = url.StartsWith("/api/icons/online/search", StringComparison.Ordinal);
        if (searching) MostAtOnce = Math.Max(MostAtOnce, ++_atOnce);
        var held = _held.FindIndex(h => url.Contains(h.Path, StringComparison.Ordinal));
        if (held >= 0)
        {
            var gate = _held[held].Gate;
            _held.RemoveAt(held);
            await gate.Task;
        }

        if (searching) _atOnce--;

        if (Down.Any(path => url.Contains(path, StringComparison.Ordinal)))
        {
            return Json(HttpStatusCode.BadGateway, """{"error":"No se pudo consultar."}""");
        }

        if (url == "/api/session") return Json(HttpStatusCode.OK, """{"userId":"owner","displayName":"Yo","csrfToken":"t","port":1,"version":"0"}""");
        if (url == "/api/icons/online/settings")
        {
            if (request.Method == HttpMethod.Put) Iconify = body.Contains("true", StringComparison.Ordinal);
            return Json(HttpStatusCode.OK, $$"""{"enabled":{{(Iconify ? "true" : "false")}}}""");
        }

        if (url == "/api/giphy/settings")
        {
            if (request.Method == HttpMethod.Put) Giphy = !body.Contains("null", StringComparison.Ordinal);
            return Json(HttpStatusCode.OK, $$"""{"enabled":{{(Giphy ? "true" : "false")}}}""");
        }

        if (url.StartsWith("/api/icons/online/search", StringComparison.Ordinal))
        {
            var query = System.Web.HttpUtility.ParseQueryString(request.RequestUri.Query);
            var term = query["q"]!;
            var animated = url.Contains("svg-spinners", StringComparison.Ordinal);
            var found = Found?.Invoke(term, query["prefixes"]) ?? [.. Enumerable.Range(1, Icons).Select(i => $"mdi:{term}-{i}")];
            var icons = found.Select(f => f.Split(':'))
                .Select(f => $$"""{"prefix":"{{f[0]}}","name":"{{f[1]}}","animated":{{(animated ? "true" : "false")}}}""");
            return Json(HttpStatusCode.OK, $$"""{"icons":[{{string.Join(',', icons)}}]}""");
        }

        if (url.StartsWith("/api/icons/online/collections", StringComparison.Ordinal))
        {
            return Json(HttpStatusCode.OK, """{"collections":[{"prefix":"mdi","name":"Material","author":{"name":"Autora"},"license":{"title":"MIT"},"total":1}]}""");
        }

        if (url.StartsWith("/api/giphy/search", StringComparison.Ordinal))
        {
            var items = Enumerable.Range(1, Gifs)
                .Select(i => $$"""{"id":"g{{i}}","preview":"https://media.giphy.com/{{i}}.gif","still":"https://media.giphy.com/{{i}}_s.gif","credit":"@a","title":"t"}""");
            return Json(HttpStatusCode.OK, $$"""{"items":[{{string.Join(',', items)}}]}""");
        }

        return new HttpResponseMessage(HttpStatusCode.NotFound);
    }

    private static HttpResponseMessage Json(HttpStatusCode status, string json) =>
        new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
}

public class OnlineImageSearchTests
{
    private static (OnlineImageSearch Online, SourcesHandler Host, ApiClient Api) Make(Action<SourcesHandler>? set = null)
    {
        var host = new SourcesHandler();
        set?.Invoke(host);
        var api = new ApiClient(new HttpClient(host) { BaseAddress = new Uri("http://127.0.0.1:1/") });
        return (new OnlineImageSearch(api, new OnlineOptions()), host, api);
    }

    private static string[] Names(OnlineImageSearch online) => [.. online.Iconify.Shown.SelectMany(g => g.Icons).Select(i => i.Name)];

    [Fact]
    public async Task Abrir_escribir_y_cambiar_de_filtro_no_preguntan_nada_a_internet()
    {
        var (online, host, api) = Make();
        var packs = new PackSearch(api, TimeSpan.Zero);

        await online.LoadSettingsAsync();
        await packs.TypeAsync("zorzal");
        await packs.SetFilterAsync(ImageFilter.Gifs);
        await packs.SetFilterAsync(ImageFilter.All);
        online.SetColor("#ff0000");
        await online.SetAnimatedAsync(true);

        Assert.Empty(host.Outgoing);
        Assert.Equal(OnlineState.Idle, online.Iconify.State);
        Assert.Equal(OnlineState.Idle, online.Giphy.State);
    }

    [Fact]
    public async Task Conectar_GIPHY_o_activar_Iconify_no_busca()
    {
        var (online, host, _) = Make(h => (h.Giphy, h.Iconify) = (false, false));
        await online.SearchAsync("zorzal", ImageFilter.All);
        Assert.Equal(OnlineState.Off, online.Giphy.State);
        Assert.Equal(OnlineState.Off, online.Iconify.State);

        Assert.Null(await online.ConfigureGiphyAsync("clave-inventada"));
        Assert.Null(await online.SetIconifyAsync(true));

        Assert.Empty(host.Outgoing);
        Assert.True(online.GiphyConnected);
        Assert.True(online.IconifyEnabled);
        Assert.Equal(OnlineState.Idle, online.Giphy.State);
        Assert.Equal(OnlineState.Idle, online.Iconify.State);
    }

    [Theory]
    [InlineData(ImageFilter.All, 1, 1)]
    [InlineData(ImageFilter.Icons, 1, 0)]
    [InlineData(ImageFilter.Gifs, 0, 1)]
    public async Task El_filtro_decide_que_fuentes_se_consultan(ImageFilter filter, int iconify, int giphy)
    {
        var (online, host, _) = Make();

        await online.SearchAsync("zorzal", filter);

        Assert.Equal(iconify, host.Searches("/api/icons/online").Count);
        Assert.Equal(giphy, host.Searches("/api/giphy").Count);
    }

    [Fact]
    public async Task Iconify_recibe_la_traduccion_y_GIPHY_lo_escrito()
    {
        var (online, host, _) = Make();

        await online.SearchAsync("  música ", ImageFilter.All);

        Assert.Contains("q=music&", host.Searches("/api/icons/online")[0]);
        Assert.EndsWith("q=m%C3%BAsica", Assert.Single(host.Searches("/api/giphy")));
        Assert.Equal("music", online.Iconify.Term);
        Assert.Equal("música", online.Giphy.Term);
    }

    [Fact]
    public async Task Cada_fuente_llega_a_su_ritmo_y_reserva_su_lugar_desde_que_sale()
    {
        var (online, host, _) = Make();
        var gifs = host.Hold("/api/giphy/search");

        var searching = online.SearchAsync("gato", ImageFilter.All);

        Assert.Equal(OnlineState.Results, online.Iconify.State);
        Assert.Equal(OnlineState.Searching, online.Giphy.State);
        Assert.True(online.Giphy.Sent);
        gifs.SetResult();
        await searching;
        Assert.Equal(OnlineState.Results, online.Giphy.State);
    }

    [Fact]
    public async Task En_cada_fuente_gana_lo_ultimo_aunque_lo_anterior_llegue_despues()
    {
        var (online, host, _) = Make();
        var old = host.Hold("q=tordo");

        var first = online.SearchAsync("tordo", ImageFilter.Icons);
        await online.SearchAsync("colibri", ImageFilter.Icons);
        old.SetResult();
        await first;

        Assert.Equal(["colibri-1", "colibri-2", "colibri-3"], Names(online));
        Assert.Equal("colibri", online.Iconify.Term);
    }

    [Fact]
    public async Task Con_GIPHY_caido_quedan_los_iconos_y_Reintentar_reenvia_el_mismo_texto()
    {
        var (online, host, _) = Make(h => h.Down.Add("/api/giphy/search"));

        await online.SearchAsync("zorzal", ImageFilter.All);
        Assert.Equal(OnlineState.Failed, online.Giphy.State);
        Assert.Equal("No se pudo consultar.", online.Giphy.Detail);
        Assert.Equal(OnlineState.Results, online.Iconify.State);

        host.Down.Clear();
        await online.RetryGiphyAsync();

        Assert.Equal(OnlineState.Results, online.Giphy.State);
        Assert.Equal(2, host.Searches("/api/giphy").Count);
        Assert.Single(host.Searches("/api/icons/online"));
    }

    [Fact]
    public async Task Sin_clave_o_desactivada_no_se_envia_el_texto()
    {
        var (online, host, _) = Make(h => (h.Giphy, h.Iconify) = (false, false));

        await online.SearchAsync("zorzal", ImageFilter.All);

        Assert.Empty(host.Outgoing);
        Assert.Equal(OnlineState.Off, online.Iconify.State);
        Assert.Equal(OnlineState.Off, online.Giphy.State);
        Assert.False(online.Giphy.Sent);
    }

    [Fact]
    public async Task Un_texto_largo_no_va_a_la_fuente_que_no_lo_admite()
    {
        var (online, host, _) = Make();

        await online.SearchAsync(new string('a', 51), ImageFilter.All);
        Assert.Equal(OnlineState.TooLong, online.Giphy.State);
        Assert.Empty(host.Searches("/api/giphy"));
        Assert.Equal(OnlineState.Results, online.Iconify.State);

        await online.SearchAsync(new string('a', 101), ImageFilter.Icons);
        Assert.Equal(OnlineState.TooLong, online.Iconify.State);
        Assert.Single(host.Searches("/api/icons/online"));
    }

    [Theory]
    [InlineData("zorzal", ImageFilter.All, true, true, "Escribir busca en tu Mac. El botón envía el texto a Iconify y GIPHY.")]
    [InlineData("zorzal", ImageFilter.Icons, true, true, "Escribir busca en tu Mac. El botón envía el texto a Iconify.")]
    [InlineData("zorzal", ImageFilter.Gifs, true, true, "Escribir busca en tu Mac. El botón envía el texto a GIPHY.")]
    [InlineData("zorzal", ImageFilter.All, false, true, "Escribir busca en tu Mac. El botón envía el texto a GIPHY.")]
    [InlineData("zorzal", ImageFilter.All, true, false, "Escribir busca en tu Mac. El botón envía el texto a Iconify.")]
    [InlineData("zorzal", ImageFilter.Gifs, true, false, "Escribir busca en tu Mac. El botón no envía el texto a internet.")]
    [InlineData("un texto muy largo que pasa de los cincuenta caracteres", ImageFilter.All, true, true,
        "Escribir busca en tu Mac. El botón envía el texto a Iconify. GIPHY acepta hasta 50 caracteres. Acortá el texto para incluirlo.")]
    public async Task El_aviso_nombra_solo_a_quien_va_a_recibir_el_texto(string query, ImageFilter filter, bool iconify, bool giphy, string expected)
    {
        var (online, host, _) = Make(h => (h.Iconify, h.Giphy) = (iconify, giphy));
        Assert.Equal("Escribir busca en tu Mac.", online.Notice(query, filter));

        await online.LoadSettingsAsync();

        Assert.Equal(expected, online.Notice(query, filter));
        Assert.Empty(host.Outgoing);
    }

    [Fact]
    public async Task Solo_animados_reenvia_a_Iconify_el_ultimo_texto_enviado()
    {
        var (online, host, _) = Make();
        await online.SearchAsync("casa", ImageFilter.All);

        await online.SetAnimatedAsync(true);

        var animated = host.Searches("/api/icons/online").Where(s => s.Contains("svg-spinners", StringComparison.Ordinal)).ToList();
        Assert.Contains("q=home&limit=64&prefixes=svg-spinners,line-md", animated[0]);
        Assert.Single(host.Searches("/api/giphy"));
        Assert.All(online.Iconify.Shown.SelectMany(g => g.Icons), i => Assert.True(i.Animated));
    }

    [Fact]
    public async Task Cambiar_el_color_no_vuelve_a_buscar_y_se_recuerda()
    {
        var host = new SourcesHandler();
        var api = new ApiClient(new HttpClient(host) { BaseAddress = new Uri("http://127.0.0.1:1/") });
        var options = new OnlineOptions();
        var online = new OnlineImageSearch(api, options);
        await online.SearchAsync("zorzal", ImageFilter.Icons);
        var sent = host.Outgoing.Count;

        online.SetColor("#FF0000");

        Assert.Equal(sent, host.Outgoing.Count);
        online.Dispose();
        Assert.Equal("#ff0000", new OnlineImageSearch(api, options).Options.Color);
    }

    [Fact]
    public async Task Se_muestran_dos_filas_y_Ver_mas_usa_lo_ya_recibido()
    {
        var (online, host, _) = Make(h => h.Icons = 19);
        await online.SearchAsync("zorzal", ImageFilter.Icons);
        var sent = host.Requests.Count;

        var group = Assert.Single(online.Iconify.Shown);
        Assert.Equal(8, group.Visible(null, 4).Count);
        online.More(group);
        Assert.Equal(16, group.Visible(null, 4).Count);
        online.More(group);
        Assert.Equal(19, group.Visible(null, 4).Count);
        Assert.Equal(18, group.Visible(null, 3).Count);
        Assert.Equal(sent, host.Requests.Count);
    }

    [Fact]
    public async Task La_licencia_de_la_coleccion_se_pide_solo_despues_de_tener_resultados()
    {
        var (online, host, _) = Make(h => h.Icons = 0);
        await online.SearchAsync("nada", ImageFilter.Icons);
        Assert.Equal(OnlineState.Empty, online.Iconify.State);
        Assert.DoesNotContain(host.Requests, r => r.Contains("collections", StringComparison.Ordinal));

        host.Icons = 1;
        await online.SearchAsync("algo", ImageFilter.Icons);

        Assert.Equal("Material", Assert.Single(online.Collections).Name);
    }

    [Fact]
    public async Task Vaciar_el_campo_quita_los_resultados_y_descarta_los_que_vienen()
    {
        var (online, host, _) = Make();
        var gifs = host.Hold("/api/giphy/search");
        var searching = online.SearchAsync("gato", ImageFilter.All);

        online.Clear();
        gifs.SetResult();
        await searching;

        Assert.Equal(OnlineState.Idle, online.Iconify.State);
        Assert.Equal(OnlineState.Idle, online.Giphy.State);
        Assert.Empty(online.Giphy.Shown);
    }

    [Fact]
    public async Task Cerrar_el_selector_mientras_lee_las_preferencias_no_busca()
    {
        var (online, host, _) = Make();
        var settings = host.Hold("/api/giphy/settings");
        var searching = online.SearchAsync("gato", ImageFilter.All);

        online.Dispose();
        settings.SetResult();
        await searching;

        Assert.Empty(host.Outgoing);
    }

    [Fact]
    public async Task Buscar_solo_en_una_fuente_conserva_lo_que_tenia_la_otra()
    {
        var (online, _, _) = Make();
        await online.SearchAsync("zorzal", ImageFilter.All);

        await online.SearchAsync("tucan", ImageFilter.Icons);

        Assert.Equal("tucan", online.Iconify.Term);
        Assert.Equal("zorzal", online.Giphy.Term);
        Assert.Equal(2, online.Giphy.Shown.Count);
    }

    [Fact]
    public async Task Desactivar_o_borrar_la_clave_quita_sus_resultados()
    {
        var (online, _, _) = Make();
        await online.SearchAsync("zorzal", ImageFilter.All);

        await online.SetIconifyAsync(false);
        await online.ConfigureGiphyAsync(null);

        Assert.Equal(OnlineState.Idle, online.Iconify.State);
        Assert.Equal(OnlineState.Idle, online.Giphy.State);
        Assert.False(online.IconifyEnabled);
        Assert.False(online.GiphyConnected);
    }

    [Fact]
    public async Task Si_no_se_puede_activar_dice_por_que_y_sigue_desactivada()
    {
        var (online, host, _) = Make(h => h.Iconify = false);
        await online.SearchAsync("zorzal", ImageFilter.Icons);
        host.Down.Add("/api/icons/online/settings");

        var error = await online.SetIconifyAsync(true);

        Assert.Equal("No se pudo consultar.", error);
        Assert.Equal(error, online.IconifyError);
        Assert.False(online.IconifyEnabled);
        Assert.Equal(OnlineState.Off, online.Iconify.State);

        host.Down.Clear();
        Assert.Null(await online.SetIconifyAsync(true));
        Assert.Null(online.IconifyError);
    }

    [Fact]
    public async Task Sin_poder_leer_la_preferencia_no_envia_y_Reintentar_la_vuelve_a_pedir()
    {
        var (online, host, _) = Make(h => h.Down.Add("/api/giphy/settings"));
        await online.SearchAsync("zorzal", ImageFilter.Gifs);
        Assert.Equal(OnlineState.Failed, online.Giphy.State);
        Assert.Empty(host.Outgoing);

        host.Down.Clear();
        await online.RetryGiphyAsync();

        Assert.Equal(OnlineState.Results, online.Giphy.State);
    }

    [Fact]
    public void Solo_un_icono_animado_tiene_miniatura_quieta_aparte()
    {
        Assert.Equal(
            "/api/icons/online/preview/line-md/home.webp?size=64&color=%23ffffff&still=true",
            ApiClient.OnlinePreviewUrl("line-md", "home", "#ffffff", animated: true, still: true));
        Assert.Equal(
            "/api/icons/online/preview/mdi/home.png?size=64&color=%23ffffff",
            ApiClient.OnlinePreviewUrl("mdi", "home", "#ffffff", still: true));
    }
}
