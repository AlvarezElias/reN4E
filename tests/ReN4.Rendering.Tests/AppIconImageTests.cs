using SkiaSharp;

namespace ReN4.Rendering.Tests;

public class AppIconImageTests
{
    [Fact]
    public void Deja_lugar_abajo_para_el_texto()
    {
        using var source = new SKBitmap(64, 64);
        source.Erase(SKColors.Red);
        using var png = source.Encode(SKEncodedImageFormat.Png, 100);

        using var key = SKBitmap.Decode(AppIconImage.Compose(png.ToArray()));

        Assert.Equal((224, 224), (key.Width, key.Height));
        Assert.Equal(SKColors.Red, key.GetPixel(112, 80));
        Assert.Equal(0, key.GetPixel(112, 190).Alpha);
        Assert.Equal(0, key.GetPixel(10, 80).Alpha);
    }

    [Fact]
    public void Un_icono_ilegible_no_rompe_nada() => Assert.Null(AppIconImage.Compose([1, 2, 3]));
}
