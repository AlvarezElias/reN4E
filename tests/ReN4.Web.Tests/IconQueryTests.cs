using ReN4.Web.Editing;

namespace ReN4.Web.Tests;

public class IconQueryTests
{
    [Theory]
    [InlineData("  MICRÓFONO ", "microphone")]
    [InlineData("microfono", "microphone")]
    [InlineData("silencio", "mute")]
    [InlineData("brillo", "brightness")]
    [InlineData("Spotify", "Spotify")]
    [InlineData("home automation", "home automation")]
    public void Translate_whole_queries_only(string input, string expected) =>
        Assert.Equal(expected, IconQuery.Translate(input));
}
