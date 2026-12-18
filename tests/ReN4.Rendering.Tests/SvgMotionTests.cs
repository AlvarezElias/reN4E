using SkiaSharp;

namespace ReN4.Rendering.Tests;

public class SvgMotionTests
{
    private const string Spin = """
        <circle cx="12" cy="4" r="3" fill="currentColor">
          <animateTransform attributeName="transform" dur="1s" type="rotate" repeatCount="indefinite" values="0 12 12;360 12 12"/>
        </circle>
        """;

    [Fact]
    public void Rotating_icon_preserves_alpha_and_moves_on_panel()
    {
        var bytes = SvgIconRasterizer.RenderIcon(Spin, 24, 24, "#ff0000", 96).Value!;
        using var codec = SKCodec.Create(new SKMemoryStream(bytes));
        Assert.Equal(12, codec.FrameCount);
        Assert.Equal(-1, codec.RepetitionCount);
        using var first = SKBitmap.Decode(bytes);
        Assert.Equal((byte)0, first.GetPixel(0, 0).Alpha);
        Assert.Equal(SKColors.Red, first.GetPixel(48, 16));
        var animation = PanelAnimation.Render(KeyRenderRequest.Key() with { Icon = new IconSpec { Data = bytes } }, 15).Value!;
        Assert.Equal(12, animation.Frames.Count);
        Assert.False(animation.Frames[0].Jpeg.SequenceEqual(animation.Frames[6].Jpeg));
    }

    [Fact]
    public void Progressive_line_ends_on_a_visible_stroke()
    {
        const string draw = """
            <path stroke="currentColor" fill="none" stroke-width="2" stroke-dasharray="20" stroke-dashoffset="20" d="M2 12h20">
              <animate attributeName="stroke-dashoffset" begin="0.2s" dur="0.8s" to="0" fill="freeze"/>
            </path>
            """;
        var bytes = SvgIconRasterizer.RenderIcon(draw, 24, 24, "#ffffff", 96).Value!;
        var animation = PanelAnimation.Render(KeyRenderRequest.Key() with { Icon = new IconSpec { Data = bytes } }, 15).Value!;
        Assert.Equal(0, animation.RepeatCount);
        using var first = SKBitmap.Decode(animation.Frames[0].Jpeg);
        using var last = SKBitmap.Decode(animation.Frames[^1].Jpeg);
        Assert.True(first.GetPixel(56, 56).Red < 20);
        Assert.True(last.GetPixel(56, 56).Red > 220);
    }

    [Theory]
    [InlineData("transform", "href")]
    [InlineData("1s", "1000s")]
    [InlineData("rotate", "script")]
    [InlineData("1s", "click")]
    [InlineData("0 12", "NaN 12")]
    public void Rejects_unsupported_motion(string original, string replacement)
    {
        var body = Spin.Replace(original, replacement);
        Assert.False(SvgIconRasterizer.IsSupported(body, 24, 24));
        Assert.False(SvgIconRasterizer.RenderIcon(body, 24, 24, "#ffffff", 64).IsSuccess);
    }
}
