using ReN4.Web.Editing;

namespace ReN4.Rendering.Tests;

/// <summary>The editor cannot run the renderer in the browser, so its preview repeats the text layout. It has to agree.</summary>
public class EditorPreviewTests
{
    [Theory]
    [InlineData("Música")]
    [InlineData("Configuración")]
    [InlineData("Reunión de equipo")]
    [InlineData("Dos\nlíneas")]
    [InlineData("WWWWWWWW")]
    [InlineData("iiiiiiiiiiiiiiiiiiiiiiii")]
    [InlineData("Una frase bastante larga que no puede entrar entera en dos líneas de una tecla")]
    [InlineData("Supercalifragilisticoespialidoso")]
    [InlineData("SupercalifragilisticoespialidosoSupercalifragilisticoespialidoso y más")]
    [InlineData("⇧⌘M")]
    [InlineData("¿Año «nuevo» — 100 %?")]
    public void El_texto_se_parte_y_se_achica_igual_que_en_el_equipo(string text)
    {
        foreach (var width in new[] { KeyPreview.KeySize, KeyPreview.ZoneWidth })
        {
            foreach (var size in new[] { 9, 14, 18, 30, 72 })
            {
                var device = TitleLayout.Compute(text, size, width - 8);
                var preview = KeyPreview.Wrap(text, size, width - 8, out var used);
                Assert.Equal(device.Lines, preview);
                Assert.Equal(device.Size, used, 3);
            }
        }
    }
}
