using SkiaSharp;

namespace ReN4.Rendering.Tests;

public class StillImageTests
{
    private static SKBitmap Still(byte[] data)
    {
        var result = StillImage.Png(data);
        Assert.True(result.IsSuccess, result.Error);
        return SKBitmap.Decode(result.Value!);
    }

    [Fact]
    public void De_un_gif_queda_el_primer_cuadro()
    {
        using var bitmap = Still(TestImages.BuildGif(8, 8, (0, 10), (1, 10)));

        Assert.Equal((8, 8), (bitmap.Width, bitmap.Height));
        Assert.Equal(new SKColor(255, 0, 0), bitmap.GetPixel(4, 4));
    }

    [Theory]
    [InlineData(512, 256, 128, 64)]
    [InlineData(100, 400, 32, 128)]
    [InlineData(40, 20, 40, 20)]
    public void Se_achica_a_128_sin_deformar_ni_agrandar(int width, int height, int expectedWidth, int expectedHeight)
    {
        using var bitmap = Still(TestImages.Png(width, height, (_, _) => SKColors.Green));

        Assert.Equal((expectedWidth, expectedHeight), (bitmap.Width, bitmap.Height));
    }

    [Fact]
    public void Una_imagen_dañada_o_demasiado_grande_da_un_mensaje()
    {
        Assert.False(StillImage.Png([1, 2, 3, 4]).IsSuccess);
        Assert.False(StillImage.Png([]).IsSuccess);
        Assert.False(StillImage.Png(TestImages.BuildGif(4097, 1, (0, 10))).IsSuccess);
        Assert.False(StillImage.Png(TestImages.BuildGif(64, 64, (0, 10)), new ImageLimits { MaxDecodedBytes = 1000 }).IsSuccess);
    }

    [Theory]
    [InlineData("a.gif", 0x00, true)]
    [InlineData("a.webp", 0x02, true)]
    [InlineData("a.WEBP", 0x12, true)]
    [InlineData("a.webp", 0x10, false)]
    [InlineData("a.png", 0x02, false)]
    public void Se_sabe_si_una_imagen_se_mueve_con_su_cabecera(string name, int flags, bool expected)
    {
        byte[] header = [.. "RIFF"u8, 22, 0, 0, 0, .. "WEBPVP8X"u8, 10, 0, 0, 0, (byte)flags];

        Assert.Equal(expected, StillImage.IsAnimated(name, header));
    }
}
