using SkiaSharp;

namespace ReN4.Rendering.Tests;

public class SvgIconRasterizerTests
{
    private static SKBitmap Render(string body, string color = "#FF0000", int size = 16, double width = 16, double height = 16)
    {
        var result = SvgIconRasterizer.RenderPng(body, width, height, color, size);
        Assert.True(result.IsSuccess, result.Error);
        return SKBitmap.Decode(result.Value!);
    }

    private static void AssertColor(SKBitmap bitmap, int x, int y, string hex)
    {
        var expected = SKColor.Parse(hex);
        var actual = bitmap.GetPixel(x, y);
        Assert.Equal(255, actual.Alpha);
        Assert.Equal((expected.Red, expected.Green, expected.Blue), (actual.Red, actual.Green, actual.Blue));
    }

    private static void AssertEmpty(SKBitmap bitmap, int x, int y) => Assert.Equal(0, bitmap.GetPixel(x, y).Alpha);

    [Fact]
    public void Un_trazo_con_currentColor_toma_el_color_pedido()
    {
        using var bitmap = Render("""<path d="M2 8h12" fill="none" stroke="currentColor" stroke-width="2"/>""", "#FF0000");

        AssertColor(bitmap, 8, 8, "#FF0000");
        AssertEmpty(bitmap, 8, 2);
        AssertEmpty(bitmap, 8, 13);
    }

    [Fact]
    public void Un_circulo_relleno_dibuja_el_centro_y_deja_transparente_la_esquina()
    {
        using var bitmap = Render("""<circle cx="8" cy="8" r="4"/>""", "#00FF00");

        AssertColor(bitmap, 8, 8, "#00FF00");
        AssertEmpty(bitmap, 0, 0);
        AssertEmpty(bitmap, 15, 15);
    }

    [Fact]
    public void Un_grupo_con_transform_mueve_lo_que_contiene()
    {
        using var bitmap = Render("""<g transform="translate(8 0)"><rect x="0" y="0" width="4" height="4"/></g>""", "#0000FF");

        AssertColor(bitmap, 10, 2, "#0000FF");
        AssertEmpty(bitmap, 2, 2);
        AssertEmpty(bitmap, 14, 2);
    }

    [Fact]
    public void Scale_rotate_y_matrix_se_aplican()
    {
        using var scaled = Render("""<rect width="4" height="4" transform="scale(2)"/>""");
        AssertColor(scaled, 6, 6, "#FF0000");
        AssertEmpty(scaled, 10, 10);

        // Rotated 90 degrees around the origin, the rectangle moves to negative x unless it is moved back first.
        using var rotated = Render("""<rect width="8" height="4" transform="translate(12 0) rotate(90)"/>""");
        AssertColor(rotated, 10, 6, "#FF0000");
        AssertEmpty(rotated, 2, 2);

        using var matrix = Render("""<rect width="4" height="4" transform="matrix(1 0 0 1 8 8)"/>""");
        AssertColor(matrix, 10, 10, "#FF0000");
        AssertEmpty(matrix, 2, 2);
    }

    [Theory]
    [InlineData("""<ellipse cx="8" cy="8" rx="6" ry="3"/>""", 8, 8)]
    [InlineData("""<rect x="2" y="2" width="12" height="12" rx="2"/>""", 8, 8)]
    [InlineData("""<line x1="2" y1="8" x2="14" y2="8" stroke="currentColor" stroke-width="2"/>""", 8, 8)]
    [InlineData("""<polyline points="2,8 14,8" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"/>""", 8, 8)]
    [InlineData("""<polygon points="2,2 14,2 8,14"/>""", 8, 5)]
    public void Cada_forma_admitida_dibuja_pixeles(string body, int x, int y)
    {
        using var bitmap = Render(body);

        AssertColor(bitmap, x, y, "#FF0000");
    }

    [Fact]
    public void La_regla_par_impar_deja_un_agujero()
    {
        const string ring = """<path fill-rule="evenodd" d="M0 0h16v16H0z M4 4h8v8H4z"/>""";
        using var bitmap = Render(ring);

        AssertColor(bitmap, 1, 1, "#FF0000");
        AssertEmpty(bitmap, 8, 8);
    }

    [Fact]
    public void La_opacidad_atenua_sin_llegar_a_transparente()
    {
        using var bitmap = Render("""<rect width="16" height="16" opacity="0.5"/>""");

        var pixel = bitmap.GetPixel(8, 8);
        Assert.InRange(pixel.Alpha, 120, 135);
    }

    [Fact]
    public void Un_color_fijo_en_el_icono_se_respeta()
    {
        using var bitmap = Render("""<rect width="16" height="16" fill="#0f0"/>""", "#FF0000");

        AssertColor(bitmap, 8, 8, "#00FF00");
    }

    [Fact]
    public void Se_escala_al_tamano_del_icono_y_se_centra()
    {
        // A 24x24 icon drawn at 48 px: the square of 12 starting at 6 covers 12..36.
        using var bitmap = Render("""<rect x="6" y="6" width="12" height="12"/>""", size: 48, width: 24, height: 24);

        AssertColor(bitmap, 24, 24, "#FF0000");
        AssertEmpty(bitmap, 8, 8);

        // A wide icon is centred vertically.
        using var wide = Render("""<rect width="32" height="8"/>""", size: 32, width: 32, height: 8);
        AssertColor(wide, 16, 16, "#FF0000");
        AssertEmpty(wide, 16, 4);
    }

    [Theory]
    [InlineData("""<script>alert(1)</script>""")]
    [InlineData("""<image href="https://example.com/a.png" width="10" height="10"/>""")]
    [InlineData("""<use href="#a"/>""")]
    [InlineData("""<style>path{fill:red}</style><path d="M0 0h4v4z"/>""")]
    [InlineData("""<foreignObject width="10" height="10"><div>x</div></foreignObject>""")]
    [InlineData("""<text x="0" y="8">hola</text>""")]
    [InlineData("""<defs><linearGradient id="a"/></defs><path d="M0 0h4v4z" fill="url(#a)"/>""")]
    [InlineData("""<mask id="m"><rect width="4" height="4"/></mask>""")]
    [InlineData("""<g><g><script/></g></g>""")]
    public void Un_elemento_desconocido_rechaza_todo_el_icono(string body)
    {
        var result = SvgIconRasterizer.RenderPng(body, 16, 16, "#FFFFFF", 16);

        Assert.False(result.IsSuccess);
        Assert.Equal(SvgIconRasterizer.NotSupported, result.Error);
        Assert.False(SvgIconRasterizer.IsSupported(body, 16, 16));
    }

    [Theory]
    [InlineData("""<path d="M0 0h4v4z" style="fill:red"/>""")]
    [InlineData("""<path d="M0 0h4v4z" fill="url(#a)"/>""")]
    [InlineData("""<path d="M0 0h4v4z" fill="rebeccapurple"/>""")]
    [InlineData("""<path d="M0 0h4v4z" onload="x()" href="javascript:1"/>""")]
    [InlineData("""<path d="M0 0h4v4z" transform="skewX(10)"/>""")]
    [InlineData("""<path d="M0 0h4v4z" filter="url(#f)"/>""")]
    [InlineData("""<path d="esto no es un trazo"/>""")]
    public void Un_atributo_que_no_se_entiende_rechaza_el_icono(string body)
    {
        Assert.False(SvgIconRasterizer.RenderPng(body, 16, 16, "#FFFFFF", 16).IsSuccess);
    }

    [Fact]
    public void Un_DTD_o_una_entidad_externa_se_rechazan_sin_leer_archivos()
    {
        var secret = Path.Combine(Path.GetTempPath(), "ren4-svg-secret-" + Guid.NewGuid().ToString("N") + ".txt");
        File.WriteAllText(secret, "M0 0h16v16z");
        try
        {
            var dtd = $"<!DOCTYPE x [<!ENTITY a SYSTEM \"{new Uri(secret).AbsoluteUri}\">]><path d=\"&a;\"/>";
            var viaReference = SvgIconRasterizer.RenderPng(dtd, 16, 16, "#FFFFFF", 16);
            var undeclared = SvgIconRasterizer.RenderPng("""<path d="&a;"/>""", 16, 16, "#FFFFFF", 16);

            Assert.False(viaReference.IsSuccess);
            Assert.Equal(SvgIconRasterizer.NotSupported, viaReference.Error);
            Assert.False(undeclared.IsSuccess);
        }
        finally
        {
            File.Delete(secret);
        }
    }

    [Fact]
    public void Un_cuerpo_que_cierra_el_svg_antes_de_tiempo_se_rechaza()
    {
        Assert.False(SvgIconRasterizer.RenderPng("""</svg><svg onload="x()"><path d="M0 0"/>""", 16, 16, "#FFFFFF", 16).IsSuccess);
        Assert.False(SvgIconRasterizer.RenderPng("", 16, 16, "#FFFFFF", 16).IsSuccess);
    }

    [Fact]
    public void Valida_el_tamano_el_color_y_las_dimensiones()
    {
        const string body = """<rect width="4" height="4"/>""";

        Assert.False(SvgIconRasterizer.RenderPng(body, 16, 16, "#FFFFFF", 4).IsSuccess);
        Assert.False(SvgIconRasterizer.RenderPng(body, 16, 16, "#FFFFFF", 5000).IsSuccess);
        Assert.False(SvgIconRasterizer.RenderPng(body, 16, 16, "rojo", 16).IsSuccess);
        Assert.False(SvgIconRasterizer.RenderPng(body, 16, 16, "#FFF", 16).IsSuccess);
        Assert.False(SvgIconRasterizer.RenderPng(body, 0, 16, "#FFFFFF", 16).IsSuccess);
    }

    [Fact]
    public void Un_icono_con_demasiados_elementos_se_rechaza()
    {
        var body = string.Concat(Enumerable.Repeat("""<rect width="1" height="1"/>""", 2100));

        Assert.False(SvgIconRasterizer.RenderPng(body, 16, 16, "#FFFFFF", 16).IsSuccess);
    }

    [Fact]
    public void Un_anidamiento_enorme_se_rechaza_rapido()
    {
        var body = string.Concat(Enumerable.Repeat("<g>", 30_000)) + string.Concat(Enumerable.Repeat("</g>", 30_000));

        var watch = System.Diagnostics.Stopwatch.StartNew();
        var result = SvgIconRasterizer.RenderPng(body, 16, 16, "#FFFFFF", 16);
        watch.Stop();

        Assert.False(result.IsSuccess);
        Assert.True(watch.ElapsedMilliseconds < 200, $"Tardó {watch.ElapsedMilliseconds} ms");
    }

    [Fact]
    public void Un_anidamiento_dentro_del_limite_se_dibuja()
    {
        var body = string.Concat(Enumerable.Repeat("<g>", 20)) + """<rect width="16" height="16"/>""" + string.Concat(Enumerable.Repeat("</g>", 20));

        using var bitmap = Render(body);

        AssertColor(bitmap, 8, 8, "#FF0000");
    }
}
