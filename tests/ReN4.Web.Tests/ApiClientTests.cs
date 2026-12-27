using System.Net;
using System.Text.Json;
using ReN4.Core.Json;
using ReN4.Web.Api;

namespace ReN4.Web.Tests;

public class ApiClientTests
{
    private const string Session = """{"userId":"owner","displayName":"Yo","csrfToken":"tok123","port":47821,"version":"0.1.0"}""";

    private static (ApiClient Client, FakeHandler Handler) Make()
    {
        var handler = new FakeHandler();
        return (new ApiClient(new HttpClient(handler) { BaseAddress = new Uri("http://127.0.0.1:47821/") }), handler);
    }

    [Fact]
    public async Task Lee_la_sesion_y_guarda_el_token_csrf()
    {
        var (api, handler) = Make();
        handler.Json(HttpStatusCode.OK, Session);
        var result = await api.GetSessionAsync();
        Assert.True(result.IsOk);
        Assert.Equal("tok123", result.Value!.CsrfToken);
        Assert.Equal("owner", result.Value.UserId);
    }

    [Fact]
    public async Task Las_lecturas_no_llevan_token_csrf()
    {
        var (api, handler) = Make();
        handler.Json(HttpStatusCode.OK, "[]");
        await api.GetProfilesAsync();
        Assert.Single(handler.Requests);
        Assert.False(handler.Requests[0].Headers.ContainsKey(ApiClient.CsrfHeader));
    }

    [Fact]
    public async Task Cada_cambio_lleva_el_token_csrf_y_pide_la_sesion_una_sola_vez()
    {
        var (api, handler) = Make();
        handler.Json(HttpStatusCode.OK, Session)
            .Json(HttpStatusCode.OK, """{"profileId":"a","path":"/p","approved":true}""")
            .Json(HttpStatusCode.OK, """{"profileId":"a","path":"/p","approved":false}""");

        await api.ApproveAsync("a", "/p");
        await api.RevokeAsync("a", "/p");

        Assert.Equal(["GET /api/session", "POST /api/approvals", "DELETE /api/approvals"], handler.Requests.Select(r => $"{r.Method} {new Uri(r.Url).AbsolutePath}"));
        Assert.Equal("tok123", handler.Requests[1].Headers[ApiClient.CsrfHeader]);
        Assert.Equal("tok123", handler.Requests[2].Headers[ApiClient.CsrfHeader]);
        Assert.Contains("\"profileId\":\"a\"", handler.Requests[1].Body);
    }

    [Fact]
    public async Task Guardar_envia_if_match_con_la_revision_y_el_perfil_en_json()
    {
        var (api, handler) = Make();
        handler.Json(HttpStatusCode.OK, Session).Json(HttpStatusCode.OK, """{"id":"demo","revision":"nueva","issues":[]}""");

        var result = await api.SaveProfileAsync("demo", Samples.Small(), "abc123");

        Assert.True(result.IsOk);
        Assert.Equal("nueva", result.Value!.Revision);
        var put = handler.Requests[1];
        Assert.Equal("PUT", put.Method);
        Assert.Equal("\"abc123\"", put.Headers["If-Match"]);
        Assert.Equal("demo", JsonDocument.Parse(put.Body!).RootElement.GetProperty("id").GetString());
    }

    [Fact]
    public async Task El_cuerpo_guardado_se_puede_leer_otra_vez_con_el_nucleo()
    {
        var (api, handler) = Make();
        handler.Json(HttpStatusCode.OK, Session).Json(HttpStatusCode.OK, """{"id":"demo","revision":"r","issues":[]}""");
        var profile = Samples.Small();
        await api.SaveProfileAsync("demo", profile, "r0");
        var back = ProfileJson.Deserialize(handler.Requests[1].Body!)!;
        Assert.Equal(ProfileJson.Serialize(profile), ProfileJson.Serialize(back));
    }

    [Fact]
    public async Task Un_409_se_informa_como_conflicto_con_el_mensaje_del_servidor()
    {
        var (api, handler) = Make();
        handler.Json(HttpStatusCode.OK, Session)
            .Json(HttpStatusCode.Conflict, """{"error":"El archivo cambió en el disco."}""");
        var result = await api.SaveProfileAsync("demo", Samples.Small(), "viejo");
        Assert.Equal(ApiStatus.Conflict, result.Status);
        Assert.Equal("El archivo cambió en el disco.", result.Message);
    }

    [Fact]
    public async Task Un_422_trae_los_problemas_con_su_ruta()
    {
        var (api, handler) = Make();
        handler.Json(HttpStatusCode.OK, Session).Json(
            HttpStatusCode.UnprocessableEntity,
            """{"error":"El perfil tiene errores y no se guardó.","issues":[{"severity":"Error","path":"/pages/0/keys/9,9","code":"key.out-of-range","message":"fuera"}]}""");
        var result = await api.SaveProfileAsync("demo", Samples.Small(), "r");
        Assert.Equal(ApiStatus.Invalid, result.Status);
        var issue = Assert.Single(result.Issues!);
        Assert.Equal("/pages/0/keys/9,9", issue.Path);
        Assert.Equal(ReN4.Core.Validation.IssueSeverity.Error, issue.Severity);
    }

    [Fact]
    public async Task Un_401_pide_ejecutar_ren4_open()
    {
        var (api, handler) = Make();
        handler.Json(HttpStatusCode.Unauthorized, """{"error":"No hay una sesión iniciada. Ejecuta \"ren4 open\" para abrir el editor."}""");
        var result = await api.GetProfilesAsync();
        Assert.Equal(ApiStatus.Unauthorized, result.Status);
        Assert.Contains("ren4 open", result.Message);
    }

    [Fact]
    public async Task Un_401_sin_cuerpo_igual_dice_que_hay_que_abrir_con_ren4_open()
    {
        var (api, handler) = Make();
        handler.Status(HttpStatusCode.Unauthorized);
        var result = await api.GetStatusAsync();
        Assert.Equal(ApiStatus.Unauthorized, result.Status);
        Assert.Contains("ren4 open", result.Message);
    }

    [Fact]
    public async Task Sin_sesion_los_cambios_ni_se_envian()
    {
        var (api, handler) = Make();
        handler.Json(HttpStatusCode.Unauthorized, """{"error":"sin sesión"}""");
        var result = await api.DeleteProfileAsync("demo");
        Assert.Equal(ApiStatus.Unauthorized, result.Status);
        Assert.Single(handler.Requests);
    }

    [Fact]
    public async Task Si_ren4_no_responde_no_se_lanza_una_excepcion()
    {
        var (api, _) = Make();
        var result = await api.GetProfilesAsync();
        Assert.Equal(ApiStatus.Unreachable, result.Status);
        Assert.Contains("ren4", result.Message);
    }

    [Fact]
    public async Task Una_respuesta_rota_es_un_fallo_y_no_una_excepcion()
    {
        var (api, handler) = Make();
        handler.Json(HttpStatusCode.OK, "{ no es json");
        var result = await api.GetStatusAsync();
        Assert.Equal(ApiStatus.Failed, result.Status);
    }

    [Fact]
    public async Task Lee_un_perfil_con_su_estado_y_revision()
    {
        var (api, handler) = Make();
        handler.Json(HttpStatusCode.OK, Samples.DocumentJson(Samples.Small(), "r7", "usingLastValid"));
        var result = await api.GetProfileAsync("demo");
        Assert.True(result.IsOk);
        Assert.Equal("usingLastValid", result.Value!.Status);
        Assert.Equal("r7", result.Value.Revision);
        Assert.NotNull(result.Value.Profile);
    }

    [Fact]
    public async Task Lee_la_lista_de_perfiles_con_aprobaciones_pendientes()
    {
        var (api, handler) = Make();
        handler.Json(HttpStatusCode.OK, """[{"id":"a","name":"A","revision":"r","errors":0,"warnings":1,"pendingApprovals":3}]""");
        var result = await api.GetProfilesAsync();
        var summary = Assert.Single(result.Value!);
        Assert.Equal(3, summary.PendingApprovals);
        Assert.Equal(1, summary.Warnings);
    }

    [Fact]
    public async Task Lee_el_estado_del_equipo()
    {
        var (api, handler) = Make();
        handler.Json(HttpStatusCode.OK, """{"userId":"owner","device":{"connection":"Connected","modelName":"N4E","brightness":70},"activeProfileId":"a","profiles":[]}""");
        var result = await api.GetStatusAsync();
        Assert.Equal(ReN4.Core.Runtime.DeviceConnection.Connected, result.Value!.Device.Connection);
        Assert.Equal(70, result.Value.Device.Brightness);
        Assert.Equal("a", result.Value.ActiveProfileId);
    }

    [Fact]
    public async Task Subir_una_imagen_usa_put_sobre_la_ruta_del_perfil()
    {
        var (api, handler) = Make();
        handler.Json(HttpStatusCode.OK, Session).Status(HttpStatusCode.NoContent);
        var result = await api.UploadAssetAsync("demo", "assets/mi icono-1.png", [1, 2, 3]);
        Assert.True(result.IsOk);
        Assert.Equal("PUT", handler.Requests[1].Method);
        Assert.Equal("/api/profiles/demo/assets/assets/mi%20icono-1.png", new Uri(handler.Requests[1].Url).AbsolutePath);
        Assert.Equal("tok123", handler.Requests[1].Headers[ApiClient.CsrfHeader]);
    }

    [Fact]
    public void La_direccion_de_una_imagen_escapa_cada_segmento_y_tiene_una_quieta()
    {
        Assert.Equal("/api/profiles/demo/assets/assets/a%20b.png", ApiClient.AssetUrl("demo", "assets/a b.png"));
        Assert.Equal("/api/profiles/demo/assets/assets/a.gif?still=true", ApiClient.AssetStillUrl("demo", "assets/a.gif"));
    }

    [Fact]
    public async Task Probar_una_accion_envia_el_puntero_json()
    {
        var (api, handler) = Make();
        handler.Json(HttpStatusCode.OK, Session).Json(HttpStatusCode.OK, """{"ok":true}""");
        var result = await api.TestActionAsync("demo", "/pages/0/keys/1,1/onPress");
        Assert.True(result.Value!.Ok);
        Assert.Contains("\"pointer\":\"/pages/0/keys/1,1/onPress\"", handler.Requests[1].Body);
        Assert.Equal("/api/profiles/demo/test-action", new Uri(handler.Requests[1].Url).AbsolutePath);
    }

    [Fact]
    public async Task Un_comando_que_el_equipo_rechaza_vuelve_como_conflicto()
    {
        var (api, handler) = Make();
        handler.Json(HttpStatusCode.OK, Session).Json(HttpStatusCode.Conflict, """{"error":"El equipo no está conectado."}""");
        var result = await api.ActivateProfileAsync("demo");
        Assert.Equal(ApiStatus.Conflict, result.Status);
        Assert.Equal("El equipo no está conectado.", result.Message);
    }

    [Fact]
    public async Task Importar_streamdock_envia_la_ruta_y_la_opcion()
    {
        var (api, handler) = Make();
        handler.Json(HttpStatusCode.OK, Session).Json(HttpStatusCode.OK,
            """{"success":true,"profiles":[{"sourceId":"X","id":"x","name":"X","renamed":false}],"sensitiveActions":2,"messages":[],"actions":{"converted":5,"convertedWithWarning":1,"unsupported":2,"ignored":0},"summary":"ok"}""");
        var result = await api.ImportStreamDockAsync("/tmp/perfiles", reflow: false);
        Assert.True(result.Value!.Success);
        Assert.Equal(2, result.Value.SensitiveActions);
        Assert.Equal(5, result.Value.Actions!.Converted);
        Assert.Contains("\"reflow\":false", handler.Requests[1].Body);
        Assert.Contains("\"path\":\"/tmp/perfiles\"", handler.Requests[1].Body);
    }

    [Fact]
    public async Task Importar_streamdock_envia_los_perfiles_elegidos_y_replace_y_lee_el_respaldo()
    {
        var (api, handler) = Make();
        handler.Json(HttpStatusCode.OK, Session).Json(HttpStatusCode.OK,
            """{"success":true,"profiles":[{"sourceId":"a1","id":"x","name":"X","renamed":false,"replaced":true,"actions":{"converted":3,"convertedWithWarning":0,"unsupported":1,"ignored":0}}],"sensitiveActions":0,"messages":[],"summary":"ok","backup":"backups/importacion-2026-12-14-101500.ren4"}""");

        var result = await api.ImportStreamDockAsync("/tmp/perfiles", reflow: true, profiles: ["a1", "b2"], replace: true);

        Assert.Contains("\"profiles\":[\"a1\",\"b2\"]", handler.Requests[1].Body);
        Assert.Contains("\"replace\":true", handler.Requests[1].Body);
        Assert.True(result.Value!.Profiles[0].Replaced);
        Assert.Equal(1, result.Value.Profiles[0].Actions!.Unsupported);
        Assert.Equal("backups/importacion-2026-12-14-101500.ren4", result.Value.Backup);
    }

    [Fact]
    public async Task Analizar_streamdock_envia_la_ruta_y_lee_los_candidatos()
    {
        var (api, handler) = Make();
        handler.Json(HttpStatusCode.OK, Session).Json(HttpStatusCode.OK,
            """{"success":true,"candidates":[{"sourceId":"a1","name":"Mi N4E","deviceType":"MBox-N4E","deviceName":"N4E","isN4Family":true,"pages":2,"keys":10,"knobs":4,"apps":["Safari"],"assignedToN4E":true,"connected":false}],"messages":[]}""");

        var result = await api.AnalyzeStreamDockAsync("~/perfiles");

        Assert.EndsWith("/api/import/streamdock/analyze", handler.Requests[1].Url);
        Assert.Contains("\"path\":\"~/perfiles\"", handler.Requests[1].Body);
        var candidate = Assert.Single(result.Value!.Candidates);
        Assert.True(candidate.AssignedToN4E);
        Assert.False(candidate.Connected);
        Assert.Equal(["Safari"], candidate.Apps);
    }

    [Fact]
    public async Task Importar_un_paquete_sube_el_zip_como_cuerpo()
    {
        var (api, handler) = Make();
        handler.Json(HttpStatusCode.OK, Session).Json(HttpStatusCode.OK,
            """{"success":false,"profiles":[],"sensitiveActions":0,"messages":[{"severity":"error","code":"zip.invalid","text":"No es un ZIP."}],"summary":""}""");
        using var stream = new MemoryStream([80, 75, 3, 4]);
        var result = await api.ImportRen4Async(stream);
        Assert.False(result.Value!.Success);
        Assert.Equal("zip.invalid", result.Value.Messages[0].Code);
        Assert.Equal("POST", handler.Requests[1].Method);
    }

    [Fact]
    public async Task Duplicar_envia_el_id_y_el_nombre_nuevos()
    {
        var (api, handler) = Make();
        handler.Json(HttpStatusCode.OK, Session).Json(HttpStatusCode.Created, """{"id":"demo-2","revision":"r","issues":[]}""");
        var result = await api.DuplicateProfileAsync("demo", "demo-2", "Demo (copia)");
        Assert.Equal("demo-2", result.Value!.Id);
        Assert.Equal("/api/profiles/demo/duplicate", new Uri(handler.Requests[1].Url).AbsolutePath);
        Assert.Contains("\"name\":\"Demo (copia)\"", handler.Requests[1].Body);
    }

    [Fact]
    public void Las_direcciones_de_exportar_son_enlaces_normales()
    {
        Assert.Equal("/api/profiles/demo/export", ApiClient.ExportUrl("demo"));
        Assert.Equal("/api/export", ApiClient.ExportAllUrl);
    }
}
