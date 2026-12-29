using System.Net;
using ReN4.Core.Model;
using ReN4.Web.Api;
using ReN4.Web.Editing;
using ReN4.Web.Live;

namespace ReN4.Web.Tests;

public class ImageTextTests
{
    [Theory]
    [InlineData("Música", "musica", true)]
    [InlineData("music", "musica", true)]
    [InlineData("music", "música", true)]
    [InlineData("Gato negro", "negro GATO", true)]
    [InlineData("Gato negro", "gato blanco", false)]
    [InlineData("cualquiera", "  ", true)]
    public void Compara_sin_tildes_y_con_la_palabra_en_ingles(string text, string query, bool expected) =>
        Assert.Equal(expected, ImageText.Matches(text, query));

    [Fact]
    public void Solo_manda_la_traduccion_cuando_agrega_algo()
    {
        Assert.Equal("music", ImageText.Alternative("musica"));
        Assert.Null(ImageText.Alternative("music"));
        Assert.Null(ImageText.Alternative(""));
    }

    [Theory]
    [InlineData("", ImageFilter.All, null, "Todavía no tenés imágenes guardadas. Buscá una en internet, arrastrá un archivo o importá un pack.")]
    [InlineData("", ImageFilter.Gifs, null, "Todavía no tenés GIF guardados. Buscá uno en internet, arrastrá un archivo o importá un pack.")]
    [InlineData("", ImageFilter.Icons, null, "Todavía no tenés iconos guardados. Buscá uno en internet, arrastrá un archivo o importá un pack.")]
    [InlineData(" fuego ", ImageFilter.All, "mio", "No hay nada en tu Mac para “fuego”. Podés buscarlo en internet.")]
    [InlineData("", ImageFilter.Gifs, "mio", "Este pack no tiene imágenes de este tipo.")]
    public void Explica_por_que_no_hay_nada(string query, ImageFilter filter, string? pack, string expected) =>
        Assert.Equal(expected, ImageText.Nothing(query, filter, pack));
}

public class ProfileImagesTests
{
    private static Profile With(params (string Key, string File)[] icons)
    {
        var profile = Samples.Small();
        foreach (var (key, file) in icons)
        {
            profile = ProfileOps.UpdateKey(profile, 0, key, k => k with { Icon = new IconSpec { File = file } });
        }

        return profile;
    }

    private static bool? Animated(string file) => file.EndsWith(".gif", StringComparison.Ordinal);

    [Fact]
    public void Lista_cada_imagen_del_borrador_una_vez_y_sin_el_hash()
    {
        var profile = With(("1,1", "assets/mi-logo-0a1b2c3d.png"), ("1,2", "assets/mi-logo-0a1b2c3d.png"), ("1,3", "../afuera.png"));

        var image = Assert.Single(ProfileImages.Find(profile, "", ImageFilter.All, Animated, []));

        Assert.Equal("mi-logo", image.Name);
        Assert.Equal("assets/mi-logo-0a1b2c3d.png", image.File);
    }

    [Theory]
    [InlineData("assets/foto.png", "foto")]
    [InlineData("assets/foto-2024.png", "foto-2024")]
    [InlineData("assets/foto-ABCDEF01.png", "foto-ABCDEF01")]
    [InlineData("assets/music-0123abcd.gif", "music")]
    public void Solo_saca_el_sufijo_que_agrega_la_subida(string file, string name) => Assert.Equal(name, ProfileImages.NameOf(file));

    [Fact]
    public void Filtra_por_busqueda_traducida_y_por_tipo()
    {
        var profile = With(("1,1", "assets/music-0123abcd.gif"), ("1,2", "assets/casa-0123abcd.png"));

        Assert.Equal("music", Assert.Single(ProfileImages.Find(profile, "musica", ImageFilter.All, Animated, [])).Name);
        Assert.Equal("music", Assert.Single(ProfileImages.Find(profile, "", ImageFilter.Gifs, Animated, [])).Name);
        Assert.Equal("casa", Assert.Single(ProfileImages.Find(profile, "", ImageFilter.Icons, Animated, [])).Name);
        Assert.Empty(ProfileImages.Find(profile, "gato", ImageFilter.All, Animated, []));
    }

    [Fact]
    public void Un_WebP_sin_averiguar_solo_aparece_en_Todo()
    {
        var profile = With(("1,1", "assets/onda.webp"));

        Assert.Single(ProfileImages.Find(profile, "", ImageFilter.All, _ => null, []));
        Assert.Empty(ProfileImages.Find(profile, "", ImageFilter.Gifs, _ => null, []));
        Assert.Empty(ProfileImages.Find(profile, "", ImageFilter.Icons, _ => null, []));
    }

    [Fact]
    public void Las_nuevas_van_al_final_y_las_demas_no_se_mueven()
    {
        List<string> order = [];
        ProfileImages.Find(With(("1,2", "assets/b.png")), "", ImageFilter.All, Animated, order);

        var images = ProfileImages.Find(With(("1,1", "assets/a.png"), ("1,2", "assets/b.png")), "", ImageFilter.All, Animated, order);

        Assert.Equal(["assets/b.png", "assets/a.png"], images.Select(i => i.File));
    }

    [Fact]
    public async Task Solo_pregunta_al_host_si_se_mueve_un_WebP_y_una_sola_vez()
    {
        var handler = new FakeHandler().Enqueue(_ =>
        {
            var response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent([1]) };
            response.Headers.Add("X-ReN4-Animated", "true");
            return response;
        });
        var animations = new AssetAnimations(new ApiClient(new HttpClient(handler) { BaseAddress = new Uri("http://127.0.0.1:1/") }));
        string[] files = ["assets/a.png", "assets/b.gif", "assets/c.webp"];

        Assert.True(animations.Of("demo", "assets/b.gif"));
        Assert.False(animations.Of("demo", "assets/a.png"));
        Assert.Null(animations.Of("demo", "assets/c.webp"));
        Assert.True(await animations.LearnAsync("demo", files));
        Assert.False(await animations.LearnAsync("demo", files));

        Assert.True(animations.Of("demo", "assets/c.webp"));
        Assert.Equal("/api/profiles/demo/assets/assets/c.webp?still=true", new Uri(Assert.Single(handler.Requests).Url).PathAndQuery);
    }
}

public class PackSearchTests
{
    private static (PackSearch Search, FakeHandler Handler) Make(TimeSpan? pause = null)
    {
        var handler = new FakeHandler();
        var api = new ApiClient(new HttpClient(handler) { BaseAddress = new Uri("http://127.0.0.1:1/") });
        return (new PackSearch(api, pause ?? TimeSpan.Zero), handler);
    }

    private static string Page(int total, params string[] names) =>
        $$"""{"total":{{total}},"offset":0,"items":[{{string.Join(',', names.Select(n => $$"""{"packId":"p","packName":"P","path":"icons/{{n}}.png","name":"{{n}}","animated":false}"""))}}]}""";

    private static string Query(FakeHandler handler, int request) => new Uri(handler.Requests[request].Url).PathAndQuery;

    [Fact]
    public async Task Escribir_solo_consulta_la_busqueda_local()
    {
        var (search, handler) = Make();
        handler.Json(HttpStatusCode.OK, Page(1, "music")).Json(HttpStatusCode.OK, Page(0));

        await search.TypeAsync("musica");
        await search.SetFilterAsync(ImageFilter.Icons);

        Assert.All(handler.Requests, r => Assert.StartsWith("http://127.0.0.1:1/api/iconpacks/search?", r.Url));
        Assert.Equal("/api/iconpacks/search?q=musica&alt=music&offset=0&limit=24", Query(handler, 0));
        Assert.Equal("/api/iconpacks/search?q=musica&alt=music&type=icons&offset=0&limit=24", Query(handler, 1));
        Assert.True(search.Loaded);
        Assert.Empty(search.Items);
    }

    [Fact]
    public async Task Una_pausa_al_escribir_evita_una_consulta_por_letra()
    {
        var (search, handler) = Make(TimeSpan.FromMilliseconds(100));
        handler.Json(HttpStatusCode.OK, Page(1, "gato"));

        var first = search.TypeAsync("g");
        var second = search.TypeAsync("gato");
        await Task.WhenAll(first, second);

        Assert.Contains("q=gato&", Query(handler, 0));
        Assert.Single(handler.Requests);
    }

    [Fact]
    public async Task Una_respuesta_vieja_no_pisa_a_la_nueva_y_lo_anterior_queda_mientras_tanto()
    {
        var (search, handler) = Make();
        var late = new TaskCompletionSource<HttpResponseMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        handler.Json(HttpStatusCode.OK, Page(1, "antes")).DelayResponse(late.Task).Json(HttpStatusCode.OK, Page(1, "nueva"));
        await search.RefreshAsync();

        var slow = search.TypeAsync("vieja");
        Assert.Equal("antes", Assert.Single(search.Items).Name);
        Assert.True(search.Loading);
        await search.TypeAsync("nueva");
        late.SetResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(Page(1, "vieja")) });
        await slow;

        Assert.Equal("nueva", Assert.Single(search.Items).Name);
        Assert.False(search.Loading);
    }

    [Fact]
    public async Task Ver_mas_agrega_desde_donde_iba_y_elegir_un_pack_empieza_de_nuevo()
    {
        var (search, handler) = Make();
        handler.Json(HttpStatusCode.OK, Page(2, "uno")).Json(HttpStatusCode.OK, Page(2, "dos")).Json(HttpStatusCode.OK, Page(1, "tres"));
        await search.RefreshAsync();

        await search.MoreAsync();
        await search.MoreAsync();
        Assert.Equal(["uno", "dos"], search.Items.Select(i => i.Name));
        Assert.Contains("offset=1&", Query(handler, 1));
        Assert.Equal(2, handler.Requests.Count);

        await search.SetPackAsync("p");
        Assert.Equal("tres", Assert.Single(search.Items).Name);
        Assert.Contains("pack=p&offset=0&", Query(handler, 2));
    }

    [Fact]
    public async Task Un_fallo_se_cuenta_y_se_puede_reintentar()
    {
        var (search, handler) = Make();
        handler.Json(HttpStatusCode.NotFound, """{"error":"No existe ese pack."}""").Json(HttpStatusCode.OK, Page(1, "gato"));

        await search.RefreshAsync();
        Assert.Equal("No existe ese pack.", search.Error);
        Assert.False(search.Loaded);

        await search.RefreshAsync();
        Assert.Null(search.Error);
        Assert.Single(search.Items);
    }
}

public class ImageChoiceTests
{
    private const string Csrf = """{"userId":"owner","displayName":"Yo","csrfToken":"t","port":1,"version":"0"}""";

    private static readonly ControlRef Key11 = new(ControlKind.Key, "1,1");
    private static readonly ControlRef Key12 = new(ControlKind.Key, "1,2");

    private static async Task<(ProfileSession Session, FakeHandler Handler, ImageChoice Choice)> OpenAsync()
    {
        var handler = new FakeHandler()
            .Json(HttpStatusCode.OK, Samples.DocumentJson(Samples.Small()))
            .Json(HttpStatusCode.OK, "[]")
            .Json(HttpStatusCode.OK, "[]");
        var session = new ProfileSession(new ApiClient(new HttpClient(handler) { BaseAddress = new Uri("http://127.0.0.1:1/") }), new FakeClock());
        await session.LoadAsync("demo");
        session.State!.Select(Key11);
        session.State.OpenPart("image");
        return (session, handler, new ImageChoice(session));
    }

    private static ImageTarget Target(ProfileSession session) => ImageTarget.Of(session.State!)!;

    private static string? FileOf(ProfileSession session, string key) => ProfileOps.GetKey(session.State!.Profile, 0, key)?.Icon?.File;

    private static Func<CancellationToken, Task<PickedImage>> Ready(string file) => _ => Task.FromResult(PickedImage.Reuse(file));

    private static (Func<CancellationToken, Task<PickedImage>> Load, Action<string> Finish) Slow()
    {
        var source = new TaskCompletionSource<PickedImage>();
        return (_ => source.Task, file => source.SetResult(PickedImage.Reuse(file)));
    }

    [Fact]
    public async Task Elegir_aplica_en_un_solo_paso_que_Deshacer_revierte()
    {
        var (session, _, choice) = await OpenAsync();
        var target = Target(session);

        await choice.PickAsync(target, "a", Ready("assets/a.png"));

        Assert.Equal("assets/a.png", FileOf(session, "1,1"));
        Assert.Equal(1, session.State!.UndoDepth);
        Assert.True(choice.CanUndo(target));
        Assert.Equal("a", choice.AppliedKey(target));
        Assert.Equal("la tecla 1,1", target.Label);
        Assert.True(choice.Undo(target));
        Assert.Null(FileOf(session, "1,1"));
        Assert.False(choice.CanUndo(target));
    }

    [Fact]
    public async Task Cada_eleccion_se_deshace_por_separado()
    {
        var (session, _, choice) = await OpenAsync();
        var target = Target(session);
        await choice.PickAsync(target, "a", Ready("assets/a.png"));
        await choice.PickAsync(target, "b", Ready("assets/b.png"));

        choice.Undo(target);

        Assert.Equal("assets/a.png", FileOf(session, "1,1"));
    }

    [Fact]
    public async Task Gana_la_ultima_elegida_aunque_la_primera_llegue_despues()
    {
        var (session, _, choice) = await OpenAsync();
        var target = Target(session);
        var (slow, finish) = Slow();

        var first = choice.PickAsync(target, "a", slow);
        Assert.Equal("a", choice.Pending);
        await choice.PickAsync(target, "b", Ready("assets/b.png"));
        finish("assets/a.png");
        await first;

        Assert.Equal("assets/b.png", FileOf(session, "1,1"));
        Assert.Equal(1, session.State!.UndoDepth);
        Assert.Null(choice.Pending);
    }

    [Theory]
    [InlineData("key")]
    [InlineData("page")]
    [InlineData("nothing")]
    [InlineData("reload")]
    public async Task Cambiar_de_control_pagina_o_perfil_cancela_la_copia(string change)
    {
        var (session, handler, choice) = await OpenAsync();
        var state = session.State!;
        var (slow, finish) = Slow();
        var pending = choice.PickAsync(Target(session), "a", slow);

        switch (change)
        {
            case "key": state.Select(Key12); break;
            case "page": state.SelectPage(1); break;
            case "nothing": state.Select(null); break;
            case "reload":
                handler.Json(HttpStatusCode.OK, Samples.DocumentJson(Samples.Small())).Json(HttpStatusCode.OK, "[]").Json(HttpStatusCode.OK, "[]");
                await session.LoadAsync("demo");
                break;
        }

        Assert.Null(choice.Pending);
        finish("assets/a.png");
        await pending;
        Assert.Null(FileOf(session, "1,1"));
        Assert.Null(FileOf(session, "1,2"));
        Assert.Equal(0, session.State!.UndoDepth);
    }

    [Fact]
    public async Task Cerrar_la_parte_con_Listo_no_cancela_lo_elegido()
    {
        var (session, _, choice) = await OpenAsync();
        var (slow, finish) = Slow();
        var pending = choice.PickAsync(Target(session), "a", slow);

        session.State!.OpenPart(null);
        finish("assets/a.png");
        await pending;

        Assert.Equal("assets/a.png", FileOf(session, "1,1"));
    }

    [Fact]
    public async Task Otra_edicion_de_la_imagen_mientras_copia_tiene_la_ultima_palabra()
    {
        var (session, _, choice) = await OpenAsync();
        var target = Target(session);
        var (slow, finish) = Slow();
        var pending = choice.PickAsync(target, "a", slow);

        session.State!.Apply(p => target.Write(p, new IconSpec { File = "assets/pegada.png" }));
        finish("assets/a.png");
        await pending;

        Assert.Equal("assets/pegada.png", FileOf(session, "1,1"));
        Assert.False(choice.CanUndo(target));
    }

    [Fact]
    public async Task Deshacer_se_ofrece_solo_mientras_revierta_esa_imagen()
    {
        var (session, _, choice) = await OpenAsync();
        var state = session.State!;
        var target = Target(session);
        var (slow, finish) = Slow();
        var pending = choice.PickAsync(target, "a", slow);
        state.Apply(p => ProfileOps.SetName(p, "Antes de que llegue"));
        finish("assets/a.png");
        await pending;
        Assert.True(choice.CanUndo(target));

        state.Apply(p => ProfileOps.SetName(p, "Después"));
        Assert.False(choice.CanUndo(target));
        Assert.False(choice.Undo(target));
        state.Undo();
        Assert.True(choice.CanUndo(target));

        state.Select(Key12);
        Assert.False(choice.CanUndo(Target(session)));
        Assert.False(choice.CanUndo(null));
    }

    [Fact]
    public async Task La_tecla_conserva_su_imagen_hasta_que_el_navegador_leyo_la_nueva()
    {
        var (session, handler, choice) = await OpenAsync();
        var target = Target(session);
        await choice.PickAsync(target, "a", Ready("assets/a.png"));
        var read = new TaskCompletionSource();
        var seen = new List<string>();
        handler.Json(HttpStatusCode.OK, Csrf).Status(HttpStatusCode.NoContent);

        var pending = choice.PickAsync(target, "upload:1", _ => Task.FromResult(PickedImage.Copy("nueva.png", [1, 2, 3])), file =>
        {
            seen.Add(file);
            return read.Task;
        });
        Assert.StartsWith("assets/nueva-", Assert.Single(seen));
        Assert.Equal("assets/a.png", FileOf(session, "1,1"));
        read.SetResult();
        await pending;

        Assert.Equal(seen[0], FileOf(session, "1,1"));
    }

    [Fact]
    public async Task Volver_a_tocar_la_que_se_esta_copiando_no_empieza_de_nuevo()
    {
        var (session, _, choice) = await OpenAsync();
        var target = Target(session);
        var (slow, finish) = Slow();
        var pending = choice.PickAsync(target, "a", slow);

        await choice.PickAsync(target, "a", _ => throw new InvalidOperationException("No debe pedirse otra vez."));
        finish("assets/a.png");
        await pending;

        Assert.Equal("assets/a.png", FileOf(session, "1,1"));
    }

    [Fact]
    public async Task Un_fallo_deja_la_imagen_anterior_y_solo_se_muestra_en_ese_control()
    {
        var (session, handler, choice) = await OpenAsync();
        var target = Target(session);
        await choice.PickAsync(target, "a", Ready("assets/a.png"));
        handler.Json(HttpStatusCode.OK, Csrf).Json(HttpStatusCode.UnprocessableEntity, """{"error":"No es una imagen."}""");

        await choice.PickAsync(target, "upload:1", _ => Task.FromResult(PickedImage.Copy("rota.png", [1])));

        Assert.Equal("assets/a.png", FileOf(session, "1,1"));
        Assert.Equal("No es una imagen.", choice.ErrorFor(target));
        choice.DismissError();
        Assert.Null(choice.ErrorFor(target));
        session.State!.Select(Key12);
        Assert.Null(choice.ErrorFor(Target(session)));
    }

    [Fact]
    public async Task Quitar_u_otro_origen_cancela_la_copia()
    {
        var (session, _, choice) = await OpenAsync();
        var (slow, finish) = Slow();
        var pending = choice.PickAsync(Target(session), "a", slow);

        choice.Cancel();
        finish("assets/a.png");
        await pending;

        Assert.Null(FileOf(session, "1,1"));
    }

    [Fact]
    public async Task La_pantalla_sobre_una_perilla_cambia_la_imagen_de_la_perilla()
    {
        var (session, _, choice) = await OpenAsync();
        var state = session.State!;
        state.Select(new ControlRef(ControlKind.Zone, "1"));

        var target = Target(session);
        await choice.PickAsync(target, "a", Ready("assets/a.png"));

        Assert.Equal(new ControlRef(ControlKind.Knob, "1"), target.Control);
        Assert.Equal("la perilla 1", target.Label);
        Assert.Equal("assets/a.png", target.Read(state.Profile)?.File);
    }

    [Fact]
    public async Task En_un_estado_cambia_ese_estado_y_cambiar_de_estado_cancela()
    {
        var (session, _, choice) = await OpenAsync();
        var state = session.State!;
        state.Apply(p => ProfileOps.SetStates(p, 0, Key11, [new ControlState { Title = "no" }, new ControlState { Title = "si" }]));
        state.OpenPart("states");

        var first = Target(session);
        Assert.Equal(0, first.StateIndex);
        await choice.PickAsync(first, "a", Ready("assets/a.png"));
        Assert.Equal("assets/a.png", ProfileOps.GetKey(state.Profile, 0, "1,1")!.States![0].Icon?.File);
        Assert.Null(FileOf(session, "1,1"));

        var (slow, finish) = Slow();
        var pending = choice.PickAsync(first, "b", slow);
        state.PreviewState(1);
        finish("assets/b.png");
        await pending;

        Assert.Equal("assets/a.png", ProfileOps.GetKey(state.Profile, 0, "1,1")!.States![0].Icon?.File);
        Assert.Null(ProfileOps.GetKey(state.Profile, 0, "1,1")!.States![1].Icon);
        Assert.Equal(1, Target(session).StateIndex);
    }

    private static readonly ControlRef Knob1 = new(ControlKind.Knob, "1");

    private static IEnumerable<string?> ImageFiles(Profile profile) =>
        (profile.Knobs?.Values ?? [])
        .Concat(profile.Pages.SelectMany(p => p.Knobs?.Values ?? []))
        .SelectMany(k => (k.States ?? []).Select(s => s.Icon?.File).Append(k.Icon?.File))
        .Concat(profile.Pages.SelectMany(p => p.Keys?.Values ?? [])
            .SelectMany(k => (k.States ?? []).Select(s => s.Icon?.File).Append(k.Icon?.File)));

    /// <summary>Chooses an image for what is selected, lets <paramref name="meanwhile"/> happen and then delivers it.</summary>
    private static async Task PickAroundAsync(ProfileSession session, ImageChoice choice, Action<EditorState> meanwhile)
    {
        var (slow, finish) = Slow();
        var picking = choice.PickAsync(Target(session), "a", slow);
        meanwhile(session.State!);
        finish("assets/a.png");
        await picking;
    }

    private static void Keys(EditorState state) =>
        state.Apply(p => ProfileOps.UpdateKey(
            ProfileOps.UpdateKey(p, 0, "1,1", k => k with { Title = "uno" }), 0, "1,2", k => k with { Title = "dos" }));

    private static void ThreeStates(EditorState state)
    {
        state.Apply(p => ProfileOps.SetStates(p, 0, Key11, [new() { Title = "0" }, new() { Title = "1" }, new() { Title = "2" }]));
        state.OpenPart("states");
        state.PreviewState(1);
    }

    private static void SetStatesTo(EditorState state, Func<List<ControlState>, IEnumerable<ControlState>> edit)
    {
        var states = ProfileOps.GetKey(state.Profile, 0, "1,1")!.States!.ToList();
        state.Apply(p => ProfileOps.SetStates(p, 0, Key11, [.. edit(states)]));
        // As «Cambia de aspecto» does: the same position stays chosen.
        state.PreviewState(1);
    }

    private static void Swap(EditorState state, string from, string to)
    {
        var (source, target) = (new Spot(0, new ControlRef(ControlKind.Key, from)), new Spot(0, new ControlRef(ControlKind.Key, to)));
        state.Apply(p => ControlMoves.Apply(p, ControlMoves.Plan(p, source, target, copy: false)!), replaces: true);
        state.Select(Key11);
        state.OpenPart("image");
    }

    [Theory]
    [InlineData("remove")]
    [InlineData("add")]
    [InlineData("move")]
    [InlineData("undo")]
    [InlineData("redo")]
    public async Task Cambiar_los_aspectos_durante_la_copia_la_descarta(string change)
    {
        var (session, _, choice) = await OpenAsync();
        var state = session.State!;
        ThreeStates(state);
        if (change is "undo" or "redo") SetStatesTo(state, s => [s[0], s[2]]);
        if (change == "redo") state.Undo();
        state.PreviewState(1);

        await PickAroundAsync(session, choice, _ =>
        {
            if (change == "remove") SetStatesTo(state, s => [s[0], s[2]]);
            else if (change == "add") SetStatesTo(state, s => [new(), .. s]);
            else if (change == "move") SetStatesTo(state, s => [s[1], s[0], s[2]]);
            else if (change == "undo") state.Undo();
            else state.Redo();
        });

        Assert.All(ImageFiles(state.Profile), Assert.Null);
        Assert.Null(choice.Pending);
    }

    [Theory]
    [InlineData("swap")]
    [InlineData("swapFromOther")]
    [InlineData("moveAway")]
    [InlineData("paste")]
    [InlineData("clear")]
    [InlineData("undoSwap")]
    [InlineData("redoSwap")]
    [InlineData("undoPaste")]
    [InlineData("undoClear")]
    [InlineData("copyOnto")]
    [InlineData("toPage")]
    [InlineData("copyToPageAndUndo")]
    public async Task Poner_otra_tecla_en_el_lugar_durante_la_copia_la_descarta(string change)
    {
        var (session, _, choice) = await OpenAsync();
        var state = session.State!;
        Keys(state);
        state.Copy(ControlRef.Key(1, 2));
        if (change is "undoSwap" or "redoSwap") Swap(state, "1,2", "1,1");
        if (change == "redoSwap") state.Undo();
        var commands = new ControlCommands(() => state, new LiveState(new FakeClock()));
        if (change == "undoPaste") state.Paste(Key11);
        if (change == "undoClear")
        {
            state.Clear(Key11);
            state.Apply(p => ProfileOps.UpdateKey(p, 0, "1,1", k => k with { Title = "nueva" }));
            state.Undo();
        }

        await PickAroundAsync(session, choice, _ =>
        {
            if (change == "swap") Swap(state, "1,1", "1,2");
            else if (change == "swapFromOther") Swap(state, "1,2", "1,1");
            else if (change == "moveAway") Swap(state, "1,1", "1,3");
            else if (change == "paste") state.Paste(Key11);
            else if (change == "clear") state.Clear(Key11);
            else if (change == "redoSwap") state.Redo();
            else if (change == "copyOnto") commands.Drop(new Spot(0, ControlRef.Key(1, 2)), new Spot(0, Key11), copy: true);
            else if (change == "toPage") commands.DropOnPage(new Spot(0, Key11), 1, copy: false);
            else if (change == "copyToPageAndUndo")
            {
                commands.DropOnPage(new Spot(0, Key11), 1, copy: false);
                state.Undo();
                state.Select(Key11);
                state.OpenPart("image");
            }
            else state.Undo();
        });

        Assert.All(ImageFiles(state.Profile), Assert.Null);
        Assert.Null(choice.Pending);
    }

    [Theory]
    [InlineData("title")]
    [InlineData("style")]
    [InlineData("action")]
    [InlineData("otherKey")]
    [InlineData("addPage")]
    [InlineData("undoTitle")]
    public async Task Editar_otras_cosas_durante_la_copia_no_la_descarta(string change)
    {
        var (session, _, choice) = await OpenAsync();
        var state = session.State!;
        Keys(state);
        if (change == "undoTitle") state.Apply(p => ProfileOps.UpdateKey(p, 0, "1,1", k => k with { Title = "otro" }));

        await PickAroundAsync(session, choice, _ =>
        {
            if (change == "title") state.Apply(p => ProfileOps.UpdateKey(p, 0, "1,1", k => k with { Title = "nuevo" }));
            else if (change == "style") state.Apply(p => ProfileOps.UpdateKey(p, 0, "1,1", k => k with { Style = new() { TitleColor = "#000000" } }));
            else if (change == "action") state.Apply(p => ProfileOps.UpdateKey(p, 0, "1,1", k => k with { OnPress = null }));
            else if (change == "otherKey") state.Apply(p => ProfileOps.UpdateKey(p, 0, "1,2", k => k with { Title = "tres" }));
            else if (change == "addPage") state.Apply(p => ProfileOps.AddPage(p, "Más"));
            else state.Undo();
        });

        Assert.Equal("assets/a.png", FileOf(session, "1,1"));
    }

    [Fact]
    public async Task Editar_el_texto_de_un_aspecto_durante_la_copia_no_la_descarta()
    {
        var (session, _, choice) = await OpenAsync();
        var state = session.State!;
        ThreeStates(state);

        await PickAroundAsync(session, choice, _ => SetStatesTo(state, s => [s[0], s[1] with { Title = "nuevo" }, s[2]]));

        var look = ProfileOps.GetKey(state.Profile, 0, "1,1")!.States![1];
        Assert.Equal(("nuevo", "assets/a.png"), (look.Title, look.Icon?.File));
    }

    [Fact]
    public async Task Copiar_una_tecla_al_hueco_que_espera_una_imagen_la_descarta()
    {
        var (session, _, choice) = await OpenAsync();
        var state = session.State!;
        var empty = ControlRef.Key(2, 1);
        state.Select(empty);
        state.OpenPart("image");

        await PickAroundAsync(session, choice, _ => state.Apply(
            p => ControlMoves.Apply(p, ControlMoves.Plan(p, new Spot(0, Key11), new Spot(0, empty), copy: true)!), replaces: true));

        Assert.All(ImageFiles(state.Profile), Assert.Null);
        Assert.Null(choice.Pending);
    }

    [Theory]
    [InlineData(false, "move")]
    [InlineData(false, "swap")]
    [InlineData(false, "toPage")]
    [InlineData(true, "move")]
    [InlineData(true, "swap")]
    [InlineData(true, "paste")]
    public async Task Mover_o_reemplazar_la_perilla_durante_la_copia_la_descarta(bool common, string change)
    {
        var (session, _, choice) = await OpenAsync();
        var state = session.State!;
        var knobs = new Dictionary<string, KnobSpec> { ["1"] = new() { Title = "una" }, ["2"] = new() { Title = "dos" } };
        state.Apply(p => common ? p with { Knobs = knobs } : p with { Pages = [p.Pages[0] with { Knobs = knobs }, p.Pages[1]] });
        state.Select(Knob1);
        state.OpenPart("image");
        var commands = new ControlCommands(() => state, new LiveState(new FakeClock()));

        await PickAroundAsync(session, choice, _ =>
        {
            var from = new Spot(0, Knob1);
            if (change == "move") commands.Drop(from, new Spot(0, ControlRef.Knob(3)), copy: false);
            else if (change == "swap") commands.Drop(from, new Spot(0, ControlRef.Knob(2)), copy: false);
            else if (change == "toPage") commands.DropOnPage(from, 1, copy: false);
            else
            {
                state.Copy(ControlRef.Knob(2));
                commands.Paste(Knob1);
            }
        });

        Assert.All(ImageFiles(state.Profile), Assert.Null);
        Assert.Null(choice.Pending);
    }

    [Fact]
    public async Task Deshacer_una_perilla_propia_durante_la_copia_no_la_manda_a_la_compartida()
    {
        var (session, _, choice) = await OpenAsync();
        var state = session.State!;
        state.Apply(p => p with { Knobs = new Dictionary<string, KnobSpec> { ["1"] = new() { Title = "Todas" } } });
        state.Select(Knob1);
        state.OpenPart("image");
        state.MakeLocal(Knob1);

        await PickAroundAsync(session, choice, _ => state.Undo());

        Assert.All(ImageFiles(state.Profile), Assert.Null);
    }

    [Fact]
    public async Task Guardar_un_GIF_no_pisa_una_eleccion_posterior()
    {
        var (session, handler, choice) = await OpenAsync();
        var target = Target(session);
        var late = new TaskCompletionSource<HttpResponseMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        handler.Json(HttpStatusCode.OK, Csrf).Json(HttpStatusCode.OK, """{"enabled":true}""").DelayResponse(late.Task);
        var gif = ImageRequests.RemoteGif(Api(handler), "abc");
        var (slow, finish) = Slow();

        var saving = choice.PickAsync(target, gif.Key, gif.Load);
        var other = choice.PickAsync(target, "b", slow);
        late.SetResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("GIF89a") });
        await saving;
        finish("assets/b.png");
        await other;

        Assert.Equal("assets/b.png", FileOf(session, "1,1"));
        Assert.DoesNotContain(handler.Requests, r => r.Method == "PUT");
    }

    [Fact]
    public async Task Guardar_un_GIF_lo_copia_al_perfil_y_deja_de_usar_GIPHY()
    {
        var (session, handler, choice) = await OpenAsync();
        session.State!.Apply(p => ProfileOps.UpdateKey(p, 0, "1,1", k => k with { Icon = new() { GiphyId = "abc" } }));
        var target = Target(session);
        handler.Json(HttpStatusCode.OK, Csrf).Json(HttpStatusCode.OK, """{"enabled":true}""")
            .Json(HttpStatusCode.OK, "GIF89a").Json(HttpStatusCode.OK, Csrf).Status(HttpStatusCode.NoContent);
        var gif = ImageRequests.RemoteGif(Api(handler), "abc");

        await choice.PickAsync(target, gif.Key, gif.Load);

        var icon = ProfileOps.GetKey(session.State.Profile, 0, "1,1")!.Icon!;
        Assert.Null(icon.GiphyId);
        Assert.StartsWith("assets/giphy-abc", icon.File);
        Assert.True(choice.CanUndo(target));
    }

    [Fact]
    public async Task Un_GIF_que_no_se_puede_bajar_avisa_y_no_cambia_nada()
    {
        var (session, handler, choice) = await OpenAsync();
        var target = Target(session);
        handler.Json(HttpStatusCode.OK, Csrf).Json(HttpStatusCode.OK, """{"enabled":true}""")
            .Json(HttpStatusCode.BadGateway, """{"error":"GIPHY no respondió."}""");
        var gif = ImageRequests.RemoteGif(Api(handler), "abc");

        await choice.PickAsync(target, gif.Key, gif.Load);

        Assert.Equal("GIPHY no respondió.", choice.ErrorFor(target));
        Assert.Null(FileOf(session, "1,1"));
    }

    [Fact]
    public async Task Elegir_en_Iconify_no_espera_a_la_lista_de_packs_ni_cambia_lo_que_esta_a_la_vista()
    {
        var late = new TaskCompletionSource<HttpResponseMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        var handler = new FakeHandler()
            .Json(HttpStatusCode.OK, """{"total":30,"offset":0,"items":[{"packId":"p","packName":"P","path":"icons/x.png","name":"x","animated":false}]}""")
            .Json(HttpStatusCode.OK, Csrf)
            .Json(HttpStatusCode.OK, """{"packId":"iconify","path":"icons/a.png"}""")
            .DelayResponse(late.Task)
            .Json(HttpStatusCode.OK, "PNG");
        var api = Api(handler);
        var search = new PackSearch(api, TimeSpan.Zero);
        var library = new PackLibrary(api, search);
        await search.RefreshAsync();
        var version = search.Version;
        var request = ImageRequests.OnlineIcon(api, library, new OnlineIconRef("mdi", "a"), "#ffffff");

        var picked = await request.Load(CancellationToken.None);

        Assert.Equal("a-ffffff.png", picked.FileName);
        Assert.Empty(library.Packs);
        late.SetResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""{"packs":[{"id":"iconify","name":"Iconify","count":1,"hasLicense":false}],"problems":[]}"""),
        });
        for (var i = 0; i < 100 && library.Packs.Count == 0; i++) await Task.Delay(10);

        Assert.Equal("iconify", Assert.Single(library.Packs).Id);
        Assert.Equal((version, 30, "x"), (search.Version, search.Total, Assert.Single(search.Items).Name));
        Assert.Single(handler.Requests, r => r.Url.Contains("/api/iconpacks/search", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Reintentar_vuelve_a_pedir_la_imagen_que_no_llego()
    {
        var (session, _, choice) = await OpenAsync();
        var target = Target(session);
        var tries = 0;
        await choice.PickAsync(target, "a", _ => Task.FromResult(++tries == 1 ? PickedImage.Failed("No llegó.") : PickedImage.Reuse("assets/a.png")));
        Assert.Equal("No llegó.", choice.ErrorFor(target));

        await choice.RetryAsync(target);

        Assert.Equal("assets/a.png", FileOf(session, "1,1"));
        Assert.Null(choice.ErrorFor(target));
    }

    [Fact]
    public async Task Reintentar_no_pone_la_imagen_en_otra_tecla_que_haya_quedado_en_el_lugar()
    {
        var (session, _, choice) = await OpenAsync();
        var state = session.State!;
        Keys(state);
        var target = Target(session);
        var tries = 0;
        await choice.PickAsync(target, "a", _ => Task.FromResult(++tries == 1 ? PickedImage.Failed("No llegó.") : PickedImage.Reuse("assets/a.png")));

        Swap(state, "1,1", "1,2");
        await choice.RetryAsync(Target(session));

        Assert.Equal(1, tries);
        Assert.All(ImageFiles(state.Profile), Assert.Null);
    }

    [Fact]
    public async Task Un_GIF_de_GIPHY_entra_por_el_mismo_camino_y_elegir_otro_enseguida_gana()
    {
        var (session, handler, choice) = await OpenAsync();
        var target = Target(session);
        var late = new TaskCompletionSource<HttpResponseMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        handler.Json(HttpStatusCode.OK, Csrf).Json(HttpStatusCode.OK, """{"enabled":true}""").DelayResponse(late.Task)
            .Json(HttpStatusCode.OK, """{"enabled":true}""").Json(HttpStatusCode.OK, "GIF89a")
            .Json(HttpStatusCode.OK, Csrf).Status(HttpStatusCode.NoContent);
        var api = Api(handler);
        var first = ImageRequests.Giphy(api, "uno");
        var second = ImageRequests.Giphy(api, "dos");

        var slow = choice.PickAsync(target, first.Key, first.Load);
        await choice.PickAsync(target, second.Key, second.Load);
        late.SetResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("GIF89a") });
        await slow;

        Assert.Equal("giphy:dos", second.Key);
        Assert.StartsWith("assets/giphy-dos-", FileOf(session, "1,1"));
        Assert.Equal(1, session.State!.UndoDepth);
    }

    [Fact]
    public async Task Si_la_lista_de_packs_falla_lo_dice_y_conserva_la_anterior()
    {
        var handler = new FakeHandler()
            .Json(HttpStatusCode.OK, """{"packs":[{"id":"p","name":"P","count":1,"hasLicense":false}],"problems":[]}""")
            .Json(HttpStatusCode.OK, """{"total":0,"offset":0,"items":[]}""")
            .Json(HttpStatusCode.InternalServerError, """{"error":"No se pudieron leer los packs."}""")
            .Json(HttpStatusCode.OK, """{"total":0,"offset":0,"items":[]}""");
        var api = Api(handler);
        var library = new PackLibrary(api, new PackSearch(api, TimeSpan.Zero));

        await library.ReloadAsync();
        Assert.Null(library.Error);
        await library.ReloadAsync();

        Assert.Equal("No se pudieron leer los packs.", library.Error);
        Assert.Single(library.Packs);
    }

    [Fact]
    public async Task La_recarga_que_sigue_a_elegir_en_Iconify_no_avisa_si_falla()
    {
        var handler = new FakeHandler()
            .Json(HttpStatusCode.OK, """{"packs":[{"id":"p","name":"P","count":1,"hasLicense":false}],"problems":[]}""")
            .Json(HttpStatusCode.OK, """{"total":0,"offset":0,"items":[]}""")
            .Json(HttpStatusCode.InternalServerError, """{"error":"No se pudieron leer los packs."}""");
        var api = Api(handler);
        var library = new PackLibrary(api, new PackSearch(api, TimeSpan.Zero));
        await library.ReloadAsync();

        await library.ReloadListAsync();

        Assert.Null(library.Error);
        Assert.Single(library.Packs);
    }

    private static ApiClient Api(FakeHandler handler) => new(new HttpClient(handler) { BaseAddress = new Uri("http://127.0.0.1:1/") });
}

public class PickerNavigationTests
{
    // Six images of the profile and five of the packs, four per row.
    private static readonly int[] Counts = [6, 5];

    [Theory]
    [InlineData(0, 0, "ArrowRight", 0, 1)]
    [InlineData(0, 1, "ArrowLeft", 0, 0)]
    [InlineData(0, 1, "ArrowDown", 0, 5)]
    [InlineData(0, 3, "ArrowDown", 0, 5)]
    [InlineData(0, 4, "ArrowDown", 1, 0)]
    [InlineData(0, 5, "ArrowDown", 1, 1)]
    [InlineData(1, 1, "ArrowUp", 0, 5)]
    [InlineData(1, 3, "ArrowUp", 0, 5)]
    [InlineData(1, 4, "ArrowUp", 1, 0)]
    [InlineData(1, 4, "ArrowDown", 1, 4)]
    [InlineData(0, 2, "ArrowUp", -1, 0)]
    [InlineData(0, 0, "End", 0, 5)]
    [InlineData(1, 3, "Home", 1, 0)]
    public void Las_flechas_recorren_las_secciones(int section, int index, string key, int toSection, int toIndex) =>
        Assert.Equal(new PickerCell(toSection, toIndex), PickerNavigation.Move(Counts, new PickerCell(section, index), key, 4));

    [Fact]
    public void Una_seccion_vacia_se_saltea_y_otras_teclas_no_mueven()
    {
        Assert.Equal(new PickerCell(1, 0), PickerNavigation.First([0, 3]));
        Assert.Null(PickerNavigation.First([0, 0]));
        Assert.Equal(PickerCell.Field, PickerNavigation.Move([0, 3], new PickerCell(1, 1), "ArrowUp", 4));
        Assert.Null(PickerNavigation.Move(Counts, new PickerCell(0, 0), "Enter", 4));
    }

    [Fact]
    public void Solo_se_mueve_una_miniatura_a_la_vez()
    {
        var moving = new MovingThumbnail();

        moving.Focus("a");
        moving.Point("b");
        Assert.Equal("b", moving.Current);
        moving.Leave("b");
        Assert.Equal("a", moving.Current);
        moving.Blur("a");
        Assert.Null(moving.Current);
        moving.Point("c");
        moving.Leave("c");
        Assert.Null(moving.Current);
    }
}

public class ProfileShelfTests
{
    private static ProfileImage[] Images(params string[] names) => [.. names.Select(n => new ProfileImage($"assets/{n}.png", n, false))];

    private static IEnumerable<string> Names(ProfileShelf shelf) => shelf.Images.Select(i => i.Name);

    [Fact]
    public void Elegir_no_mueve_las_imagenes_que_ya_estaban_ni_agrega_filas()
    {
        var shelf = new ProfileShelf();
        shelf.Update("a", Images("uno", "dos", "tres", "cuatro"), packsEmpty: false, expanded: true, columns: 4);

        // «dos» was replaced by «cinco»: it keeps its place until the next search.
        shelf.Update("a", Images("uno", "tres", "cuatro", "cinco"), false, true, 4);

        Assert.Equal(["uno", "dos", "tres", "cuatro", "cinco"], Names(shelf));
        Assert.Equal(1, shelf.Rows);
    }

    [Fact]
    public void Una_busqueda_nueva_arma_la_lista_y_sus_filas_de_nuevo()
    {
        var shelf = new ProfileShelf();
        shelf.Update("a", Images("uno", "dos"), false, false, 4);

        shelf.Update("b", Images("dos", "tres", "cuatro", "cinco", "seis"), false, true, 4);

        Assert.Equal(["dos", "tres", "cuatro", "cinco", "seis"], Names(shelf));
        Assert.Equal(2, shelf.Rows);
    }

    [Fact]
    public void Mientras_el_filtro_no_sabe_que_imagenes_se_mueven_la_lista_no_queda_fija()
    {
        var shelf = new ProfileShelf();
        shelf.Update("gif", [], packsEmpty: true, expanded: false, columns: 4, settled: false);
        Assert.True(shelf.Nothing);

        shelf.Update("gif", Images("animada"), true, false, 4);
        Assert.False(shelf.Nothing);
        Assert.Equal(["animada"], Names(shelf));

        shelf.Update("gif", Images("otra"), true, false, 4, settled: false);
        Assert.Equal(["animada", "otra"], Names(shelf));
    }

    [Fact]
    public void El_aviso_de_que_no_hay_nada_no_desaparece_por_elegir_una_imagen()
    {
        var shelf = new ProfileShelf();
        shelf.Update("a", [], packsEmpty: true, expanded: false, columns: 4);
        Assert.True(shelf.Nothing);

        shelf.Update("a", Images("nueva"), true, false, 4);
        Assert.True(shelf.Nothing);

        shelf.Update("b", Images("nueva"), true, false, 4);
        Assert.False(shelf.Nothing);
    }

    [Fact]
    public async Task Ver_mas_no_repite_lo_que_se_corrio_por_un_pack_que_crecio()
    {
        static string Page(int total, params string[] names) =>
            $$"""{"total":{{total}},"offset":0,"items":[{{string.Join(',', names.Select(n => $$"""{"packId":"p","packName":"P","path":"icons/{{n}}.png","name":"{{n}}","animated":false}"""))}}]}""";
        var handler = new FakeHandler().Json(HttpStatusCode.OK, Page(3, "b", "c")).Json(HttpStatusCode.OK, Page(4, "c", "d"));
        var search = new PackSearch(new ApiClient(new HttpClient(handler) { BaseAddress = new Uri("http://127.0.0.1:1/") }), TimeSpan.Zero);
        await search.RefreshAsync();

        await search.MoreAsync();

        Assert.Equal(["b", "c", "d"], search.Items.Select(i => i.Name));
        Assert.False(search.HasMore);
    }

    [Fact]
    public async Task Buscar_en_internet_adelanta_la_busqueda_local_que_esperaba_una_pausa()
    {
        var handler = new FakeHandler().Json(HttpStatusCode.OK, """{"total":0,"offset":0,"items":[]}""");
        var search = new PackSearch(new ApiClient(new HttpClient(handler) { BaseAddress = new Uri("http://127.0.0.1:1/") }), TimeSpan.FromSeconds(30));
        var typing = search.TypeAsync("gato");

        await search.FlushAsync();
        await typing;
        await search.FlushAsync();

        Assert.True(search.Loaded);
        Assert.Single(handler.Requests);
    }
}
