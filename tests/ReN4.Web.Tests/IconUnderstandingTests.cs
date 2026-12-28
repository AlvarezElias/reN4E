using ReN4.Web.Editing;

namespace ReN4.Web.Tests;

public class IconUnderstandingTests
{
    private static string?[] Titles(string query) => [.. IconQuery.Understand(query).Groups.Select(g => g.Title)];

    [Fact]
    public void Una_letra_que_falta_se_corrige_y_se_avisa()
    {
        var plan = IconQuery.Understand("fast foward");

        Assert.Equal("fast-forward", plan.Term);
        Assert.Equal(["Adelantar", "Siguiente", "Flechas dobles"], plan.Groups.Select(g => g.Title));
        Assert.Equal(["▸▸", "▸|", "»"], plan.Groups.Select(g => g.Symbol));
        Assert.Equal("Entendí «fast forward» (adelantar). Corregí «foward».", plan.Explanation);
    }

    [Fact]
    public void Adelantar_muestra_primero_adelantar_y_despues_siguiente()
    {
        var plan = IconQuery.Understand("Adelantar");

        Assert.Equal("fast-forward", plan.Term);
        Assert.Equal(["Adelantar", "Siguiente"], plan.Groups.Take(2).Select(g => g.Title));
        Assert.Contains("skip-next", plan.Groups[1].Terms);
        Assert.Equal("Entendí «fast forward» (adelantar).", plan.Explanation);
    }

    [Theory]
    [InlineData("next")]
    [InlineData("siguiente")]
    [InlineData("Siguiente canción")]
    public void Siguiente_muestra_primero_saltar_y_despues_adelantar(string query)
    {
        var plan = IconQuery.Understand(query);

        Assert.Equal("skip-next", plan.Term);
        Assert.Equal(["Siguiente", "Adelantar"], plan.Groups.Take(2).Select(g => g.Title));
        Assert.Contains("skip-forward", plan.Groups[0].Terms);
        Assert.Contains("fast-forward", plan.Groups[1].Terms);
    }

    [Theory]
    [InlineData("bajar volumen", "volume-down", "Bajar volumen")]
    [InlineData("Bajar el volumen", "volume-down", "Bajar volumen")]
    [InlineData("silenciar microfono", "microphone-off", "Micrófono apagado")]
    [InlineData("SILENCIAR MICRÓFONO", "microphone-off", "Micrófono apagado")]
    [InlineData("silenciar el micrófono", "microphone-off", "Micrófono apagado")]
    [InlineData("pantalla completa", "fullscreen", "Pantalla completa")]
    [InlineData("icono de carpeta", "folder", "Carpeta")]
    [InlineData("carpetas", "folder", "Carpeta")]
    [InlineData("pantalla-completa", "fullscreen", "Pantalla completa")]
    public void Las_frases_se_entienden_con_o_sin_tildes_y_mayusculas(string query, string term, string title)
    {
        var plan = IconQuery.Understand(query);

        Assert.Equal(term, plan.Term);
        Assert.Equal(title, plan.Groups[0].Title);
    }

    [Theory]
    [InlineData("volumne", "Volumen")]
    [InlineData("micorfono", "Micrófono")]
    [InlineData("carpetta", "Carpeta")]
    [InlineData("termimal", "Terminal")]
    [InlineData("bajar volmen", "Bajar volumen")]
    [InlineData("pantala completa", "Pantalla completa")]
    public void Se_corrige_una_letra_cambiada_de_mas_de_menos_o_invertida(string query, string title)
    {
        var plan = IconQuery.Understand(query);

        Assert.Equal(title, plan.Groups[0].Title);
        Assert.Single(plan.Corrected);
        Assert.True(plan.Interpreted);
    }

    [Theory]
    [InlineData("Kavorka")]
    [InlineData("Zyxel Cloudio")]
    [InlineData("Spotify")]
    [InlineData("teams")]
    [InlineData("home automation")]
    [InlineData("xq")]
    public void Lo_que_no_conoce_ni_se_parece_se_busca_tal_cual(string query)
    {
        var plan = IconQuery.Understand($"  {query} ");

        var group = Assert.Single(plan.Groups);
        Assert.Null(group.Title);
        Assert.Equal([query], group.Terms);
        Assert.Null(plan.Explanation);
        Assert.False(plan.Interpreted);
    }

    [Fact]
    public void Una_palabra_corta_no_se_adivina()
    {
        Assert.Equal("caza", IconQuery.Translate("caza"));
        Assert.Equal("luk", IconQuery.Translate("luk"));
    }

    [Fact]
    public void Ninguna_palabra_conocida_se_corrige()
    {
        var words = IconDictionary.Ideas.SelectMany(i => i.Words.Append(i.Title).Concat(i.Names))
            .Concat(IconDictionary.OtherWords).SelectMany(SearchText.Words).Distinct();

        var corrected = words.Where(word => IconQuery.Understand(word).Corrected.Count > 0).ToList();

        Assert.Empty(corrected);
    }

    [Theory]
    [InlineData("mouse")]
    [InlineData("house")]
    [InlineData("slack")]
    [InlineData("precio")]
    [InlineData("clear")]
    [InlineData("black")]
    public void Dos_palabras_parecidas_y_conocidas_no_se_confunden(string word) =>
        Assert.Empty(IconQuery.Understand(word).Corrected);

    [Theory]
    [InlineData("micrófono", "microphone")]
    [InlineData("microfono", "microphone")]
    [InlineData("micro", "microphone")]
    [InlineData("silencio", "mute")]
    [InlineData("silenciar", "mute")]
    [InlineData("brillo", "brightness")]
    [InlineData("volumen", "volume")]
    [InlineData("sonido", "volume")]
    [InlineData("anillo", "ring")]
    [InlineData("aro", "ring")]
    [InlineData("cargando", "loading")]
    [InlineData("carga", "loading")]
    [InlineData("pantalla", "monitor")]
    [InlineData("monitor", "monitor")]
    [InlineData("cámara", "camera")]
    [InlineData("camara", "camera")]
    [InlineData("música", "music")]
    [InlineData("musica", "music")]
    [InlineData("auriculares", "headphones")]
    [InlineData("altavoz", "speaker")]
    [InlineData("parlante", "speaker")]
    [InlineData("casa", "home")]
    [InlineData("inicio", "home")]
    [InlineData("ajustes", "settings")]
    [InlineData("configuración", "settings")]
    [InlineData("configuracion", "settings")]
    [InlineData("carpeta", "folder")]
    [InlineData("correo", "mail")]
    [InlineData("teclado", "keyboard")]
    [InlineData("reproducir", "play")]
    [InlineData("pausa", "pause")]
    [InlineData("siguiente", "skip-next")]
    [InlineData("anterior", "skip-previous")]
    [InlineData("apagar", "power")]
    [InlineData("reloj", "clock")]
    [InlineData("teléfono", "phone")]
    [InlineData("telefono", "phone")]
    public void Las_palabras_de_antes_siguen_dando_el_mismo_termino_primero(string query, string term) =>
        Assert.Equal(term, IconQuery.Translate(query));

    [Fact]
    public void Ningun_termino_se_repite_entre_los_grupos_y_no_hay_mas_de_tres_grupos_ni_seis_nombres()
    {
        foreach (var idea in IconDictionary.Ideas)
        {
            var plan = IconQuery.Understand(idea.Title);
            var terms = plan.Groups.SelectMany(g => g.Terms).ToList();

            Assert.InRange(plan.Groups.Count, 1, IconQuery.MaxGroups);
            Assert.InRange(terms.Count, 1, IconQuery.MaxTerms);
            Assert.Equal(terms.Count, terms.Distinct().Count());
            Assert.All(plan.Groups, g => Assert.NotEmpty(g.Terms));
        }
    }

    [Fact]
    public void El_diccionario_tiene_al_menos_150_ideas_bien_formadas()
    {
        var ideas = IconDictionary.Ideas;
        var ids = ideas.Select(i => i.Id).ToHashSet();

        Assert.True(ideas.Count >= 150, $"Hay {ideas.Count} ideas.");
        Assert.Equal(ideas.Count, ids.Count);
        Assert.Equal(ideas.Count, ideas.Select(i => i.Title).Distinct().Count());
        Assert.All(ideas, idea =>
        {
            Assert.NotEmpty(idea.Words);
            Assert.NotEmpty(idea.Names);
            Assert.All(idea.Names, name => Assert.Matches("^[a-z0-9]+(-[a-z0-9]+)*$", name));
            Assert.All(idea.Related, related => Assert.True(ids.Contains(related) && related != idea.Id, $"{idea.Id}: {related}"));
        });
    }

    [Fact]
    public void Una_misma_frase_no_pide_dos_ideas()
    {
        var repeated = IconDictionary.Ideas
            .SelectMany(idea => idea.Words.Append(idea.Title).Select(SearchText.Normalize).Distinct().Select(text => (text, idea.Id)))
            .GroupBy(p => p.text)
            .Where(g => g.Count() > 1)
            .Select(g => $"{g.Key}: {string.Join(", ", g.Select(p => p.Id))}")
            .ToList();

        Assert.Empty(repeated);
    }

    [Fact]
    public void Cada_palabra_del_diccionario_pide_su_idea()
    {
        Assert.All(IconDictionary.Ideas, idea =>
            Assert.All(idea.Words, word => Assert.Equal(idea.Title, IconQuery.Understand(word).Groups[0].Title)));
    }

    [Fact]
    public void Una_correccion_que_no_lleva_a_una_idea_no_cambia_lo_escrito()
    {
        var plan = IconQuery.Understand("keyboad kavorka");

        Assert.Equal(["keyboad kavorka"], Assert.Single(plan.Groups).Terms);
        Assert.Empty(plan.Corrected);
        Assert.Null(plan.Explanation);
    }

    // Real words and names, none of them taken from the dictionary, one typo away from something in it.
    [Theory]
    [InlineData("guitar drone shark shape tiger glove quiet watch truck snake castle laser vimeo ollama honda logic tesla viber framer react mario")]
    [InlineData("alive alter apply arise aware bench blame blank block bloom bound brake breed bring broad brush cargo carry cause charm chase cheek chose clash")]
    [InlineData("clean climb clone coast cover crack crane crash cream crush debut drain drama drawn dread drown elect entry exist faint feast flank flesh flock")]
    [InlineData("flood flush found frost fully funny grade grain grand grape grave grind groom gross guild hound joint leave liver loser lover loyal march metal")]
    [InlineData("month mound noble olive peace pedal polar porch pound prone punch purse quilt quite ranch rapid ratio relay repay saint sandy scare scent score")]
    [InlineData("shade shake shall share sharp shave sheep shelf shoot shore short shout shown skill slate sleek smell snack solar spare stage stain stale stall")]
    [InlineData("stand stare stark state steak steal steep stick stock stove stuck sugar swamp sweep swell tasty thigh three tough trace trait tread trick unite")]
    [InlineData("huevo volar techo calor poner trafico tunel tabla abajo aguja ahora andar anual araña arroz autor avena barro blando breve cabra calle calma")]
    [InlineData("capaz causa cerca cerro ciego cisne clara clavo cobre cocer coger conde costa creer cuanto cueva")]
    [InlineData("arc asana dell epic gitea hubspot kafka kotlin nokia nvidia opera roblox roku stripe supabase venmo vercel weibo wix xiaomi yarn zelle zorin cisco flipboard pocket tinder xsplit yammer")]
    public void Palabras_y_marcas_ajenas_al_diccionario_no_se_corrigen(string words)
    {
        var corrected = words.Split(' ')
            .Select(word => (word, plan: IconQuery.Understand(word)))
            .Where(x => x.plan.Corrected.Count > 0)
            .Select(x => $"{x.word} -> {x.plan.Term}")
            .ToList();

        Assert.Empty(corrected);
    }

    // Some real words still look like a typo of another: then what was written is searched as well.
    [Theory]
    [InlineData("volumne")]
    [InlineData("grill")]
    [InlineData("widow")]
    [InlineData("camino")]
    [InlineData("cuatro")]
    [InlineData("columna")]
    public void Una_correccion_de_una_sola_palabra_busca_tambien_lo_escrito(string word)
    {
        var plan = IconQuery.Understand($"icono {word}");

        Assert.Single(plan.Corrected);
        Assert.Equal([word], plan.Written!.Terms);
        Assert.InRange(plan.Groups.Count, 1, IconQuery.MaxGroups - 1);
        Assert.InRange(plan.Groups.Sum(g => g.Terms.Count), 1, IconQuery.MaxTerms - 1);
    }

    [Theory]
    [InlineData("fast foward")]
    [InlineData("bajar volmen")]
    [InlineData("pantala compelta")]
    [InlineData("adelantar")]
    [InlineData("Kavorka")]
    public void Sin_duda_no_se_busca_nada_mas(string query) => Assert.Null(IconQuery.Understand(query).Written);

    [Fact]
    public void Lo_pedido_tal_cual_no_se_interpreta()
    {
        var plan = IconPlan.AsTyped(" fast foward ", literal: true);

        Assert.Equal("fast foward", plan.Term);
        Assert.Equal("Busqué lo que escribiste, tal cual.", plan.Explanation);
        Assert.False(plan.Interpreted);
    }

    [Theory]
    [InlineData("fast foward", "fast forward")]
    [InlineData("adelantar", "fast forward")]
    [InlineData("siguiente", "skip next")]
    [InlineData("microfono", "microphone")]
    public void La_busqueda_local_usa_la_palabra_corregida_o_traducida(string query, string alternative)
    {
        Assert.Equal(alternative, ImageText.Alternative(query));
        Assert.True(ImageText.Matches($"Icono {alternative}", query));
        Assert.True(ImageText.Matches(query, query));
    }

    [Theory]
    [InlineData("fast forward")]
    [InlineData("Kavorka")]
    [InlineData("wi-fi casero")]
    public void La_busqueda_local_no_agrega_nada_si_no_cambia(string query) => Assert.Null(ImageText.Alternative(query));
}
