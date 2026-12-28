using ReN4.Web.Api;
using ReN4.Web.Editing;

namespace ReN4.Web.Tests;

public class IconVariantTests
{
    private static OnlineIconRef[] Icons(params string[] names) =>
        [.. names.Select(n => n.Split(':')).Select(p => new OnlineIconRef(p[0], p[1]))];

    private static string[] Arranged(string term, params string[] names) =>
        [.. IconCollections.Arrange(Icons(names), [term]).Select(i => $"{i.Prefix}:{i.Name}")];

    [Theory]
    [InlineData("material-symbols", "play-arrow", "play-arrow", IconStyle.Fill)]
    [InlineData("material-symbols", "play-arrow-outline-rounded", "play-arrow", IconStyle.Line)]
    [InlineData("material-symbols-light", "home-sharp", "home", IconStyle.Fill)]
    [InlineData("mdi", "home-outline", "home", IconStyle.Line)]
    [InlineData("mdi", "format-bold", "format-bold", IconStyle.Fill)]
    [InlineData("tabler", "player-play-filled", "player-play", IconStyle.Fill)]
    [InlineData("tabler", "chart-line", "chart-line", IconStyle.Line)]
    [InlineData("ph", "play-light", "play", IconStyle.Line)]
    [InlineData("ph", "play-bold", "play", IconStyle.Line)]
    [InlineData("ph", "play-duotone", "play", IconStyle.Fill)]
    [InlineData("lucide", "square-rounded", "square-rounded", IconStyle.Line)]
    [InlineData("mingcute", "play-line", "play", IconStyle.Line)]
    [InlineData("bi", "play-fill", "play", IconStyle.Fill)]
    [InlineData("fluent", "play-24-regular", "play", IconStyle.Line)]
    [InlineData("fluent", "play-16-filled", "play", IconStyle.Fill)]
    [InlineData("solar", "play-bold-duotone", "play", IconStyle.Fill)]
    [InlineData("solar", "play-line-duotone", "play", IconStyle.Line)]
    [InlineData("ic", "outline-play-arrow", "play-arrow", IconStyle.Line)]
    [InlineData("ic", "round-play-arrow", "play-arrow", IconStyle.Fill)]
    [InlineData("ion", "play-outline", "play", IconStyle.Line)]
    [InlineData("ion", "play", "play", IconStyle.Fill)]
    [InlineData("iconoir", "replay-10", "replay-10", IconStyle.Line)]
    public void Cada_coleccion_nombra_sus_variantes(string prefix, string name, string drawing, IconStyle style)
    {
        var variant = IconCollections.Variant(prefix, name);

        Assert.Equal((drawing, style), (variant.Name, variant.Style));
    }

    [Fact]
    public void De_cada_familia_queda_una_de_relleno_y_una_de_linea_la_mas_simple()
    {
        var arranged = Arranged("home",
            "material-symbols:home-rounded", "material-symbols:home-outline-sharp", "material-symbols:home",
            "material-symbols:home-outline", "material-symbols-light:home", "material-symbols:home-sharp");

        Assert.Equal(["material-symbols:home", "material-symbols:home-outline"], arranged);
    }

    [Fact]
    public void Los_primeros_son_de_colecciones_distintas()
    {
        var arranged = Arranged("home", "mdi:home", "mdi:home-outline", "tabler:home", "tabler:home-filled", "lucide:home");

        Assert.Equal(["mdi:home", "tabler:home", "lucide:home", "mdi:home-outline", "tabler:home-filled"], arranged);
    }

    [Fact]
    public void El_nombre_exacto_va_antes_que_los_parecidos()
    {
        var arranged = Arranged("fast-forward", "mdi:fast-forward-10", "mdi:step-forward", "tabler:rewind-fast-forward-x", "lucide:fast-forward");

        Assert.Equal(["lucide:fast-forward", "mdi:fast-forward-10", "tabler:rewind-fast-forward-x", "mdi:step-forward"], arranged);
    }

    [Fact]
    public void La_lista_de_colecciones_buenas_tiene_nombres_validos_y_entra_en_el_maximo_del_host()
    {
        Assert.InRange(IconCollections.Preferred.Count, 5, 8);
        Assert.Equal(IconCollections.Preferred.Count, IconCollections.Preferred.Distinct().Count());
        Assert.All(IconCollections.Preferred.Concat(IconCollections.Animated), p => Assert.Matches("^[a-z0-9]+(-[a-z0-9]+)*$", p));
    }
}
