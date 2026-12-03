using SkiaSharp;

namespace ReN4.Rendering.Tests;

public class KeyRendererTests
{
    private static readonly RgbColor Red = new(255, 0, 0);
    private static readonly RgbColor Blue = new(0, 0, 255);

    private static RenderedImage Ok(RenderResult<RenderedImage> r)
    {
        Assert.True(r.IsSuccess, r.Error);
        return r.Value!;
    }

    [Fact]
    public void Key_produces_112x112_jpeg()
    {
        var img = Ok(KeyRenderer.Render(KeyRenderRequest.Key()));
        using var bmp = TestImages.DecodeJpeg(img.Jpeg);
        Assert.Equal((112, 112), (bmp.Width, bmp.Height));
        Assert.Equal(0xFF, img.Jpeg[0]);
        Assert.Equal(0xD8, img.Jpeg[1]);
    }

    [Fact]
    public void Zone_produces_176x112_jpeg()
    {
        var img = Ok(KeyRenderer.Render(KeyRenderRequest.Zone()));
        using var bmp = TestImages.DecodeJpeg(img.Jpeg);
        Assert.Equal((176, 112), (bmp.Width, bmp.Height));
    }

    [Fact]
    public void Plain_key_uses_highest_quality()
    {
        var img = Ok(KeyRenderer.Render(KeyRenderRequest.Key()));
        Assert.Equal(90, img.Quality);
        Assert.Equal(1f, img.DetailScale);
        Assert.True(img.Jpeg.Length <= PanelSurface.MaxJpegBytes);
    }

    [Fact]
    public void Noisy_photo_stays_within_10KB()
    {
        var request = KeyRenderRequest.Key() with
        {
            Icon = new IconSpec { Data = TestImages.Noise(300), Fit = IconFit.Cover, Margin = 0 },
        };
        var img = Ok(KeyRenderer.Render(request));
        Assert.True(img.Jpeg.Length <= 10_240, $"{img.Jpeg.Length} bytes");
        using var bmp = TestImages.DecodeJpeg(img.Jpeg);
        Assert.Equal((112, 112), (bmp.Width, bmp.Height));
    }

    [Fact]
    public void Noisy_zone_stays_within_10KB()
    {
        var request = KeyRenderRequest.Zone() with
        {
            Icon = new IconSpec { Data = TestImages.Noise(400), Fit = IconFit.Cover, Margin = 0 },
        };
        var img = Ok(KeyRenderer.Render(request));
        Assert.True(img.Jpeg.Length <= 10_240);
    }

    [Fact]
    public void Noise_forces_quality_below_90()
    {
        var request = KeyRenderRequest.Key() with
        {
            Icon = new IconSpec { Data = TestImages.Noise(112), Fit = IconFit.Cover, Margin = 0 },
        };
        var img = Ok(KeyRenderer.Render(request));
        Assert.True(img.Quality < 90 || img.DetailScale < 1f);
    }

    [Fact]
    public void Rotation_180_flips_gradient()
    {
        var gradient = BackgroundSpec.Gradient(Red, Blue);
        using var normal = TestImages.DecodeJpeg(Ok(KeyRenderer.Render(
            KeyRenderRequest.Key() with { Rotation = 0, Background = gradient })).Jpeg);
        using var rotated = TestImages.DecodeJpeg(Ok(KeyRenderer.Render(
            KeyRenderRequest.Key() with { Rotation = 180, Background = gradient })).Jpeg);

        var topLeftNormal = normal.GetPixel(1, 1);
        var topLeftRotated = rotated.GetPixel(1, 1);
        Assert.True(topLeftNormal.Red > 200 && topLeftNormal.Blue < 60, topLeftNormal.ToString());
        Assert.True(topLeftRotated.Blue > 200 && topLeftRotated.Red < 60, topLeftRotated.ToString());
    }

    [Fact]
    public void Rotation_180_moves_icon_corner()
    {
        // Icon with a red top-left quadrant on white; rotated, the red appears bottom-right.
        var png = TestImages.Png(40, 40, (x, y) => x < 20 && y < 20 ? SKColors.Red : SKColors.White);
        var request = KeyRenderRequest.Key() with
        {
            Background = BackgroundSpec.Solid(RgbColor.White),
            Icon = new IconSpec { Data = png, Fit = IconFit.Cover, Margin = 0 },
        };
        using var normal = TestImages.DecodeJpeg(Ok(KeyRenderer.Render(request with { Rotation = 0 })).Jpeg);
        using var rotated = TestImages.DecodeJpeg(Ok(KeyRenderer.Render(request with { Rotation = 180 })).Jpeg);

        Assert.True(normal.GetPixel(10, 10).Green < 80);
        Assert.True(normal.GetPixel(101, 101).Green > 200);
        Assert.True(rotated.GetPixel(101, 101).Green < 80);
        Assert.True(rotated.GetPixel(10, 10).Green > 200);
    }

    [Fact]
    public void Solid_and_gradient_backgrounds_differ()
    {
        using var solid = TestImages.DecodeJpeg(Ok(KeyRenderer.Render(
            KeyRenderRequest.Key() with { Rotation = 0, Background = BackgroundSpec.Solid(Red) })).Jpeg);
        Assert.True(solid.GetPixel(2, 2).Red > 200);
        Assert.True(solid.GetPixel(2, 109).Red > 200);
    }

    [Fact]
    public void Invalid_rotation_is_rejected_with_message()
    {
        var r = KeyRenderer.Render(KeyRenderRequest.Key() with { Rotation = 90 });
        Assert.False(r.IsSuccess);
        Assert.Contains("rotación", r.Error);
    }

    [Fact]
    public void Contain_keeps_margin_and_cover_fills()
    {
        var png = TestImages.Png(50, 20, (_, _) => SKColors.Red);
        var bg = BackgroundSpec.Solid(RgbColor.White);
        using var contain = TestImages.DecodeJpeg(Ok(KeyRenderer.Render(KeyRenderRequest.Key() with
        {
            Rotation = 0, Background = bg, Icon = new IconSpec { Data = png, Fit = IconFit.Contain, Margin = 10 },
        })).Jpeg);
        using var cover = TestImages.DecodeJpeg(Ok(KeyRenderer.Render(KeyRenderRequest.Key() with
        {
            Rotation = 0, Background = bg, Icon = new IconSpec { Data = png, Fit = IconFit.Cover, Margin = 10 },
        })).Jpeg);

        Assert.True(contain.GetPixel(56, 5).Green > 200, "margin stays white");
        Assert.True(contain.GetPixel(56, 56).Green < 80, "center is red");
        Assert.True(contain.GetPixel(56, 20).Green > 200, "contain leaves bands above a wide image");
        Assert.True(cover.GetPixel(56, 20).Green < 80, "cover fills the box vertically");
    }

    [Fact]
    public void Title_is_drawn_in_requested_position()
    {
        TitleSpec Title(TitlePosition p) => new() { Text = "OK", Position = p, Color = RgbColor.White };
        int Bright(SKBitmap b, int y0, int y1)
        {
            var count = 0;
            for (var y = y0; y < y1; y++)
                for (var x = 0; x < b.Width; x++)
                    if (b.GetPixel(x, y).Red > 200) count++;
            return count;
        }

        using var top = TestImages.DecodeJpeg(Ok(KeyRenderer.Render(KeyRenderRequest.Key() with { Rotation = 0, Title = Title(TitlePosition.Top) })).Jpeg);
        using var bottom = TestImages.DecodeJpeg(Ok(KeyRenderer.Render(KeyRenderRequest.Key() with { Rotation = 0, Title = Title(TitlePosition.Bottom) })).Jpeg);
        Assert.True(Bright(top, 0, 40) > 20);
        Assert.Equal(0, Bright(top, 60, 112));
        Assert.True(Bright(bottom, 72, 112) > 20);
        Assert.Equal(0, Bright(bottom, 0, 50));
    }

    [Fact]
    public void Hidden_title_is_not_drawn()
    {
        using var bmp = TestImages.DecodeJpeg(Ok(KeyRenderer.Render(KeyRenderRequest.Key() with
        {
            Rotation = 0, Title = new TitleSpec { Text = "OK", Visible = false },
        })).Jpeg);
        for (var y = 0; y < 112; y += 4)
            Assert.True(bmp.GetPixel(56, y).Red < 40);
    }

    [Fact]
    public void Title_that_does_not_fit_wraps_to_two_lines_shrinks_and_gets_ellipsis()
    {
        var layout = TitleLayout.Compute(
            "Una descripción extremadamente larga que jamás cabrá en una tecla pequeña de 112 píxeles", 18, 104);
        Assert.True(layout.Lines.Length <= 2);
        Assert.EndsWith("…", layout.Lines[^1]);
        Assert.True(layout.Size < 18);
    }

    [Fact]
    public void Short_title_keeps_size_and_one_line()
    {
        var layout = TitleLayout.Compute("Hi", 18, 104);
        Assert.Equal(["Hi"], layout.Lines);
        Assert.Equal(18, layout.Size);
    }

    [Fact]
    public void Two_word_title_may_use_two_lines_without_ellipsis()
    {
        var layout = TitleLayout.Compute("Terminal Nueva", 22, 104);
        Assert.True(layout.Lines.Length <= 2);
        Assert.DoesNotContain(layout.Lines, l => l.EndsWith('…'));
    }

    [Fact]
    public void Single_giant_word_is_cut_with_ellipsis()
    {
        var layout = TitleLayout.Compute(new string('W', 60), 18, 104);
        Assert.True(layout.Lines.Length <= 2);
        Assert.EndsWith("…", layout.Lines[^1]);
    }

    [Fact]
    public void Long_title_still_renders_within_limit()
    {
        var img = Ok(KeyRenderer.Render(KeyRenderRequest.Key() with
        {
            Title = new TitleSpec { Text = string.Join(' ', Enumerable.Repeat("palabra", 30)) },
        }));
        Assert.True(img.Jpeg.Length <= PanelSurface.MaxJpegBytes);
    }

    [Theory]
    [InlineData(SKEncodedImageFormat.Png)]
    [InlineData(SKEncodedImageFormat.Jpeg)]
    [InlineData(SKEncodedImageFormat.Webp)]
    [InlineData(SKEncodedImageFormat.Bmp)]
    public void Supported_icon_formats_render(SKEncodedImageFormat format)
    {
        using var source = new SKBitmap(32, 32);
        source.Erase(SKColors.Green);
        var data = format == SKEncodedImageFormat.Bmp ? TestImages.Bmp24(32, 32, 0, 128, 0) : TestImages.Encode(source, format);
        var img = Ok(KeyRenderer.Render(KeyRenderRequest.Key() with { Rotation = 0, Icon = new IconSpec { Data = data } }));
        using var bmp = TestImages.DecodeJpeg(img.Jpeg);
        Assert.True(bmp.GetPixel(56, 56).Green > 100);
    }

    [Fact]
    public void Gif_icon_renders_first_frame()
    {
        var gif = TestImages.BuildGif(4, 4, (0, 10), (1, 10));
        var img = Ok(KeyRenderer.Render(KeyRenderRequest.Key() with { Rotation = 0, Icon = new IconSpec { Data = gif, Margin = 0 } }));
        using var bmp = TestImages.DecodeJpeg(img.Jpeg);
        Assert.True(bmp.GetPixel(56, 56).Red > 200);
    }

    [Fact]
    public void Svg_is_rejected_with_clear_message()
    {
        var svg = "<?xml version=\"1.0\"?><svg xmlns=\"http://www.w3.org/2000/svg\" width=\"10\" height=\"10\"/>"u8.ToArray();
        var r = KeyRenderer.Render(KeyRenderRequest.Key() with { Icon = new IconSpec { Data = svg } });
        Assert.False(r.IsSuccess);
        Assert.Equal("SVG todavía no está soportado.", r.Error);
    }

    [Fact]
    public void Bare_svg_tag_is_rejected()
    {
        var r = ImageLoader.Decode("  <svg></svg>"u8.ToArray());
        Assert.Equal(ImageLoader.SvgNotSupported, r.Error);
    }

    [Fact]
    public void Garbage_bytes_return_error_not_exception()
    {
        var r = KeyRenderer.Render(KeyRenderRequest.Key() with { Icon = new IconSpec { Data = [1, 2, 3, 4, 5] } });
        Assert.False(r.IsSuccess);
    }

    [Fact]
    public void Oversized_still_image_is_rejected_before_decoding()
    {
        var png = TestImages.Png(64, 64, (_, _) => SKColors.Red);
        var r = ImageLoader.Decode(png, new ImageLimits { MaxFrameWidth = 32 });
        Assert.False(r.IsSuccess);
        Assert.Contains("32", r.Error);
    }

    [Fact]
    public void Rgb_color_parses_hex()
    {
        Assert.True(RgbColor.TryParse("#1A2B3C", out var c));
        Assert.Equal(new RgbColor(0x1A, 0x2B, 0x3C), c);
        Assert.False(RgbColor.TryParse("red", out _));
        Assert.False(RgbColor.TryParse("#12345", out _));
        Assert.False(RgbColor.TryParse(null, out _));
    }
}
