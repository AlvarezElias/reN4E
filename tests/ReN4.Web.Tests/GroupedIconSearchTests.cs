using ReN4.Web.Api;
using ReN4.Web.Editing;

namespace ReN4.Web.Tests;

public class GroupedIconSearchTests
{
    private const string Preferred = "&prefixes=material-symbols,tabler,mdi,ph,lucide,mingcute,bi";

    private static (OnlineImageSearch Online, SourcesHandler Host) Make(Action<SourcesHandler>? set = null)
    {
        var host = new SourcesHandler { Found = (term, _) => [$"mdi:{term}", $"lucide:{term}"] };
        set?.Invoke(host);
        var api = new ApiClient(new HttpClient(host) { BaseAddress = new Uri("http://127.0.0.1:1/") });
        return (new OnlineImageSearch(api, new OnlineOptions()), host);
    }

    private static IReadOnlyList<string> Searches(SourcesHandler host) => host.Searches("/api/icons/online");

    private static string[] Titles(OnlineImageSearch online) => [.. online.Iconify.Shown.Select(g => g.Planned.Title ?? "")];

    private static string[] Icons(OnlineImageSearch online) =>
        [.. online.Iconify.Shown.SelectMany(g => g.Icons).Select(i => $"{i.Prefix}:{i.Name}")];

    private static string[] Terms(IEnumerable<string> searches) =>
        [.. searches.Select(s => System.Web.HttpUtility.ParseQueryString(s[s.IndexOf('?')..])["q"]!)];

    [Fact]
    public async Task Un_error_de_tipeo_busca_las_ideas_entendidas_en_las_colecciones_buenas()
    {
        var (online, host) = Make();

        await online.SearchAsync("fast foward", ImageFilter.All);

        var searches = Searches(host);
        Assert.InRange(searches.Count, 3, IconQuery.MaxTerms);
        Assert.Equal(online.Plan!.Groups.SelectMany(g => g.Terms), Terms(searches));
        Assert.All(searches, s => Assert.EndsWith("&limit=64" + Preferred, s));
        Assert.Equal(["Adelantar", "Siguiente", "Flechas dobles"], Titles(online));
        Assert.Contains("q=fast%20foward", Assert.Single(host.Searches("/api/giphy")));
    }

    [Fact]
    public async Task Una_marca_desconocida_es_una_sola_busqueda_con_lo_escrito()
    {
        var (online, host) = Make();

        await online.SearchAsync("Kavorka", ImageFilter.Icons);

        Assert.Equal(["Kavorka"], Terms(Searches(host)));
        Assert.Null(Assert.Single(online.Iconify.Shown).Planned.Title);
        Assert.Null(online.Plan!.Explanation);
    }

    private const string Written = Preferred + ",simple-icons";

    [Fact]
    public async Task Una_correccion_dudosa_cuesta_una_busqueda_mas_y_sin_coincidencias_no_ocupa_lugar()
    {
        var (online, host) = Make(h => h.Found = (term, _) => term == "volumne" ? [] : [$"mdi:{term}"]);

        await online.SearchAsync("volumne", ImageFilter.Icons);

        var searches = Searches(host);
        Assert.InRange(searches.Count, 2, IconQuery.MaxTerms);
        var written = Assert.Single(searches, s => s.EndsWith(Written, StringComparison.Ordinal));
        Assert.Equal(["volumne"], Terms([written]));
        Assert.All(searches, s => Assert.Contains("prefixes=", s));
        Assert.Equal("Volumen", Titles(online)[0]);
        Assert.DoesNotContain("«volumne»", Titles(online));
        Assert.Equal("Entendí «volume» (volumen). Corregí «volumne».", online.Plan!.Explanation);
    }

    [Fact]
    public async Task Si_hay_iconos_con_el_nombre_escrito_van_primero_y_la_correccion_despues()
    {
        var (online, _) = Make(h => h.Found = (term, _) =>
            term == "cuatro" ? ["mdi:cuatro-puertas", "tabler:brand-cuatro"] : [$"mdi:{term}"]);

        await online.SearchAsync("cuatro", ImageFilter.Icons);

        Assert.Equal("«cuatro»", Titles(online)[0]);
        Assert.Equal("tabler:brand-cuatro", Icons(online)[0]);
        Assert.Equal("Cuadrado", Titles(online)[1]);
        Assert.InRange(Titles(online).Length, 2, IconQuery.MaxGroups);
        Assert.Equal("Primero, los iconos de «cuatro». ¿Quisiste decir «square» (cuadrado)?", online.Plan!.Explanation);
    }

    [Fact]
    public async Task Si_lo_escrito_solo_trae_parecidos_quedan_despues_de_la_correccion()
    {
        var (online, _) = Make(h => h.Found = (term, _) => term == "cuatro" ? ["mdi:cuatro-puertas"] : [$"mdi:{term}"]);

        await online.SearchAsync("cuatro", ImageFilter.Icons);

        Assert.Equal("Cuadrado", Titles(online)[0]);
        Assert.Equal("«cuatro»", Titles(online)[^1]);
        Assert.StartsWith("Entendí «square»", online.Plan!.Explanation);
    }

    [Fact]
    public async Task Como_mucho_tres_busquedas_a_la_vez()
    {
        var (online, host) = Make();
        var gates = new[] { "q=fast-forward", "q=player-track-next", "q=skip-next" }.Select(host.Hold).ToList();

        var searching = online.SearchAsync("adelantar", ImageFilter.Icons);

        Assert.Equal(3, Searches(host).Count);
        gates.ForEach(g => g.SetResult());
        await searching;
        Assert.Equal(6, Searches(host).Count);
        Assert.Equal(OnlineImageSearch.ParallelSearches, host.MostAtOnce);
    }

    [Fact]
    public async Task Gana_la_ultima_busqueda_entera_aunque_una_parte_de_la_anterior_llegue_despues()
    {
        var (online, host) = Make();
        var old = host.Hold("q=player-track-next");

        var first = online.SearchAsync("adelantar", ImageFilter.Icons);
        await online.SearchAsync("Kavorka", ImageFilter.Icons);
        old.SetResult();
        await first;

        Assert.Equal("Kavorka", online.Iconify.Term);
        Assert.Equal(["mdi:Kavorka", "lucide:Kavorka"], Icons(online));
        Assert.False(online.Partial);
    }

    [Fact]
    public async Task Si_falla_una_parte_se_muestra_lo_que_llego_y_Reintentar_repite_lo_mismo()
    {
        var (online, host) = Make(h => h.Down.Add("q=fast-forward"));

        await online.SearchAsync("adelantar", ImageFilter.Icons);

        Assert.Equal(OnlineState.Results, online.Iconify.State);
        Assert.True(online.Partial);
        Assert.Contains("mdi:player-track-next", Icons(online));
        Assert.DoesNotContain("mdi:fast-forward", Icons(online));

        host.Down.Clear();
        await online.RetryIconifyAsync();

        Assert.False(online.Partial);
        Assert.Contains("mdi:fast-forward", Icons(online));
        Assert.Equal("Entendí «fast forward» (adelantar).", online.Plan!.Explanation);
    }

    [Fact]
    public async Task Si_falla_todo_la_fuente_queda_caida()
    {
        var (online, host) = Make(h => h.Down.Add("/api/icons/online/search"));

        await online.SearchAsync("adelantar", ImageFilter.Icons);

        Assert.Equal(OnlineState.Failed, online.Iconify.State);
        Assert.Equal("No se pudo consultar.", online.Iconify.Detail);
    }

    [Fact]
    public async Task Un_grupo_sin_nada_en_las_colecciones_buenas_se_busca_en_todas_y_los_otros_no()
    {
        var (online, host) = Make(h => h.Found = (term, prefixes) =>
            term is "fast-forward" or "player-track-next" && prefixes is not null ? [] : [$"ion:{term}"]);

        await online.SearchAsync("adelantar", ImageFilter.Icons);

        var everywhere = Searches(host).Where(s => !s.Contains("prefixes=", StringComparison.Ordinal)).ToList();
        Assert.Equal(["fast-forward"], Terms(everywhere));
        Assert.Contains("ion:fast-forward", Icons(online));
        Assert.Equal("Adelantar", Titles(online)[0]);
    }

    [Fact]
    public async Task Una_idea_sin_iconos_en_ningun_lado_no_ocupa_lugar_y_sin_nada_dice_sin_resultados()
    {
        var (online, host) = Make(h => h.Found = (term, _) => term.Contains("chevron", StringComparison.Ordinal) || term.Contains("double", StringComparison.Ordinal) ? [] : [$"mdi:{term}"]);
        await online.SearchAsync("fast foward", ImageFilter.Icons);
        Assert.Equal(["Adelantar", "Siguiente"], Titles(online));

        host.Found = (_, _) => [];
        await online.SearchAsync("fast foward", ImageFilter.Icons);

        Assert.Equal(OnlineState.Empty, online.Iconify.State);
    }

    [Fact]
    public async Task Buscar_en_todas_las_colecciones_suma_una_busqueda_por_idea_a_lo_que_habia()
    {
        var (online, host) = Make(h => h.Found = (term, prefixes) => prefixes is null ? [$"ion:{term}"] : [$"mdi:{term}"]);
        await online.SearchAsync("adelantar", ImageFilter.Icons);
        var before = Searches(host).Count;
        Assert.False(online.AllCollections);

        await online.SearchAllCollectionsAsync();

        var added = Searches(host).Skip(before).ToList();
        Assert.Equal(["fast-forward", "skip-next", "chevrons-right"], Terms(added));
        Assert.All(added, s => Assert.DoesNotContain("prefixes=", s));
        Assert.True(online.AllCollections);
        Assert.Contains("mdi:player-track-next", Icons(online));
        Assert.Contains("ion:fast-forward", Icons(online));

        await online.SearchAllCollectionsAsync();
        Assert.Equal(before + 3, Searches(host).Count);

        await online.SearchAsync("adelantar", ImageFilter.Icons);
        Assert.False(online.AllCollections);
    }

    [Fact]
    public async Task Buscar_lo_que_escribi_manda_el_texto_sin_interpretar()
    {
        var (online, host) = Make();
        await online.SearchAsync("fast foward", ImageFilter.All);
        var before = Searches(host).Count;

        await online.SearchAsTypedAsync();

        Assert.Equal(["fast foward"], Terms(Searches(host).Skip(before)));
        Assert.Null(Assert.Single(online.Iconify.Shown).Planned.Title);
        Assert.Equal("Busqué lo que escribiste, tal cual.", online.Plan!.Explanation);
        Assert.Single(host.Searches("/api/giphy"));
    }

    [Fact]
    public async Task El_filtro_de_estilo_no_vuelve_a_buscar()
    {
        var (online, host) = Make(h => h.Found = (term, _) => [$"mdi:{term}", $"mdi:{term}-outline", $"tabler:{term}"]);
        await online.SearchAsync("Kavorka", ImageFilter.Icons);
        var sent = host.Requests.Count;
        var group = Assert.Single(online.Iconify.Shown);

        online.SetStyle(IconStyle.Line);
        Assert.Equal(["tabler:Kavorka", "mdi:Kavorka-outline"], group.Matching(online.Options.Style).Select(i => $"{i.Prefix}:{i.Name}"));
        online.SetStyle(IconStyle.Fill);
        Assert.Equal(["mdi:Kavorka"], group.Matching(online.Options.Style).Select(i => $"{i.Prefix}:{i.Name}"));
        online.SetStyle(null);
        Assert.Equal(3, group.Matching(online.Options.Style).Count);

        Assert.Equal(sent, host.Requests.Count);
    }

    [Fact]
    public async Task Un_icono_aparece_solo_en_la_primera_idea_que_lo_trae()
    {
        var (online, _) = Make(h => h.Found = (term, _) => ["mdi:repetido", $"mdi:{term}"]);

        await online.SearchAsync("adelantar", ImageFilter.Icons);

        Assert.Single(Icons(online), "mdi:repetido");
        Assert.Contains("mdi:repetido", online.Iconify.Shown[0].Icons.Select(i => $"{i.Prefix}:{i.Name}"));
    }

    [Fact]
    public async Task Solo_animados_usa_sus_dos_colecciones_sin_ampliar()
    {
        var (online, host) = Make(h => h.Found = (_, _) => []);
        online.Options.Animated = true;

        await online.SearchAsync("cargando", ImageFilter.Icons);
        await online.SearchAllCollectionsAsync();

        Assert.All(Searches(host), s => Assert.EndsWith("&prefixes=svg-spinners,line-md", s));
        Assert.Equal(OnlineState.Empty, online.Iconify.State);
    }

    [Fact]
    public async Task Vaciar_el_campo_no_deja_ampliar_lo_que_ya_no_esta()
    {
        var (online, host) = Make();
        await online.SearchAsync("adelantar", ImageFilter.Icons);
        online.Clear();
        var sent = host.Requests.Count;

        await online.SearchAllCollectionsAsync();

        Assert.Equal(sent, host.Requests.Count);
        Assert.Equal(OnlineState.Idle, online.Iconify.State);
    }
}

public class CompactGridNavigationTests
{
    // Profile with nine cells wide, two ideas and GIPHY with four.
    private static readonly int[] Counts = [3, 12, 5, 6];
    private static readonly int[] Columns = [9, 9, 9, 4];

    [Theory]
    [InlineData(1, 2, "ArrowDown", 1, 11)]
    [InlineData(1, 10, "ArrowDown", 2, 1)]
    [InlineData(1, 11, "ArrowUp", 1, 2)]
    [InlineData(0, 2, "ArrowDown", 1, 2)]
    [InlineData(2, 4, "ArrowDown", 3, 3)]
    [InlineData(3, 1, "ArrowUp", 2, 1)]
    [InlineData(2, 0, "ArrowUp", 1, 9)]
    [InlineData(3, 1, "ArrowDown", 3, 5)]
    public void Las_flechas_siguen_las_columnas_de_cada_seccion(int section, int index, string key, int toSection, int toIndex) =>
        Assert.Equal(new PickerCell(toSection, toIndex), PickerNavigation.Move(Counts, new PickerCell(section, index), key, Columns));
}
