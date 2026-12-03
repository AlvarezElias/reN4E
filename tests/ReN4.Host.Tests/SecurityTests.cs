using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using ReN4.Core.Runtime;

namespace ReN4.Host.Tests;

public class SecurityTests
{
    private static HttpRequestMessage Request(string path, Action<HttpRequestMessage>? tweak = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, path);
        tweak?.Invoke(request);
        return request;
    }

    [Fact]
    public async Task Host_distinto_se_rechaza_con_421()
    {
        await using var host = await TestHost.StartAsync();
        using var request = Request("/", r => r.Headers.Host = "evil.example");
        using var response = await host.Http.SendAsync(request);
        Assert.Equal((HttpStatusCode)421, response.StatusCode);
    }

    [Fact]
    public async Task Host_con_otro_puerto_se_rechaza_con_421()
    {
        await using var host = await TestHost.StartAsync();
        using var request = Request("/api/status", r => r.Headers.Host = $"127.0.0.1:{host.Port + 1}");
        using var response = await host.Http.SendAsync(request);
        Assert.Equal((HttpStatusCode)421, response.StatusCode);
    }

    [Fact]
    public async Task Host_localhost_con_el_puerto_correcto_se_acepta()
    {
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();
        using var request = Request("/api/status", r =>
        {
            r.Headers.Host = $"localhost:{host.Port}";
            r.Headers.Add("Cookie", client.Cookie);
        });
        using var response = await host.Http.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Origin_ajeno_se_rechaza_incluso_en_get()
    {
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();
        using var request = Request("/api/status", r =>
        {
            r.Headers.Add("Origin", "http://evil.example");
            r.Headers.Add("Cookie", client.Cookie);
        });
        using var response = await host.Http.SendAsync(request);
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Origin_de_otro_puerto_de_localhost_se_rechaza()
    {
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/approvals");
        request.Headers.Add("Origin", $"http://localhost:{host.Port + 1}");
        request.Headers.Add("Cookie", client.Cookie);
        request.Headers.Add("X-ReN4-CSRF", client.Csrf);
        request.Content = ApiClient.Json("{}");
        using var response = await host.Http.SendAsync(request);
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Escritura_sin_Origin_se_rechaza()
    {
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();
        using var response = await client.SendAsync(HttpMethod.Post, "/api/profiles", ApiClient.Json(Profiles.Plain()), origin: false);
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.False(Directory.Exists(Path.Combine(host.ProfilesDirectory, "demo")));
    }

    [Fact]
    public async Task Sin_cookie_la_api_responde_401()
    {
        await using var host = await TestHost.StartAsync();
        using var response = await host.Http.GetAsync("/api/status");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        var body = await ApiClient.ReadAsync(response);
        Assert.Contains("ren4 open", body.GetProperty("error").GetString());
    }

    [Fact]
    public async Task Cookie_inventada_responde_401()
    {
        await using var host = await TestHost.StartAsync();
        using var request = Request("/api/status", r => r.Headers.Add("Cookie", "ren4_session=inventada"));
        using var response = await host.Http.SendAsync(request);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Codigo_de_un_solo_uso_inicia_sesion_con_cookie_HttpOnly_y_SameSite_Strict()
    {
        await using var host = await TestHost.StartAsync();
        var code = await host.IssueCodeAsync();
        using var response = await host.Http.GetAsync($"/auth?code={code}");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/", response.Headers.Location!.OriginalString);
        var cookie = response.Headers.GetValues("Set-Cookie").Single();
        Assert.StartsWith("ren4_session=", cookie);
        Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=strict", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(code, cookie);
    }

    [Fact]
    public async Task Codigo_reutilizado_se_rechaza()
    {
        await using var host = await TestHost.StartAsync();
        var code = await host.IssueCodeAsync();
        using var first = await host.Http.GetAsync($"/auth?code={code}");
        using var second = await host.Http.GetAsync($"/auth?code={code}");
        Assert.Equal(HttpStatusCode.Redirect, first.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, second.StatusCode);
        Assert.False(second.Headers.Contains("Set-Cookie"));
    }

    [Fact]
    public async Task Codigo_vencido_se_rechaza_pasados_60_segundos()
    {
        await using var host = await TestHost.StartAsync();
        var code = await host.IssueCodeAsync();
        host.Clock.Advance(TimeSpan.FromSeconds(61));
        using var response = await host.Http.GetAsync($"/auth?code={code}");
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Codigo_aun_vigente_a_los_59_segundos_funciona()
    {
        await using var host = await TestHost.StartAsync();
        var code = await host.IssueCodeAsync();
        host.Clock.Advance(TimeSpan.FromSeconds(59));
        using var response = await host.Http.GetAsync($"/auth?code={code}");
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
    }

    [Fact]
    public async Task Codigo_inventado_se_rechaza()
    {
        await using var host = await TestHost.StartAsync();
        using var response = await host.Http.GetAsync("/auth?code=inventado");
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Pedir_codigo_con_secreto_incorrecto_responde_401()
    {
        await using var host = await TestHost.StartAsync();
        using var content = ApiClient.Json("""{ "secret": "no-es-el-secreto" }""");
        using var response = await host.Http.PostAsync("/auth/code", content);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Pedir_codigo_desde_una_pagina_web_con_otro_origen_se_rechaza_aunque_tenga_el_secreto()
    {
        await using var host = await TestHost.StartAsync();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/auth/code")
        {
            Content = ApiClient.Json($$"""{ "secret": "{{host.Host.Secret}}" }"""),
        };
        request.Headers.Add("Origin", "http://evil.example");
        using var response = await host.Http.SendAsync(request);
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Escritura_sin_token_CSRF_se_rechaza()
    {
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();
        using var response = await client.SendAsync(HttpMethod.Post, "/api/profiles", ApiClient.Json(Profiles.Plain()), csrfToken: null);
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Contains("CSRF", (await ApiClient.ReadAsync(response)).GetProperty("error").GetString());
        Assert.False(Directory.Exists(Path.Combine(host.ProfilesDirectory, "demo")));
    }

    [Fact]
    public async Task Escritura_con_token_CSRF_equivocado_se_rechaza()
    {
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();
        using var response = await client.SendAsync(HttpMethod.Post, "/api/profiles", ApiClient.Json(Profiles.Plain()), csrfToken: "otro-token");
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Escritura_con_sesion_origen_y_CSRF_correctos_funciona()
    {
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();
        using var response = await client.SendAsync(HttpMethod.Post, "/api/profiles", ApiClient.Json(Profiles.Plain()));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Fact]
    public async Task Lectura_no_exige_CSRF()
    {
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();
        using var response = await client.SendAsync(HttpMethod.Get, "/api/profiles", csrfToken: null);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Cabeceras_de_seguridad_en_la_api_y_en_los_archivos_estaticos()
    {
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();

        using var api = await client.GetAsync("/api/session");
        Assert.Equal("no-store", api.Headers.CacheControl?.ToString());
        Assert.Equal("nosniff", api.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal("no-referrer", api.Headers.GetValues("Referrer-Policy").Single());

        using var page = await host.Http.GetAsync("/");
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        var csp = page.Headers.GetValues("Content-Security-Policy").Single();
        Assert.Contains("'wasm-unsafe-eval'", csp);
        Assert.Contains("default-src 'self'", csp);
        Assert.Contains("frame-ancestors 'none'", csp);
        Assert.DoesNotContain("http://", csp.Replace($"ws://127.0.0.1:{host.Port}", ""));
        Assert.Equal("nosniff", page.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.False(page.Headers.Contains("Server"));
    }

    [Fact]
    public async Task No_se_habilita_CORS()
    {
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();
        using var response = await client.GetAsync("/api/status");
        Assert.False(response.Headers.Contains("Access-Control-Allow-Origin"));
    }

    [Fact]
    public async Task La_pagina_provisoria_se_sirve_sin_sesion()
    {
        await using var host = await TestHost.StartAsync();
        using var response = await host.Http.GetAsync("/");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("reN4", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Ruta_de_api_desconocida_responde_404_en_json()
    {
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();
        using var response = await client.GetAsync("/api/no-existe");
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Contains("error", (await ApiClient.ReadAsync(response)).EnumerateObject().Select(p => p.Name));
    }

    [Fact]
    public async Task El_servidor_solo_escucha_en_127_0_0_1()
    {
        await using var host = await TestHost.StartAsync();
        Assert.Equal("127.0.0.1", host.Host.BaseUri.Host);
        Assert.True(host.Port > 0);

        using var tcp = new TcpClient();
        await tcp.ConnectAsync(IPAddress.Loopback, host.Port);
        Assert.Equal(IPAddress.Loopback, ((IPEndPoint)tcp.Client.RemoteEndPoint!).Address.MapToIPv4());

        // Through any other address of this machine (Wi-Fi, Ethernet) nothing answers.
        var others = System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces()
            .SelectMany(i => i.GetIPProperties().UnicastAddresses)
            .Select(a => a.Address)
            .Where(a => a.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(a))
            .ToList();
        foreach (var address in others)
        {
            using var remote = new TcpClient();
            await Assert.ThrowsAnyAsync<SocketException>(() => remote.ConnectAsync(address, host.Port));
        }
    }

    [Fact]
    public async Task Sesion_expira_a_las_12_horas()
    {
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();
        host.Clock.Advance(TimeSpan.FromHours(12) + TimeSpan.FromSeconds(1));
        using var response = await client.GetAsync("/api/status");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Archivo_host_json_tiene_permisos_0600_y_se_borra_al_cerrar()
    {
        var host = await TestHost.StartAsync();
        var file = RunFile.FilePath(host.Host.Services.Options.Paths);
        try
        {
            Assert.True(File.Exists(file));
            Assert.False(OperatingSystem.IsWindows());
            if (!OperatingSystem.IsWindows())
            {
                Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(file));
                Assert.Equal(
                    UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute,
                    File.GetUnixFileMode(RunFile.FolderPath(host.Host.Services.Options.Paths)));
            }

            var info = JsonDocument.Parse(File.ReadAllText(file)).RootElement;
            Assert.Equal(host.Port, info.GetProperty("port").GetInt32());
            Assert.Equal(Environment.ProcessId, info.GetProperty("pid").GetInt32());
            Assert.Equal(host.Host.Secret, info.GetProperty("secret").GetString());
        }
        finally
        {
            await host.DisposeAsync();
        }

        Assert.False(File.Exists(file));
    }

    [Fact]
    public async Task No_se_puede_iniciar_un_segundo_ren4_sobre_la_misma_carpeta()
    {
        await using var host = await TestHost.StartAsync();
        var second = await RunningHost.StartAsync(new HostOptions { Paths = host.Host.Services.Options.Paths, Port = 0, Quiet = true });
        Assert.False(second.IsSuccess);
        Assert.Contains("ya hay un ren4", second.Error, StringComparison.OrdinalIgnoreCase);
    }

    // ---- WebSocket ----------------------------------------------------------------------------

    private static async Task<ClientWebSocket> ConnectAsync(TestHost host, string? cookie, string? origin)
    {
        var socket = new ClientWebSocket();
        if (cookie is not null)
        {
            socket.Options.SetRequestHeader("Cookie", cookie);
        }

        if (origin is not null)
        {
            socket.Options.SetRequestHeader("Origin", origin);
        }

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        await socket.ConnectAsync(new Uri($"ws://127.0.0.1:{host.Port}/api/events"), timeout.Token);
        return socket;
    }

    private static async Task<JsonElement> ReceiveAsync(ClientWebSocket socket)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var buffer = new byte[16 * 1024];
        var result = await socket.ReceiveAsync(buffer, timeout.Token);
        Assert.Equal(WebSocketMessageType.Text, result.MessageType);
        return JsonDocument.Parse(Encoding.UTF8.GetString(buffer, 0, result.Count)).RootElement.Clone();
    }

    [Fact]
    public async Task WebSocket_sin_sesion_no_conecta()
    {
        await using var host = await TestHost.StartAsync();
        var error = await Assert.ThrowsAsync<WebSocketException>(() => ConnectAsync(host, cookie: null, host.Origin));
        Assert.Contains("401", error.Message);
    }

    [Fact]
    public async Task WebSocket_con_Origin_ajeno_no_conecta()
    {
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();
        var error = await Assert.ThrowsAsync<WebSocketException>(() => ConnectAsync(host, client.Cookie, "http://evil.example"));
        Assert.Contains("403", error.Message);
    }

    [Fact]
    public async Task WebSocket_sin_Origin_no_conecta()
    {
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();
        var error = await Assert.ThrowsAsync<WebSocketException>(() => ConnectAsync(host, client.Cookie, origin: null));
        Assert.Contains("403", error.Message);
    }

    [Fact]
    public async Task WebSocket_recibe_el_estado_inicial_y_los_eventos_del_runtime()
    {
        await using var host = await TestHost.StartAsync(fakeRuntime: true);
        var client = await host.LoginAsync();
        using var socket = await ConnectAsync(host, client.Cookie, host.Origin);

        var first = await ReceiveAsync(socket);
        Assert.Equal("status", first.GetProperty("kind").GetString());
        Assert.Equal("Fake N4E", first.GetProperty("status").GetProperty("device").GetProperty("modelName").GetString());

        host.Runtime!.Raise(new ActionRunEvent
        {
            At = DateTimeOffset.UnixEpoch,
            ProfileId = "demo",
            ActionPointer = "/pages/0/keys/1,1/onPress",
            ActionType = "hotkey",
            Outcome = ActionOutcome.Blocked,
            Message = "Falta aprobar la acción.",
        });
        var received = await ReceiveAsync(socket);
        Assert.Equal("action", received.GetProperty("kind").GetString());
        Assert.Equal("Blocked", received.GetProperty("outcome").GetString());
        Assert.Equal("demo", received.GetProperty("profileId").GetString());

        await socket.CloseAsync(WebSocketCloseStatus.NormalClosure, "fin", CancellationToken.None);
    }

    [Fact]
    public async Task WebSocket_se_desuscribe_del_runtime_al_cerrar()
    {
        await using var host = await TestHost.StartAsync(fakeRuntime: true);
        var client = await host.LoginAsync();
        using (var socket = await ConnectAsync(host, client.Cookie, host.Origin))
        {
            await ReceiveAsync(socket);
            Assert.True(host.Runtime!.HasSubscribers);
            await socket.CloseAsync(WebSocketCloseStatus.NormalClosure, "fin", CancellationToken.None);
        }

        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (host.Runtime!.HasSubscribers && DateTime.UtcNow < deadline)
        {
            await Task.Delay(20);
        }

        Assert.False(host.Runtime.HasSubscribers);
    }

    [Fact]
    public async Task WebSocket_con_el_runtime_sin_conexion_informa_de_la_recarga_de_un_perfil()
    {
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();
        using var socket = await ConnectAsync(host, client.Cookie, host.Origin);
        Assert.Equal("status", (await ReceiveAsync(socket)).GetProperty("kind").GetString());

        await client.CreateProfileAsync(Profiles.Plain());
        var reloaded = await ReceiveAsync(socket);
        Assert.Equal("profile", reloaded.GetProperty("kind").GetString());
        Assert.Equal("demo", reloaded.GetProperty("profileId").GetString());
    }
}
