using SkiaSharp;

namespace ReN4.Rendering.Tests;

/// <summary>A still thumbnail is never empty, also for icons that draw themselves like the ones of Line MD.</summary>
public class StillDrawingTests
{
    // The shapes of Line MD: every stroke starts hidden by its dash offset and is drawn by an animation.
    private const string SelfDrawing = """
        <g fill="none" stroke="currentColor" stroke-linecap="round" stroke-linejoin="round" stroke-width="2">
          <path stroke-dasharray="20" stroke-dashoffset="20" d="M3 12h18">
            <animate fill="freeze" attributeName="stroke-dashoffset" dur="0.3s" values="20;0"/>
          </path>
          <path stroke-dasharray="12" stroke-dashoffset="12" d="M12 3v9">
            <animate fill="freeze" attributeName="stroke-dashoffset" begin="0.3s" dur="0.3s" values="12;0"/>
          </path>
        </g>
        """;

    private const string FadingIn = """
        <path fill="currentColor" fill-opacity="0" d="M4 4h16v16H4z">
          <animate fill="freeze" attributeName="fill-opacity" begin="0.4s" dur="0.4s" values="0;1"/>
        </path>
        """;

    private static int Visible(byte[] data)
    {
        using var bitmap = SKBitmap.Decode(data);
        var count = 0;
        for (var y = 0; y < bitmap.Height; y++)
        {
            for (var x = 0; x < bitmap.Width; x++)
            {
                if (bitmap.GetPixel(x, y).Alpha > 32) count++;
            }
        }

        return count;
    }

    private static byte[] Animation(string body, int size = 64)
    {
        var result = SvgIconRasterizer.RenderIcon(body, 24, 24, "#ffffff", size);
        Assert.True(result.IsSuccess, result.Error);
        return result.Value!;
    }

    private static byte[] Still(byte[] data)
    {
        var result = StillImage.Png(data);
        Assert.True(result.IsSuccess, result.Error);
        return result.Value!;
    }

    [Theory]
    [InlineData(SelfDrawing)]
    [InlineData(FadingIn)]
    public void Si_el_primer_cuadro_esta_en_blanco_toma_uno_con_el_dibujo(string body)
    {
        var animation = Animation(body);
        using var codec = SKCodec.Create(new SKMemoryStream(animation));
        using var whole = SKBitmap.Decode(Animation(body.Replace("stroke-dashoffset=\"20\"", "stroke-dashoffset=\"0\"")
            .Replace("stroke-dashoffset=\"12\"", "stroke-dashoffset=\"0\"")));
        var first = Visible(animation);
        var still = Visible(Still(animation));

        Assert.True(codec.FrameCount > 1);
        Assert.True(still > 100, $"La miniatura quedó con {still} píxeles");
        Assert.True(still > first * 2, $"El primer cuadro tenía {first} y la miniatura {still}");
    }

    [Fact]
    public void El_dibujo_elegido_esta_casi_completo()
    {
        const string drawn = """
            <g fill="none" stroke="currentColor" stroke-linecap="round" stroke-linejoin="round" stroke-width="2">
              <path d="M3 12h18"/><path d="M12 3v9"/>
            </g>
            """;
        var complete = Visible(SvgIconRasterizer.RenderPng(drawn, 24, 24, "#ffffff", 64).Value!);

        Assert.InRange(Visible(Still(Animation(SelfDrawing))), complete * 85 / 100, complete * 105 / 100);
    }

    [Fact]
    public void Un_giro_que_ya_se_ve_conserva_su_primer_cuadro()
    {
        const string spin = """
            <circle cx="12" cy="4" r="3" fill="currentColor">
              <animateTransform attributeName="transform" dur="1s" type="rotate" repeatCount="indefinite" values="0 12 12;360 12 12"/>
            </circle>
            """;
        using var still = SKBitmap.Decode(Still(Animation(spin)));

        Assert.Equal((byte)255, still.GetPixel(32, 11).Alpha);
        Assert.Equal((byte)0, still.GetPixel(32, 53).Alpha);
    }

    [Fact]
    public void Un_GIF_de_colores_lisos_conserva_el_primero()
    {
        using var still = SKBitmap.Decode(Still(TestImages.BuildGif(8, 8, (0, 10), (2, 10))));

        Assert.Equal(new SKColor(255, 0, 0), still.GetPixel(4, 4));
    }
}
