using System.Net;
using System.Net.Sockets;
using System.Text;
using ReN4.Host.Profiles;

namespace ReN4.Host.Tests;

public class AssetTests
{
    private static async Task<TestHost> HostWithProfileAsync(Func<HostOptions, HostOptions>? configure = null)
    {
        var host = await TestHost.StartAsync(configure: configure);
        host.WriteProfile("demo", Profiles.Plain());
        return host;
    }

    private static Task<HttpResponseMessage> PutAssetAsync(ApiClient client, string path, byte[] data) =>
        client.SendAsync(HttpMethod.Put, "/api/profiles/demo/assets/" + path, ApiClient.Bytes(data));

    [Fact]
    public async Task Subir_una_imagen_la_guarda_en_el_perfil_y_se_puede_leer()
    {
        await using var host = await HostWithProfileAsync();
        var client = await host.LoginAsync();

        using var put = await PutAssetAsync(client, "assets/logo.png", Profiles.Png);
        Assert.Equal(HttpStatusCode.NoContent, put.StatusCode);
        Assert.Equal(Profiles.Png, await File.ReadAllBytesAsync(Path.Combine(host.ProfilesDirectory, "demo", "assets", "logo.png")));

        using var get = await client.GetAsync("/api/profiles/demo/assets/assets/logo.png");
        Assert.Equal(HttpStatusCode.OK, get.StatusCode);
        Assert.Equal("image/png", get.Content.Headers.ContentType!.MediaType);
        Assert.Equal(Profiles.Png, await get.Content.ReadAsByteArrayAsync());
    }

    [Theory]
    [InlineData("assets/a.jpg", new byte[] { 0xFF, 0xD8, 0xFF, 0xE0 }, "image/jpeg")]
    [InlineData("assets/a.jpeg", new byte[] { 0xFF, 0xD8, 0xFF, 0xE0 }, "image/jpeg")]
    [InlineData("assets/a.gif", new byte[] { 0x47, 0x49, 0x46, 0x38, 0x39, 0x61 }, "image/gif")]
    [InlineData("assets/a.bmp", new byte[] { 0x42, 0x4D, 0, 0 }, "image/bmp")]
    [InlineData("assets/a.webp", new byte[] { 0x52, 0x49, 0x46, 0x46, 0, 0, 0, 0, 0x57, 0x45, 0x42, 0x50 }, "image/webp")]
    public async Task Se_aceptan_los_formatos_de_imagen_permitidos(string path, byte[] data, string contentType)
    {
        await using var host = await HostWithProfileAsync();
        var client = await host.LoginAsync();
        using var put = await PutAssetAsync(client, path, data);
        Assert.Equal(HttpStatusCode.NoContent, put.StatusCode);
        using var get = await client.GetAsync("/api/profiles/demo/assets/" + path);
        Assert.Equal(contentType, get.Content.Headers.ContentType!.MediaType);
    }

    [Theory]
    [InlineData("assets/virus.exe")]
    [InlineData("assets/script.svg")]
    [InlineData("profile.json")]
    [InlineData("assets/sin-extension")]
    public async Task Extensiones_que_no_son_imagen_se_rechazan(string path)
    {
        await using var host = await HostWithProfileAsync();
        var client = await host.LoginAsync();
        using var put = await PutAssetAsync(client, path, Profiles.Png);
        Assert.Equal(HttpStatusCode.BadRequest, put.StatusCode);
        Assert.False(File.Exists(Path.Combine(host.ProfilesDirectory, "demo", path)) && path != "profile.json");
    }

    [Fact]
    public async Task Un_archivo_con_extension_png_que_no_es_png_se_rechaza()
    {
        await using var host = await HostWithProfileAsync();
        var client = await host.LoginAsync();
        using var put = await PutAssetAsync(client, "assets/falso.png", Encoding.UTF8.GetBytes("<script>alert(1)</script>"));
        Assert.Equal((HttpStatusCode)422, put.StatusCode);
        Assert.False(File.Exists(Path.Combine(host.ProfilesDirectory, "demo", "assets", "falso.png")));
    }

    [Theory]
    [InlineData("..%2F..%2Fescapado.png")]
    [InlineData("assets%2F..%2F..%2Fescapado.png")]
    [InlineData("..%5C..%5Cescapado.png")]
    [InlineData("%2e%2e%2f%2e%2e%2fescapado.png")]
    [InlineData("assets/%00.png")]
    [InlineData("assets//doble.png")]
    [InlineData("assets/.oculta.png")]
    [InlineData("%2Fetc%2Fescapado.png")]
    public async Task Rutas_con_puntos_o_separadores_raros_se_rechazan_y_no_se_escribe_nada(string path)
    {
        await using var host = await HostWithProfileAsync();
        var client = await host.LoginAsync();

        using var put = await PutAssetAsync(client, path, Profiles.Png);
        Assert.True((int)put.StatusCode is >= 400 and < 500, $"Estado inesperado: {put.StatusCode}");
        using var get = await client.GetAsync("/api/profiles/demo/assets/" + path);
        Assert.True((int)get.StatusCode is >= 400 and < 500, $"Estado inesperado: {get.StatusCode}");

        var unexpected = Directory.EnumerateFiles(host.Root, "*escapado*", SearchOption.AllDirectories)
            .Concat(Directory.EnumerateFiles(Path.GetTempPath(), "escapado.png", SearchOption.TopDirectoryOnly))
            .ToList();
        Assert.Empty(unexpected);
    }

    [Fact]
    public async Task Ruta_con_punto_punto_sin_codificar_enviada_en_crudo_no_filtra_archivos()
    {
        await using var host = await HostWithProfileAsync();
        var client = await host.LoginAsync();

        // HttpClient would normalize the path, so the request is written by hand.
        using var tcp = new TcpClient();
        await tcp.ConnectAsync(IPAddress.Loopback, host.Port);
        var stream = tcp.GetStream();
        var request =
            "GET /api/profiles/demo/assets/../../../ren4.db HTTP/1.1\r\n" +
            $"Host: 127.0.0.1:{host.Port}\r\nOrigin: {host.Origin}\r\nCookie: {client.Cookie}\r\nConnection: close\r\n\r\n";
        await stream.WriteAsync(Encoding.ASCII.GetBytes(request));
        using var reader = new StreamReader(stream, Encoding.ASCII);
        var statusLine = await reader.ReadLineAsync();
        var rest = await reader.ReadToEndAsync();

        Assert.DoesNotContain("SQLite format", rest);
        Assert.Matches(@"HTTP/1\.1 (400|404)", statusLine!);
    }

    [Fact]
    public async Task Un_enlace_simbolico_dentro_del_perfil_no_se_sigue()
    {
        await using var host = await HostWithProfileAsync();
        var client = await host.LoginAsync();
        var outside = Path.Combine(host.Root, "fuera.png");
        File.WriteAllBytes(outside, Profiles.Png);
        var assets = Path.Combine(host.ProfilesDirectory, "demo", "assets");
        Directory.CreateDirectory(assets);
        File.CreateSymbolicLink(Path.Combine(assets, "enlace.png"), outside);

        using var get = await client.GetAsync("/api/profiles/demo/assets/assets/enlace.png");
        Assert.Equal(HttpStatusCode.BadRequest, get.StatusCode);

        var linkedDirectory = Path.Combine(host.ProfilesDirectory, "demo", "carpeta");
        Directory.CreateSymbolicLink(linkedDirectory, host.Root);
        using var put = await PutAssetAsync(client, "carpeta/nueva.png", Profiles.Png);
        Assert.Equal(HttpStatusCode.BadRequest, put.StatusCode);
        Assert.False(File.Exists(Path.Combine(host.Root, "nueva.png")));
    }

    [Fact]
    public async Task Imagen_mas_grande_que_el_limite_responde_413()
    {
        await using var host = await HostWithProfileAsync(o => o with { MaxAssetBytes = 64 * 1024 });
        var client = await host.LoginAsync();
        var big = new byte[200 * 1024];
        Profiles.Png.CopyTo(big, 0);

        using var put = await PutAssetAsync(client, "assets/grande.png", big);
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, put.StatusCode);
        Assert.False(File.Exists(Path.Combine(host.ProfilesDirectory, "demo", "assets", "grande.png")));

        using var ok = await PutAssetAsync(client, "assets/chica.png", Profiles.Png);
        Assert.Equal(HttpStatusCode.NoContent, ok.StatusCode);
    }

    [Fact]
    public async Task Subir_a_un_perfil_inexistente_responde_404()
    {
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();
        using var put = await client.SendAsync(HttpMethod.Put, "/api/profiles/nada/assets/a.png", ApiClient.Bytes(Profiles.Png));
        Assert.Equal(HttpStatusCode.NotFound, put.StatusCode);
    }

    [Fact]
    public async Task Leer_una_imagen_que_no_existe_responde_404()
    {
        await using var host = await HostWithProfileAsync();
        var client = await host.LoginAsync();
        using var get = await client.GetAsync("/api/profiles/demo/assets/assets/no.png");
        Assert.Equal(HttpStatusCode.NotFound, get.StatusCode);
    }

    [Fact]
    public async Task Un_perfil_solo_puede_usar_una_imagen_despues_de_subirla()
    {
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();
        var revision = await client.CreateProfileAsync(Profiles.Plain());
        var withIcon = Profiles.Plain().Replace("\"title\": \"A\"", "\"title\": \"A\", \"icon\": { \"file\": \"assets/icono.png\" }");

        using var before = await client.PutJsonAsync("/api/profiles/demo", withIcon, revision);
        Assert.Equal((HttpStatusCode)422, before.StatusCode);
        Assert.Contains((await ApiClient.ReadAsync(before)).GetProperty("issues").EnumerateArray(), i => i.GetProperty("code").GetString() == "asset.missing");

        using var put = await PutAssetAsync(client, "assets/icono.png", Profiles.Png);
        Assert.Equal(HttpStatusCode.NoContent, put.StatusCode);
        using var after = await client.PutJsonAsync("/api/profiles/demo", withIcon, revision);
        Assert.Equal(HttpStatusCode.OK, after.StatusCode);
    }

    [Theory]
    [InlineData("assets/icono.png", true)]
    [InlineData("a.GIF", true)]
    [InlineData("assets/sub/carpeta/foto.JPEG", true)]
    [InlineData("assets/../x.png", false)]
    [InlineData("../x.png", false)]
    [InlineData("/etc/x.png", false)]
    [InlineData("~/x.png", false)]
    [InlineData("assets\\x.png", false)]
    [InlineData("C:x.png", false)]
    [InlineData("assets/.x.png", false)]
    [InlineData("assets//x.png", false)]
    [InlineData("assets/x.png/", false)]
    [InlineData("assets/x\n.png", false)]
    [InlineData("assets/%2e%2e.png", false)]
    [InlineData("assets/x.txt", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void Reglas_de_ruta_de_imagen(string? path, bool valid)
    {
        Assert.Equal(valid, AssetRules.TryValidatePath(path, out var error));
        Assert.Equal(valid, error is null);
    }

    [Fact]
    public void Ruta_de_imagen_demasiado_larga_se_rechaza()
    {
        Assert.False(AssetRules.TryValidatePath(new string('a', 300) + ".png", out _));
    }
}
