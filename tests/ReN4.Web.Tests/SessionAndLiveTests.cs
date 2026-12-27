using System.Net;
using ReN4.Core.Actions;
using ReN4.Core.Model;
using ReN4.Core.Runtime;
using ReN4.Web.Api;
using ReN4.Web.Editing;
using ReN4.Web.Live;
using ReN4.Web.Services;

namespace ReN4.Web.Tests;

public class ProfileSessionTests
{
    private const string Csrf = """{"userId":"owner","displayName":"Yo","csrfToken":"t","port":1,"version":"0"}""";

    private static (ProfileSession Session, FakeHandler Handler) Make()
    {
        var handler = new FakeHandler();
        var api = new ApiClient(new HttpClient(handler) { BaseAddress = new Uri("http://127.0.0.1:1/") });
        return (new ProfileSession(api, new FakeClock()), handler);
    }

    private static FakeHandler Load(FakeHandler h, string revision = "r1", string status = "loaded") =>
        h.Json(HttpStatusCode.OK, Samples.DocumentJson(Samples.Small(), revision, status))
            .Json(HttpStatusCode.OK, "[]")
            .Json(HttpStatusCode.OK, "[]");

    private static async Task<(EditorContext Editor, FakeHandler Handler)> OpenConnectedAsync()
    {
        var handler = Load(new FakeHandler());
        var api = new ApiClient(new HttpClient(handler) { BaseAddress = new Uri("http://127.0.0.1:1/") });
        var session = new ProfileSession(api);
        await session.LoadAsync("demo");
        var live = new LiveState();
        live.SetConnected(true);
        live.SetStatus(new RuntimeStatus
        {
            UserId = "owner",
            Device = new DeviceStatus { Connection = DeviceConnection.Connected },
            ActiveProfileId = "demo",
            ActivePageId = "principal",
            Profiles = [new ProfileSummary { Id = "demo", Name = "Demo", Revision = "r1" }],
        });
        return (new EditorContext(session, new AppState(api, live)), handler);
    }

    [Fact]
    public async Task Mostrar_otra_pagina_espera_confirmacion_del_motor()
    {
        var (editor, handler) = await OpenConnectedAsync();
        await editor.ActivateAsync();
        Assert.Equal(3, handler.Requests.Count);
        editor.State.SelectPage(1);
        handler.Json(HttpStatusCode.OK, Csrf).Json(HttpStatusCode.OK, """{"ok":true}""");
        await editor.ActivateAsync();
        Assert.Contains("\"pageId\":\"otra\"", handler.Requests.Last().Body);
        Assert.True(editor.IsActivePage("principal"));
        Assert.False(editor.IsActivePage("otra"));
        editor.Live.SetStatus(editor.Live.Status! with { ActivePageId = "otra" });
        Assert.True(editor.IsActivePage("otra"));
    }

    [Fact]
    public async Task Una_pagina_nueva_espera_el_guardado_y_la_revision_del_motor()
    {
        var (editor, handler) = await OpenConnectedAsync();
        editor.State.AddPage("Nueva");
        await editor.ActivateAsync();
        Assert.Equal(3, handler.Requests.Count);
        handler.Json(HttpStatusCode.OK, Csrf).Json(HttpStatusCode.OK, """{"id":"demo","revision":"r2","issues":[]}""")
            .Json(HttpStatusCode.OK, "[]").Json(HttpStatusCode.OK, "[]");
        Assert.True((await editor.Session.SaveAsync()).IsSaved);
        await editor.ActivateAsync();
        Assert.Equal(7, handler.Requests.Count);
        var status = editor.Live.Status!;
        editor.Live.SetStatus(status with { Profiles = [status.Profiles.Single() with { Revision = "r2" }] });
        handler.Json(HttpStatusCode.OK, """{"ok":true}""");
        await editor.ActivateAsync();
        Assert.Contains(editor.State.CurrentPage!.Id, handler.Requests.Last().Body);
    }

    [Fact]
    public async Task Elegir_una_pagina_la_muestra_en_el_equipo_tambien_con_cambios_sin_guardar()
    {
        var (editor, handler) = await OpenConnectedAsync();
        editor.Edit(p => ProfileOps.RenamePage(p, 0, "Otro nombre"));
        handler.Json(HttpStatusCode.OK, Csrf).Json(HttpStatusCode.OK, """{"ok":true}""");
        await editor.OpenPageAsync(1);
        Assert.Contains("\"pageId\":\"otra\"", handler.Requests.Last().Body);

        // The status of before the change arrives late: it does not bring the editor back.
        editor.FollowDevice();
        Assert.Equal("otra", editor.State.CurrentPage!.Id);
        editor.Live.SetStatus(editor.Live.Status! with { ActivePageId = "otra" });
        editor.FollowDevice();
        editor.Live.SetStatus(editor.Live.Status! with { ActivePageId = "principal" });
        editor.FollowDevice();
        Assert.Equal("principal", editor.State.CurrentPage!.Id);
    }

    [Fact]
    public async Task Elegir_una_pagina_no_toca_el_equipo_si_no_corresponde()
    {
        var (editor, handler) = await OpenConnectedAsync();
        editor.Follower.Enabled = false;
        await editor.OpenPageAsync(1);
        editor.Follower.Enabled = true;
        editor.State.AddPage("Nueva");
        await editor.ShowOnDeviceAsync();
        editor.Live.SetStatus(editor.Live.Status! with { ActiveProfileId = "otro" });
        await editor.OpenPageAsync(0);
        Assert.Equal(3, handler.Requests.Count);
    }

    [Fact]
    public async Task Reconectar_no_recupera_una_confirmacion_anterior()
    {
        var (editor, handler) = await OpenConnectedAsync();
        var status = editor.Live.Status!;
        editor.Live.SetConnected(false);
        Assert.False(editor.IsActivePage("principal"));
        editor.Live.SetConnected(true);
        Assert.False(editor.IsActivePage("principal"));
        editor.Live.SetStatus(status with { Device = new DeviceStatus { Connection = DeviceConnection.Disconnected } });
        Assert.False(editor.IsActivePage("principal"));
        editor.State.SelectPage(1);
        await editor.ActivateAsync();
        Assert.Equal(3, handler.Requests.Count);
    }

    [Fact]
    public async Task Abre_un_perfil_con_su_revision_aprobaciones_e_historial()
    {
        var (session, handler) = Make();
        Load(handler);
        var outcome = await session.LoadAsync("demo");
        Assert.Equal(LoadKind.Loaded, outcome.Kind);
        Assert.Equal("r1", session.State!.Revision);
        Assert.Equal("Demo", session.State.Profile.Name);
        Assert.Equal(3, handler.Requests.Count);
    }

    [Fact]
    public async Task Un_perfil_inexistente_se_informa()
    {
        var (session, handler) = Make();
        handler.Json(HttpStatusCode.NotFound, """{"error":"No existe el perfil \"x\"."}""");
        var outcome = await session.LoadAsync("x");
        Assert.Equal(LoadKind.NotFound, outcome.Kind);
        Assert.Null(session.State);
    }

    [Fact]
    public async Task Un_perfil_sin_sesion_pide_ren4_open()
    {
        var (session, handler) = Make();
        handler.Status(HttpStatusCode.Unauthorized);
        var outcome = await session.LoadAsync("demo");
        Assert.Equal(LoadKind.Unauthorized, outcome.Kind);
    }

    [Fact]
    public async Task Un_perfil_con_errores_en_disco_se_abre_con_su_ultima_version_valida()
    {
        var (session, handler) = Make();
        Load(handler, "r9", "usingLastValid");
        var outcome = await session.LoadAsync("demo");
        Assert.Equal(LoadKind.UsingLastValid, outcome.Kind);
        Assert.False(session.State!.IsDirty);
    }

    [Fact]
    public async Task Un_perfil_sin_version_valida_muestra_el_texto_del_archivo()
    {
        var (session, handler) = Make();
        handler.Json(HttpStatusCode.OK, """{"id":"demo","status":"failed","revision":"r","issues":[{"severity":"Error","path":"","code":"json.invalid","message":"mal"}],"raw":"{ roto"}""");
        var outcome = await session.LoadAsync("demo");
        Assert.Equal(LoadKind.Failed, outcome.Kind);
        Assert.Equal("{ roto", session.RawText);
        Assert.Single(session.DiskIssues);
    }

    [Fact]
    public async Task Guardar_sin_cambios_no_llama_al_servidor()
    {
        var (session, handler) = Make();
        Load(handler);
        await session.LoadAsync("demo");
        var before = handler.Requests.Count;
        var outcome = await session.SaveAsync();
        Assert.Equal(SaveKind.NothingToSave, outcome.Kind);
        Assert.Equal(before, handler.Requests.Count);
    }

    [Fact]
    public async Task Guardar_envia_la_revision_abierta_y_toma_la_nueva()
    {
        var (session, handler) = Make();
        Load(handler);
        await session.LoadAsync("demo");
        session.State!.Apply(p => ProfileOps.SetName(p, "Otro nombre"));

        handler.Json(HttpStatusCode.OK, Csrf).Json(HttpStatusCode.OK, """{"id":"demo","revision":"r2","issues":[]}""")
            .Json(HttpStatusCode.OK, "[]").Json(HttpStatusCode.OK, "[]");
        var outcome = await session.SaveAsync();

        Assert.True(outcome.IsSaved);
        Assert.Equal("r2", session.State.Revision);
        Assert.False(session.State.IsDirty);
        Assert.Equal("\"r1\"", handler.Requests.Single(r => r.Method == "PUT").Headers["If-Match"]);
    }

    [Theory]
    [InlineData(HttpStatusCode.OK, SaveKind.Saved)]
    [InlineData(HttpStatusCode.Conflict, SaveKind.Conflict)]
    [InlineData(HttpStatusCode.InternalServerError, SaveKind.Failed)]
    [InlineData(HttpStatusCode.UnprocessableEntity, SaveKind.Invalid)]
    public async Task Editar_mientras_se_guarda_conserva_el_borrador_y_el_punto_de_deshacer(
        HttpStatusCode status, SaveKind expected)
    {
        var (session, handler) = Make();
        Load(handler);
        await session.LoadAsync("demo");
        var state = session.State!;
        state.Apply(p => ProfileOps.SetName(p, "A"), "name");

        handler.Json(HttpStatusCode.OK, Csrf).Enqueue(request =>
        {
            // The handler has read the PUT body, but the editor has not received the response yet.
            Assert.Equal(HttpMethod.Put, request.Method);
            Assert.True(session.Saving);
            state.Apply(p => ProfileOps.SetName(p, "B"), "name");
            var body = status == HttpStatusCode.OK
                ? """{"id":"demo","revision":"r2","issues":[]}"""
                : """{"error":"Error","issues":[{"severity":"Error","path":"name","code":"invalid","message":"Nombre inválido"}]}""";
            return new HttpResponseMessage(status) { Content = new StringContent(body) };
        }).Json(HttpStatusCode.OK, "[]").Json(HttpStatusCode.OK, "[]");

        var outcome = await session.SaveAsync();

        Assert.Equal(expected, outcome.Kind);
        var put = handler.Requests.Single(r => r.Method == "PUT");
        using var sent = System.Text.Json.JsonDocument.Parse(put.Body!);
        Assert.Equal("A", sent.RootElement.GetProperty("name").GetString());
        Assert.Equal(outcome.IsSaved ? "A" : "Demo", state.Saved.Name);
        Assert.Equal(outcome.IsSaved ? "r2" : "r1", state.Revision);
        Assert.Equal("B", state.Profile.Name);
        Assert.True(state.IsDirty);
        Assert.Equal(0, state.Issues.Errors);
        Assert.True(state.Undo());
        Assert.Equal("A", state.Profile.Name);
        Assert.Equal(!outcome.IsSaved, state.IsDirty);
        Assert.True(state.Redo());
        Assert.Equal("B", state.Profile.Name);
        Assert.True(state.IsDirty);
    }

    [Fact]
    public async Task Guardar_desde_el_editor_pide_aprobar_lo_escrito_y_devuelve_lo_aprobado()
    {
        var (session, handler) = Make();
        Load(handler);
        await session.LoadAsync("demo");
        session.State!.Apply(p => ProfileOps.SetName(p, "Otro nombre"));

        handler.Json(HttpStatusCode.OK, Csrf)
            .Json(HttpStatusCode.OK, """{"id":"demo","revision":"r2","issues":[],"approved":[{"path":"/pages/0/keys/1,1/onPress","summary":"Ejecuta en Terminal: ls"}]}""")
            .Json(HttpStatusCode.OK, "[]").Json(HttpStatusCode.OK, "[]");
        var outcome = await session.SaveAsync();

        Assert.Contains("approveEdited=true", handler.Requests.Single(r => r.Method == "PUT").Url);
        Assert.Equal(1, outcome.ApprovedCount);
    }

    [Fact]
    public async Task No_envia_un_perfil_con_errores()
    {
        var (session, handler) = Make();
        Load(handler);
        await session.LoadAsync("demo");
        session.State!.Apply(p => ProfileOps.SetAction(p, ActionPointer.Of(0, ControlRef.Key(1, 1), "onPress"), new UrlOpenAction { Url = "" }));
        var before = handler.Requests.Count;

        var outcome = await session.SaveAsync();

        Assert.Equal(SaveKind.Invalid, outcome.Kind);
        Assert.Equal(before, handler.Requests.Count);
    }

    [Fact]
    public async Task Un_conflicto_no_se_resuelve_solo_y_conserva_los_cambios()
    {
        var (session, handler) = Make();
        Load(handler);
        await session.LoadAsync("demo");
        session.State!.Apply(p => ProfileOps.SetName(p, "Mi version"));

        handler.Json(HttpStatusCode.OK, Csrf).Json(HttpStatusCode.Conflict, """{"error":"El archivo cambió en el disco."}""");
        var outcome = await session.SaveAsync();

        Assert.Equal(SaveKind.Conflict, outcome.Kind);
        Assert.Equal("El archivo cambió en el disco.", session.ConflictMessage);
        Assert.True(session.State.IsDirty);
        Assert.Equal("Mi version", session.State.Profile.Name);
        Assert.Single(handler.Requests, r => r.Method == "PUT");
    }

    [Fact]
    public async Task Sobrescribir_lee_la_revision_nueva_y_guarda_con_ella()
    {
        var (session, handler) = Make();
        Load(handler);
        await session.LoadAsync("demo");
        session.State!.Apply(p => ProfileOps.SetName(p, "Mi version"));
        handler.Json(HttpStatusCode.OK, Csrf).Json(HttpStatusCode.Conflict, """{"error":"cambió"}""");
        await session.SaveAsync();

        handler.Json(HttpStatusCode.OK, Samples.DocumentJson(Samples.Small(), "r-disco"))
            .Json(HttpStatusCode.OK, """{"id":"demo","revision":"r-final","issues":[]}""")
            .Json(HttpStatusCode.OK, "[]").Json(HttpStatusCode.OK, "[]");
        var outcome = await session.OverwriteAsync();

        Assert.True(outcome.IsSaved);
        Assert.Null(session.ConflictMessage);
        var puts = handler.Requests.Where(r => r.Method == "PUT").ToList();
        Assert.Equal(2, puts.Count);
        Assert.Equal("\"r-disco\"", puts[1].Headers["If-Match"]);
        Assert.Contains("Mi version", puts[1].Body);
        Assert.Equal("r-final", session.State.Revision);
        Assert.DoesNotContain("approveEdited", puts[1].Url);
        Assert.Contains("approveEdited=true", puts[0].Url);
    }

    [Fact]
    public void El_aviso_lista_los_primeros_cinco_resumenes_y_cuenta_el_resto()
    {
        var items = Enumerable.Range(1, 7).Select(i => new ReN4.Web.Api.ApprovedAction($"/p/{i}", $"Resumen {i}")).ToList();
        Assert.Equal("Se aprobó 1 acción: Resumen 1.", ApprovedNotice.Format(items.Take(1).ToList()));
        var text = ApprovedNotice.Format(items);
        Assert.StartsWith("Se aprobaron 7 acciones: Resumen 1; Resumen 2;", text);
        Assert.Contains("Resumen 5", text);
        Assert.DoesNotContain("Resumen 6", text);
        Assert.EndsWith("y 2 más.", text);
    }

    [Fact]
    public async Task Recargar_descarta_los_cambios_locales()
    {
        var (session, handler) = Make();
        Load(handler);
        await session.LoadAsync("demo");
        session.State!.Apply(p => ProfileOps.SetName(p, "Cambio"));

        Load(handler, "r5");
        await session.ReloadAsync();

        Assert.False(session.State.IsDirty);
        Assert.Equal("Demo", session.State.Profile.Name);
        Assert.Equal("r5", session.State.Revision);
        Assert.False(session.State.CanUndo);
    }

    [Fact]
    public async Task Un_422_del_servidor_deja_los_problemas_junto_a_sus_campos()
    {
        var (session, handler) = Make();
        Load(handler);
        await session.LoadAsync("demo");
        session.State!.Apply(p => ProfileOps.SetName(p, "Otro"));
        handler.Json(HttpStatusCode.OK, Csrf).Json(HttpStatusCode.UnprocessableEntity,
            """{"error":"El perfil tiene errores y no se guardó.","issues":[{"severity":"Error","path":"/pages/0/keys/1,1/icon/file","code":"asset.missing","message":"No se encontró el archivo."}]}""");

        var outcome = await session.SaveAsync();

        Assert.Equal(SaveKind.Invalid, outcome.Kind);
        Assert.Single(session.State.Issues.At("/pages/0/keys/1,1/icon/file"));
    }

    [Fact]
    public async Task Aprobar_pide_la_ruta_y_vuelve_a_leer_la_lista()
    {
        var (session, handler) = Make();
        Load(handler);
        await session.LoadAsync("demo");
        handler.Json(HttpStatusCode.OK, Csrf)
            .Json(HttpStatusCode.OK, """{"profileId":"demo","path":"/pages/0/keys/1,1/onPress","approved":true}""")
            .Json(HttpStatusCode.OK, """[{"path":"/pages/0/keys/1,1/onPress","pageId":"principal","control":"keys/1,1","slot":"onPress","type":"hotkey","summary":"s","approved":true,"approvable":true}]""");

        var result = await session.SetApprovalAsync("/pages/0/keys/1,1/onPress", approve: true);

        Assert.True(result.IsOk);
        Assert.True(Assert.Single(session.Approvals).Approved);
    }

    private static async Task<(ProfileSession Session, FakeHandler Handler, GifTransfer Transfer)> OpenGifAsync()
    {
        var handler = Load(new FakeHandler()).Json(HttpStatusCode.OK, Csrf);
        var api = new ApiClient(new HttpClient(handler) { BaseAddress = new Uri("http://127.0.0.1:1/") });
        var session = new ProfileSession(api);
        await session.LoadAsync("demo");
        return (session, handler, new GifTransfer(session, api));
    }

    private static FakeHandler DownloadGif(FakeHandler handler) =>
        handler.Json(HttpStatusCode.OK, """{"enabled":true}""").Json(HttpStatusCode.OK, "GIF89a");

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Elegir_B_descarta_A_aunque_termine_despues(bool uploading)
    {
        var (session, handler, transfer) = await OpenGifAsync();
        using var picker = transfer;
        var late = new TaskCompletionSource<HttpResponseMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        if (uploading) DownloadGif(handler);
        else handler.Json(HttpStatusCode.OK, """{"enabled":true}""");
        handler.DelayResponse(late.Task);
        var paths = new List<string>();
        Task Pick(string id) => picker.RunAsync(id, () => { }, path =>
        {
            paths.Add(path);
            return Task.CompletedTask;
        }, Assert.Fail);
        var first = Pick("first");
        Assert.False(first.IsCompleted);
        DownloadGif(handler).Status(HttpStatusCode.NoContent);
        await Pick("second");
        late.SetResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("GIF89a") });
        await first;
        Assert.StartsWith("assets/giphy-second-", Assert.Single(paths));
    }

    [Theory]
    [InlineData("close")]
    [InlineData("undo")]
    [InlineData("reload")]
    [InlineData("page")]
    public async Task Una_subida_tardia_no_aplica_el_GIF_a_otro_borrador(string interruption)
    {
        var (session, handler, transfer) = await OpenGifAsync();
        using var picker = transfer;
        var state = session.State!;
        state.Apply(p => ProfileOps.SetName(p, "Editado"));
        var late = new TaskCompletionSource<HttpResponseMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        DownloadGif(handler).DelayResponse(late.Task);
        var pending = picker.RunAsync("abc", () => { }, _ => throw new InvalidOperationException(), Assert.Fail);
        Assert.False(pending.IsCompleted);
        switch (interruption)
        {
            case "close": picker.Dispose(); break;
            case "undo": state.Undo(); break;
            case "page": state.SelectPage(1); break;
            case "reload": Load(handler); await session.LoadAsync("demo"); break;
        }
        late.SetResult(new HttpResponseMessage(HttpStatusCode.NoContent));
        // The callback would throw if the GIF were applied to the other draft.
        await pending;
    }

    [Fact]
    public async Task Fallar_al_descargar_o_subir_permite_reintentar_sin_cambiar_el_original()
    {
        var (session, handler, transfer) = await OpenGifAsync();
        using var picker = transfer;
        var errors = new List<string>();
        var path = "original.gif";
        Task Pick() => picker.RunAsync("abc", () => { }, file =>
        {
            path = file;
            return Task.CompletedTask;
        }, errors.Add);
        handler.Json(HttpStatusCode.OK, """{"enabled":true}""").Status(HttpStatusCode.Forbidden);
        await Pick();
        DownloadGif(handler).Status(HttpStatusCode.InternalServerError);
        await Pick();
        Assert.Equal(2, errors.Count);
        Assert.Equal("original.gif", path);
        DownloadGif(handler).Status(HttpStatusCode.NoContent);
        await Pick();
        Assert.StartsWith("assets/giphy-abc-", path);
    }

    [Fact]
    public async Task Subir_un_icono_devuelve_una_ruta_que_depende_del_contenido()
    {
        var (session, handler) = Make();
        Load(handler);
        await session.LoadAsync("demo");
        handler.Json(HttpStatusCode.OK, Csrf).Status(HttpStatusCode.NoContent);

        var (path, error) = await session.UploadIconAsync("Mi Logo.PNG", [1, 2, 3]);

        Assert.Null(error);
        Assert.StartsWith("assets/mi-logo-", path);
        Assert.EndsWith(".png", path);
        handler.Status(HttpStatusCode.NoContent);
        var (other, _) = await session.UploadIconAsync("Mi Logo.PNG", [4, 5, 6]);
        Assert.NotEqual(path, other);
    }

    [Fact]
    public async Task Un_archivo_que_no_es_imagen_no_se_sube()
    {
        var (session, handler) = Make();
        Load(handler);
        await session.LoadAsync("demo");
        var before = handler.Requests.Count;
        var (path, error) = await session.UploadIconAsync("virus.exe", [1]);
        Assert.Null(path);
        Assert.NotNull(error);
        Assert.Equal(before, handler.Requests.Count);
    }

    [Fact]
    public void Una_misma_imagen_siempre_tiene_la_misma_ruta_y_otra_imagen_otra()
    {
        var a = IconNaming.PathFor("x.png", [1, 2]);
        Assert.Equal(a, IconNaming.PathFor("x.png", [1, 2]));
        Assert.NotEqual(a, IconNaming.PathFor("x.png", [1, 3]));
        Assert.True(IconNaming.IsGif("assets/a.GIF"));
        Assert.False(IconNaming.IsGif("assets/a.png"));
    }
}

public class LiveStateTests
{
    private static ControlInputEvent Input(string control, ControlInput input, DateTimeOffset at) =>
        new() { At = at, Control = control, Input = input };

    private static LiveState ConnectedDeck(FakeClock clock)
    {
        var live = new LiveState(clock);
        live.SetConnected(true);
        live.SetStatus(new RuntimeStatus
        {
            UserId = "owner",
            ActiveProfileId = "demo",
            ActivePageId = "principal",
            Device = new DeviceStatus { Connection = DeviceConnection.Connected },
        });
        return live;
    }

    [Fact]
    public void Los_giros_acumulan_pasos_por_perilla_hasta_que_vence_la_rafaga()
    {
        var clock = new FakeClock();
        var live = ConnectedDeck(clock);
        var knob = ControlRef.Knob(1);
        live.Apply(Input("knobs/1", ControlInput.RotateRight, clock.GetUtcNow()) with { Count = 3 });
        Assert.Equal(3, live.RotationSteps(knob));
        clock.Advance(TimeSpan.FromMilliseconds(300));
        live.Apply(Input("knobs/1", ControlInput.RotateLeft, clock.GetUtcNow()) with { Count = 2 });
        live.Apply(Input("knobs/2", ControlInput.RotateLeft, clock.GetUtcNow()));
        Assert.Equal(1, live.RotationSteps(knob));
        Assert.Equal(-1, live.RotationSteps(ControlRef.Knob(2)));
        Assert.Equal(LiveState.PulseLength, live.NextExpiration());
        clock.Advance(LiveState.PulseLength);
        // The timer may arrive late when the tab was hidden.
        live.Apply(Input("knobs/1", ControlInput.RotateLeft, clock.GetUtcNow()));
        Assert.Equal(-1, live.RotationSteps(knob));
        live.Apply(Input("knobs/1", ControlInput.Down, clock.GetUtcNow()));
        Assert.Null(live.RotationSteps(knob));
        clock.Advance(LiveState.PulseLength);
        Assert.True(live.Expire());
        Assert.False(live.HasActivity);
        Assert.Equal(Timeout.InfiniteTimeSpan, live.NextExpiration());
    }

    [Theory]
    [InlineData("page")]
    [InlineData("profile")]
    [InlineData("user")]
    [InlineData("usb")]
    public void Cambiar_de_contexto_limpia_teclas_y_giros_pero_conserva_avisos(string change)
    {
        var clock = new FakeClock();
        var live = ConnectedDeck(clock);
        var original = live.Status!;
        live.Notify(NoticeKind.Info, "Aviso");
        live.Apply(Input("keys/1,1", ControlInput.Down, clock.GetUtcNow()));
        live.Apply(Input("knobs/1", ControlInput.RotateRight, clock.GetUtcNow()));
        live.SetStatus(original with { Device = original.Device with { Brightness = 42 } });
        Assert.True(live.IsLit(ControlRef.Key(1, 1)));
        Assert.Equal(LiveState.PulseLength, live.NextExpiration());
        var next = change switch
        {
            "page" => original with { ActivePageId = "otra" },
            "profile" => original with { ActiveProfileId = "otro" },
            "user" => original with { UserId = "otro" },
            _ => original with { Device = original.Device with { Connection = DeviceConnection.Disconnected } },
        };
        live.Apply(new StatusChangedEvent { Status = next, At = clock.GetUtcNow() });
        if (change != "user") Assert.False(live.IsShowing("demo", "principal"));
        Assert.False(live.IsLit(ControlRef.Key(1, 1)));
        Assert.False(live.IsLit(ControlRef.Knob(1)));
        Assert.Null(live.RotationSteps(ControlRef.Knob(1)));
        live.Apply(Input("keys/1,1", ControlInput.Up, clock.GetUtcNow()));
        if (change == "usb") live.Apply(Input("knobs/1", ControlInput.Down, clock.GetUtcNow()));
        live.SetStatus(original);
        Assert.Equal(LiveState.NoticeLifetime, live.NextExpiration());
        Assert.Single(live.Notices);
    }

    [Fact]
    public void Una_tecla_presionada_se_ilumina_hasta_soltarla_y_un_poco_mas()
    {
        var clock = new FakeClock();
        var live = ConnectedDeck(clock);
        live.Apply(Input("keys/1,2", ControlInput.Down, clock.GetUtcNow()));
        Assert.True(live.IsLit(ControlRef.Key(1, 2)));

        clock.Advance(TimeSpan.FromSeconds(3));
        live.Expire();
        Assert.True(live.IsLit(ControlRef.Key(1, 2)));

        live.Apply(Input("keys/1,2", ControlInput.Up, clock.GetUtcNow()));
        Assert.True(live.IsLit(ControlRef.Key(1, 2)));
        clock.Advance(LiveState.PulseLength + TimeSpan.FromMilliseconds(1));
        live.Expire();
        Assert.False(live.IsLit(ControlRef.Key(1, 2)));
    }

    [Theory]
    [InlineData("knobs/1", ControlInput.Down)]
    [InlineData("knobs/3", ControlInput.RotateLeft)]
    [InlineData("strip/zones/2", ControlInput.Tap)]
    [InlineData("strip", ControlInput.SwipeLeft)]
    public void Girar_tocar_o_deslizar_resalta_el_control_un_instante(string control, ControlInput input)
    {
        var clock = new FakeClock();
        var live = ConnectedDeck(clock);
        live.Apply(Input(control, input, clock.GetUtcNow()));
        Assert.True(ControlRef.TryParse(control, out var parsed));
        Assert.True(live.IsLit(parsed));
        clock.Advance(TimeSpan.FromSeconds(1));
        live.Expire();
        Assert.False(live.IsLit(parsed));
    }

    [Fact]
    public void Un_control_desconocido_se_ignora()
    {
        var live = ConnectedDeck(new FakeClock());
        live.Apply(Input("raro/9", ControlInput.Down, DateTimeOffset.UnixEpoch));
        Assert.False(live.HasActivity);
    }

    [Fact]
    public void Las_acciones_bloqueadas_y_fallidas_avisan_pero_las_correctas_no()
    {
        var clock = new FakeClock();
        var live = new LiveState(clock);
        ActionRunEvent Run(ActionOutcome outcome, string? message = null) => new()
        {
            At = clock.GetUtcNow(), ProfileId = "demo", ActionPointer = "/pages/0/keys/1,2/onPress", ActionType = "hotkey", Outcome = outcome, Message = message,
        };

        live.Apply(Run(ActionOutcome.Succeeded));
        live.Apply(Run(ActionOutcome.Cancelled));
        Assert.Empty(live.Notices);

        live.Apply(Run(ActionOutcome.Blocked, "Falta aprobar la acción."));
        live.Apply(Run(ActionOutcome.Failed, "No se pudo."));
        live.Apply(Run(ActionOutcome.TimedOut));

        Assert.Equal([NoticeKind.Warning, NoticeKind.Error, NoticeKind.Error], live.Notices.Select(n => n.Kind));
        Assert.Contains("Tecla 1,2", live.Notices[0].Text);
        Assert.Contains("Falta aprobar", live.Notices[0].Text);
    }

    [Fact]
    public void Los_avisos_vencen_y_se_pueden_cerrar()
    {
        var clock = new FakeClock();
        var live = new LiveState(clock);
        live.Notify(NoticeKind.Info, "uno");
        live.Notify(NoticeKind.Info, "dos");
        live.Dismiss(live.Notices[0].Id);
        Assert.Single(live.Notices);
        clock.Advance(LiveState.NoticeLifetime + TimeSpan.FromSeconds(1));
        live.Expire();
        Assert.Empty(live.Notices);
    }

    [Fact]
    public void Solo_se_guardan_los_ultimos_avisos()
    {
        var live = new LiveState(new FakeClock());
        for (var i = 0; i < 20; i++) live.Notify(NoticeKind.Info, $"n{i}");
        Assert.Equal(5, live.Notices.Count);
        Assert.Equal("n19", live.Notices[^1].Text);
    }

    [Fact]
    public void El_estado_del_equipo_llega_con_el_evento_status()
    {
        var live = new LiveState(new FakeClock());
        live.SetConnected(true);
        Assert.False(live.DeviceConnected);
        live.Apply(new StatusChangedEvent
        {
            At = DateTimeOffset.UnixEpoch,
            Status = new RuntimeStatus
            {
                UserId = "owner",
                Device = new DeviceStatus { Connection = DeviceConnection.Connected, Brightness = 60 },
                ActiveProfileId = "demo",
                ActivePageId = "principal",
            },
        });
        Assert.True(live.DeviceConnected);
        Assert.True(live.IsShowing("demo", "principal"));
        Assert.False(live.IsShowing("demo", "otra"));
        Assert.False(live.IsShowing("otro", null));
    }

    [Fact]
    public void Recuerda_la_ultima_revision_que_cargo_el_motor_de_cada_perfil()
    {
        var live = new LiveState(new FakeClock());
        live.Apply(new ProfileReloadedEvent { At = DateTimeOffset.UnixEpoch, ProfileId = "demo", Revision = "r7" });
        Assert.Equal("r7", live.ReloadedRevision("demo"));
        Assert.Null(live.ReloadedRevision("otro"));
    }

    [Fact]
    public void Un_archivo_con_errores_avisa_que_sigue_la_version_anterior()
    {
        var live = new LiveState(new FakeClock());
        live.Apply(new ProfileReloadedEvent { At = DateTimeOffset.UnixEpoch, ProfileId = "demo", KeptPrevious = true });
        Assert.Contains("última versión válida", live.Notices.Single().Text);
    }

    [Fact]
    public void Al_perder_la_conexion_se_apagan_los_resaltados()
    {
        var clock = new FakeClock();
        var live = ConnectedDeck(clock);
        var status = live.Status!;
        live.Apply(Input("keys/1,1", ControlInput.Down, clock.GetUtcNow()));
        Assert.True(live.IsLit(ControlRef.Key(1, 1)));
        live.SetConnected(false);
        Assert.False(live.IsLit(ControlRef.Key(1, 1)));
        live.SetConnected(true);
        live.Apply(Input("keys/1,1", ControlInput.Down, clock.GetUtcNow()));
        Assert.False(live.IsShowing("demo", "principal"));
        live.SetStatus(status);
        Assert.False(live.IsLit(ControlRef.Key(1, 1)));
    }

    [Fact]
    public void Los_eventos_del_servidor_se_leen_con_el_discriminador_kind()
    {
        const string json = """{"kind":"input","at":"2026-01-01T00:00:00+00:00","control":"knobs/2","input":"RotateRight","count":2}""";
        var parsed = System.Text.Json.JsonSerializer.Deserialize(json, RuntimeJsonContext.Default.RuntimeEvent);
        var input = Assert.IsType<ControlInputEvent>(parsed);
        Assert.Equal(ControlInput.RotateRight, input.Input);
        Assert.Equal(2, input.Count);
    }

    [Fact]
    public void La_direccion_del_socket_sale_de_la_del_editor()
    {
        Assert.Equal("ws://127.0.0.1:47821/api/events", LiveConnection.EventsUri(new Uri("http://127.0.0.1:47821/perfil/demo?x=1")).ToString());
        Assert.Equal("wss://localhost:9/api/events", LiveConnection.EventsUri(new Uri("https://localhost:9/")).ToString());
    }
}

public class PreviewAndDescriberTests
{
    [Fact]
    public void Sin_estilo_la_tecla_es_negra_con_el_titulo_blanco_abajo()
    {
        var preview = KeyPreview.ForKey(new KeySpec { Title = "Hola" });
        Assert.Equal("#000000", preview.BackgroundFrom);
        Assert.Null(preview.BackgroundTo);
        Assert.Equal("#FFFFFF", preview.TitleColor);
        Assert.Equal(18, preview.TitleSize);
        var line = Assert.Single(preview.Title);
        Assert.True(line.Y > 80);
    }

    [Fact]
    public void Una_tecla_vacia_no_dibuja_titulo()
    {
        Assert.Empty(KeyPreview.ForKey(null).Title);
        Assert.Empty(KeyPreview.ForKey(new KeySpec { Title = "x", Style = new KeyStyle { ShowTitle = false } }).Title);
    }

    [Fact]
    public void El_degradado_y_el_color_del_titulo_se_respetan()
    {
        var preview = KeyPreview.ForKey(new KeySpec
        {
            Title = "T",
            Style = new KeyStyle { Background = new BackgroundSpec { From = "#1b2a41", To = "#324a5f" }, TitleColor = "#ff0000" },
        });
        Assert.Equal("#1B2A41", preview.BackgroundFrom);
        Assert.Equal("#324A5F", preview.BackgroundTo);
        Assert.Equal("#FF0000", preview.TitleColor);
    }

    [Fact]
    public void Un_color_roto_vuelve_al_valor_por_defecto()
    {
        var preview = KeyPreview.ForKey(new KeySpec { Title = "T", Style = new KeyStyle { Background = new BackgroundSpec { Color = "rojo" }, TitleColor = "#12" } });
        Assert.Equal("#000000", preview.BackgroundFrom);
        Assert.Equal("#FFFFFF", preview.TitleColor);
    }

    [Theory]
    [InlineData("top")]
    [InlineData("middle")]
    [InlineData("bottom")]
    public void La_posicion_del_titulo_mueve_la_linea(string position)
    {
        var y = KeyPreview.ForKey(new KeySpec { Title = "T", Style = new KeyStyle { TitlePosition = position } }).Title[0].Y;
        Assert.Equal(position switch { "top" => true, _ => false }, y < 35);
        Assert.Equal(position == "bottom", y > 80);
    }

    [Fact]
    public void Un_titulo_largo_se_parte_en_dos_lineas_o_se_achica()
    {
        var preview = KeyPreview.ForKey(new KeySpec { Title = "Abrir el editor de código" });
        Assert.True(preview.Title.Count <= 2);
        Assert.True(preview.TitleSize <= 18);
    }

    [Fact]
    public void Un_titulo_imposible_termina_con_puntos_suspensivos()
    {
        var preview = KeyPreview.ForKey(new KeySpec { Title = new string('x', 80) });
        Assert.True(preview.Title.Count <= 2);
        Assert.EndsWith("…", preview.Title[^1].Text);
    }

    [Fact]
    public void Zone_symbols_respect_custom_images_states_and_mixed_rotations()
    {
        var dial = new KnobSpec { OnRotateLeft = new AudioVolumeAction { Step = -5 } };
        Assert.Equal("Volumen", KeyPreview.ForZone(dial).Symbol?.Name);
        Assert.Null(KeyPreview.ForZone(dial with { Icon = new IconSpec { File = "assets/v.png" } }).Symbol);
        Assert.Null(KeyPreview.ForZone(dial with { Icon = new IconSpec { GiphyId = "example" } }).Symbol);
        Assert.Null(KeyPreview.ForZone(dial with { States = [new(), new()] }).Symbol);
        Assert.Null(KeyPreview.ForZone(dial with { OnRotateRight = new PageNextAction() }).Symbol);
        Assert.Null(KeyPreview.ForZone(null).Symbol);
    }

    [Fact]
    public void La_zona_usa_el_titulo_y_el_icono_de_la_perilla()
    {
        var preview = KeyPreview.ForZone(new KnobSpec { Title = "Volumen", Icon = new IconSpec { File = "assets/v.png", Fit = "cover" } });
        Assert.Equal(176, preview.Width);
        Assert.Equal("assets/v.png", preview.IconFile);
        Assert.True(preview.IconCover);
        Assert.Equal("Volumen", preview.Title[0].Text);
    }

    [Theory]
    [InlineData("cmd+shift+4", true, false, false, true, "4")]
    [InlineData("Command+Option+K", true, false, true, false, "K")]
    [InlineData("ctrl+space", false, true, false, false, "space")]
    [InlineData("", false, false, false, false, "")]
    public void El_atajo_se_separa_en_modificadores_y_tecla(string text, bool cmd, bool ctrl, bool alt, bool shift, string key)
    {
        var parts = HotkeyParts.Parse(text);
        Assert.Equal((cmd, ctrl, alt, shift, key), (parts.Cmd, parts.Ctrl, parts.Alt, parts.Shift, parts.Key));
    }

    [Fact]
    public void El_atajo_se_arma_en_un_orden_estable_y_pasa_la_validacion()
    {
        var text = new HotkeyParts(true, true, false, true, false, "4").Format();
        Assert.Equal("ctrl+shift+cmd+4", text);
        Assert.Empty(ReN4.Core.Validation.ProfileValidator.Validate(
            Samples.Small() with { Pages = [new Page { Id = "p", Keys = new Dictionary<string, KeySpec> { ["1,1"] = new() { OnPress = new HotkeyAction { Keys = text } } } }] }));
    }

    [Fact]
    public void El_detalle_de_una_accion_muestra_programa_argumentos_y_carpeta_con_el_valor_de_las_variables()
    {
        var action = new ProcessRunAction
        {
            Executable = "/usr/bin/env",
            Args = ["dotnet", "test", "mi proyecto"],
            WorkingDirectory = "${repo}",
        };
        var details = ActionDescriber.Details(action, new Dictionary<string, string> { ["repo"] = "~/api" });
        Assert.Equal("/usr/bin/env", details.Single(d => d.Label == "Programa").Value);
        Assert.Equal("dotnet  test  \"mi proyecto\"", details.Single(d => d.Label == "Argumentos").Value);
        Assert.Contains("${repo} = ~/api", details.Single(d => d.Label == "Carpeta de trabajo").Value);
    }

    [Fact]
    public void Una_variable_sin_definir_se_nota_en_el_detalle()
    {
        var details = ActionDescriber.Details(new TerminalRunAction { Command = "cd ${nada}" }, null);
        Assert.Contains("sin definir", details[0].Value);
    }

    [Fact]
    public void El_detalle_de_una_secuencia_lista_sus_pasos()
    {
        var details = ActionDescriber.Details(
            new SequenceAction { Steps = [new UrlOpenAction { Url = "https://example.com" }, new HotkeyAction { Keys = "cmd+l" }] }, null);
        Assert.Contains(details, d => d.Label == "Paso 1");
        Assert.Contains(details, d => d.Label == "Paso 2");
        Assert.Contains(details, d => d.Value == "cmd+l");
    }

    [Fact]
    public void Los_titulos_resumen_estan_en_espanol()
    {
        Assert.Equal("Sin acción", ActionDescriber.Title(null));
        Assert.StartsWith("Atajo", ActionDescriber.Title(new HotkeyAction { Keys = "cmd+c" }));
        Assert.Equal("Secuencia de 2 paso(s)", ActionDescriber.Title(new SequenceAction { Steps = [new PageNextAction(), new PageNextAction()] }));
    }
}
