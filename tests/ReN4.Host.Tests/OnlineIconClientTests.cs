using System.Net;
using System.Text;
using ReN4.Host.OnlineIcons;

namespace ReN4.Host.Tests;

/// <summary>The network client against a handler built by each test: it never goes online.</summary>
public class OnlineIconClientTests
{
    private sealed class StubHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> respond) : HttpMessageHandler
    {
        public List<HttpRequestMessage> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            return respond(request, cancellationToken);
        }
    }

    private static StubHandler Replying(string json, HttpStatusCode status = HttpStatusCode.OK) =>
        new((_, _) => Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") }));

    [Theory]
    [InlineData("http://api.iconify.design/")]
    [InlineData("https://iconify.example.com/")]
    [InlineData("https://api.iconify.design.evil.example/")]
    [InlineData("https://api.iconify.design:8443/")]
    [InlineData("https://usuario@api.iconify.design/")]
    public async Task Un_esquema_o_host_distinto_se_rechaza_sin_hacer_la_solicitud(string baseAddress)
    {
        var handler = Replying("{}");
        var client = new OnlineIconClient(handler, new Uri(baseAddress));

        var result = await client.GetCollectionsAsync(CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Contains("Dirección no permitida", result.Error);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task Pide_solo_al_host_fijo_con_https_y_el_user_agent_sin_datos_del_usuario()
    {
        var handler = Replying("""{ "mdi": { "name": "M", "palette": false } }""");
        var client = new OnlineIconClient(handler);

        var result = await client.GetCollectionsAsync(CancellationToken.None);

        Assert.True(result.IsSuccess);
        var request = Assert.Single(handler.Requests);
        Assert.Equal("https://api.iconify.design/collections", request.RequestUri!.ToString());
        Assert.Equal("reN4", request.Headers.UserAgent.ToString());
        Assert.False(request.Headers.Contains("Cookie"));
        Assert.False(request.Headers.Contains("Authorization"));
    }

    [Theory]
    [InlineData(HttpStatusCode.Redirect)]
    [InlineData(HttpStatusCode.MovedPermanently)]
    [InlineData(HttpStatusCode.TemporaryRedirect)]
    public async Task Una_redireccion_se_rechaza_y_no_se_sigue(HttpStatusCode status)
    {
        var handler = new StubHandler((_, _) =>
        {
            var response = new HttpResponseMessage(status);
            response.Headers.Location = new Uri("https://evil.example/collections");
            return Task.FromResult(response);
        });

        var result = await new OnlineIconClient(handler).GetCollectionsAsync(CancellationToken.None);

        Assert.Contains("redirección", result.Error);
        Assert.Single(handler.Requests);
    }

    [Fact]
    public async Task Una_respuesta_que_viene_de_otra_direccion_se_rechaza()
    {
        var handler = new StubHandler((request, _) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("{}"),
                RequestMessage = new HttpRequestMessage(HttpMethod.Get, "https://evil.example/collections"),
            }));

        var result = await new OnlineIconClient(handler).GetCollectionsAsync(CancellationToken.None);

        Assert.Contains("dirección no permitida", result.Error);
    }

    [Fact]
    public async Task Una_respuesta_demasiado_grande_se_rechaza_con_o_sin_content_length()
    {
        var declared = new StubHandler((_, _) =>
        {
            var content = new StringContent("{}");
            content.Headers.ContentLength = OnlineIconClient.MaxResponseBytes + 1;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = content });
        });
        var streamed = new StubHandler((_, _) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(new RepeatingStream(OnlineIconClient.MaxResponseBytes + 10)) }));

        var first = await new OnlineIconClient(declared).GetCollectionsAsync(CancellationToken.None);
        var second = await new OnlineIconClient(streamed).GetCollectionsAsync(CancellationToken.None);

        Assert.Contains("demasiado grande", first.Error);
        Assert.Contains("demasiado grande", second.Error);
    }

    private sealed class RepeatingStream(long length) : Stream
    {
        private long _position;

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => length;
        public override long Position { get => _position; set => throw new NotSupportedException(); }

        public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

        public override int Read(Span<byte> buffer)
        {
            var n = (int)Math.Min(buffer.Length, length - _position);
            buffer[..n].Fill((byte)' ');
            _position += n;
            return n;
        }

        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    private sealed class FailingStream : Stream
    {
        private int _reads;

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

        public override int Read(Span<byte> buffer)
        {
            if (_reads++ > 0)
            {
                throw new IOException("conexión cortada");
            }

            buffer[0] = (byte)'{';
            return 1;
        }

        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    [Fact]
    public async Task Una_conexion_cortada_a_mitad_de_la_lectura_da_un_mensaje_y_no_una_excepcion()
    {
        var handler = new StubHandler((_, _) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(new FailingStream()) }));

        var result = await new OnlineIconClient(handler).GetCollectionsAsync(CancellationToken.None);

        Assert.StartsWith("No se pudo conectar con Iconify", result.Error);
        Assert.Equal(OnlineFailure.Network, result.Failure);
    }

    [Fact]
    public async Task Un_plazo_vencido_se_informa_con_un_mensaje()
    {
        var handler = new StubHandler(async (_, ct) =>
        {
            await Task.Delay(Timeout.Infinite, ct);
            return new HttpResponseMessage(HttpStatusCode.OK);
        });
        var client = new OnlineIconClient(handler, timeout: TimeSpan.FromMilliseconds(100));

        var result = await client.GetCollectionsAsync(CancellationToken.None);

        Assert.Contains("tardó demasiado", result.Error);
        Assert.Equal(OnlineFailure.Network, result.Failure);
    }

    [Fact]
    public async Task Cancelar_la_solicitud_no_se_confunde_con_un_plazo_vencido()
    {
        var handler = new StubHandler(async (_, ct) =>
        {
            await Task.Delay(Timeout.Infinite, ct);
            return new HttpResponseMessage(HttpStatusCode.OK);
        });
        using var cts = new CancellationTokenSource(50);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new OnlineIconClient(handler).GetCollectionsAsync(cts.Token));
    }

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.TooManyRequests)]
    public async Task Un_error_del_servicio_da_un_mensaje_claro(HttpStatusCode status)
    {
        var result = await new OnlineIconClient(Replying("{}", status)).GetCollectionsAsync(CancellationToken.None);

        Assert.Contains($"({(int)status})", result.Error);
    }

    [Fact]
    public async Task Sin_conexion_y_con_una_respuesta_que_no_es_json_hay_mensaje_y_no_excepcion()
    {
        var down = new StubHandler((_, _) => throw new HttpRequestException("sin red"));

        var offline = await new OnlineIconClient(down).GetCollectionsAsync(CancellationToken.None);
        var garbage = await new OnlineIconClient(Replying("<html>no es json</html>")).GetCollectionsAsync(CancellationToken.None);

        Assert.StartsWith("No se pudo conectar con Iconify", offline.Error);
        Assert.Contains("no se entiende", garbage.Error);
    }

    [Fact]
    public async Task Los_nombres_no_validos_nunca_llegan_a_la_direccion()
    {
        var handler = Replying("{}");
        var client = new OnlineIconClient(handler);

        var injected = await client.GetIconsAsync("mdi", ["a,b"], CancellationToken.None);
        var traversal = await client.GetIconsAsync("../x", ["a"], CancellationToken.None);
        var search = await client.SearchAsync("x", "../x", 10, CancellationToken.None);

        Assert.All(new[] { injected.Error, traversal.Error, search.Error }, Assert.NotNull);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task Cada_coleccion_de_la_lista_se_valida_antes_de_armar_la_direccion()
    {
        var handler = Replying("""{ "icons": [] }""");
        var client = new OnlineIconClient(handler);

        var bad = await client.SearchAsync("x", "mdi,../x", 10, CancellationToken.None);
        Assert.NotNull(bad.Error);
        Assert.Empty(handler.Requests);

        await client.SearchAsync("x", "mdi,lucide", 10, CancellationToken.None);
        Assert.Equal("?query=x&limit=10&prefixes=mdi,lucide", handler.Requests[0].RequestUri!.Query);
    }

    [Fact]
    public async Task La_busqueda_escapa_el_texto_y_descarta_resultados_con_forma_rara()
    {
        var handler = Replying("""{ "icons": [ "mdi:home", "mdi:casa-azul", "raro", "a:b:c", "MDI:Home", 7, "../x:y" ] }""");

        var result = await new OnlineIconClient(handler).SearchAsync("casa & jardín", "mdi", 20, CancellationToken.None);

        Assert.Equal(["mdi:home", "mdi:casa-azul"], result.Value!.Select(i => $"{i.Prefix}:{i.Name}"));
        Assert.Equal("https://api.iconify.design/search?query=casa%20%26%20jard%C3%ADn&limit=20&prefixes=mdi", handler.Requests[0].RequestUri!.AbsoluteUri);
    }

    [Fact]
    public async Task El_tamano_del_icono_sale_del_icono_luego_de_la_raiz_y_si_no_es_16()
    {
        var handler = Replying("""
            { "prefix": "mdi", "width": 24, "height": 20,
              "icons": { "a": { "body": "<path d=\"M0 0\"/>", "width": 32 }, "b": { "body": "<path d=\"M0 0\"/>" } } }
            """);
        var bare = Replying("""{ "prefix": "mdi", "icons": { "c": { "body": "<path d=\"M0 0\"/>" } } }""");

        var withRoot = await new OnlineIconClient(handler).GetIconsAsync("mdi", ["a", "b", "falta"], CancellationToken.None);
        var withoutRoot = await new OnlineIconClient(bare).GetIconsAsync("mdi", ["c"], CancellationToken.None);

        Assert.Equal((32, 20), (withRoot.Value!["a"].Width, withRoot.Value["a"].Height));
        Assert.Equal((24, 20), (withRoot.Value["b"].Width, withRoot.Value["b"].Height));
        Assert.False(withRoot.Value.ContainsKey("falta"));
        Assert.Equal((16, 16), (withoutRoot.Value!["c"].Width, withoutRoot.Value["c"].Height));
        Assert.Equal("https://api.iconify.design/mdi.json?icons=a,b,falta", handler.Requests[0].RequestUri!.AbsoluteUri);
    }

    [Fact]
    public async Task Un_alias_toma_el_cuerpo_del_original_y_uno_girado_se_marca_como_no_compatible()
    {
        var handler = Replying("""
            { "prefix": "mdi", "width": 24, "height": 24,
              "icons": { "flecha": { "body": "<path d=\"M0 0h4v4z\"/>" } },
              "aliases": { "flecha-der": { "parent": "flecha", "width": 12 }, "flecha-giro": { "parent": "flecha", "rotate": 1 }, "huerfano": { "parent": "no-esta" } } }
            """);

        var result = await new OnlineIconClient(handler).GetIconsAsync("mdi", ["flecha-der", "flecha-giro", "huerfano"], CancellationToken.None);

        Assert.Equal(12, result.Value!["flecha-der"].Width);
        Assert.False(result.Value["flecha-der"].Unsupported);
        Assert.True(result.Value["flecha-giro"].Unsupported);
        Assert.False(result.Value.ContainsKey("huerfano"));
    }

    [Fact]
    public async Task Los_textos_de_las_colecciones_pierden_los_caracteres_de_control_y_los_enlaces_no_web()
    {
        var handler = Replying("""
            { "mdi": { "name": "Nom\u0007bre", "total": 3, "author": { "name": "Autora", "url": "javascript:alert(1)" },
                       "license": { "title": "MIT", "spdx": "MIT", "url": "https://example.com/mit" }, "palette": false } }
            """);

        var result = await new OnlineIconClient(handler).GetCollectionsAsync(CancellationToken.None);

        var mdi = Assert.Single(result.Value!);
        Assert.Equal("Nombre", mdi.Name);
        Assert.Null(mdi.AuthorUrl);
        Assert.Equal("https://example.com/mit", mdi.LicenseUrl);
    }
}
