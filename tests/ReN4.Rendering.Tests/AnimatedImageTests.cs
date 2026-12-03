namespace ReN4.Rendering.Tests;

public class AnimatedImageTests
{
    private static AnimatedImage Decode(byte[] gif, ImageLimits? limits = null)
    {
        var r = AnimatedImage.Decode(gif, limits);
        Assert.True(r.IsSuccess, r.Error);
        return r.Value!;
    }

    [Fact]
    public void Two_frame_gif_has_frames_and_delays()
    {
        using var anim = Decode(TestImages.BuildGif(4, 4, (0, 5), (1, 20)));
        Assert.Equal(2, anim.FrameCount);
        Assert.True(anim.IsAnimated);
        Assert.Equal((4, 4), (anim.Width, anim.Height));
        Assert.Equal([50, 200], anim.DelaysMs);
        Assert.Equal(250, anim.TotalDurationMs);
    }

    [Fact]
    public void Frames_have_the_right_colors()
    {
        using var anim = Decode(TestImages.BuildGif(4, 4, (0, 10), (1, 10)));
        var first = anim.Frames[0].GetPixel(2, 2);
        var second = anim.Frames[1].GetPixel(2, 2);
        Assert.True(first.Red > 200 && first.Blue < 60, first.ToString());
        Assert.True(second.Blue > 200 && second.Red < 60, second.ToString());
    }

    [Fact]
    public void Gif_loops_forever()
    {
        using var anim = Decode(TestImages.BuildGif(4, 4, (0, 10), (1, 10)));
        Assert.Equal(-1, anim.RepeatCount);
    }

    [Theory]
    [InlineData(0, 100)]
    [InlineData(1, 100)]
    public void Short_delays_become_100ms(int delayCs, int expectedMs)
    {
        using var anim = Decode(TestImages.BuildGif(4, 4, (0, delayCs), (1, 10)));
        Assert.Equal(expectedMs, anim.DelaysMs[0]);
        Assert.Equal(100, anim.DelaysMs[1]);
    }

    [Fact]
    public void Delay_of_exactly_20ms_is_kept()
    {
        using var anim = Decode(TestImages.BuildGif(4, 4, (0, 2), (1, 3)));
        Assert.Equal([20, 30], anim.DelaysMs);
    }

    [Fact]
    public void Too_many_frames_are_rejected()
    {
        var gif = TestImages.BuildGif(1, 1, Enumerable.Repeat((0, 10), 301).ToArray());
        var r = AnimatedImage.Decode(gif);
        Assert.False(r.IsSuccess);
        Assert.Contains("300", r.Error);
    }

    [Fact]
    public void Exactly_300_frames_are_accepted()
    {
        var gif = TestImages.BuildGif(1, 1, Enumerable.Repeat((0, 10), 300).ToArray());
        using var anim = Decode(gif);
        Assert.Equal(300, anim.FrameCount);
    }

    [Fact]
    public void Frames_wider_than_4096_are_rejected()
    {
        var r = AnimatedImage.Decode(TestImages.BuildGif(4097, 1, (0, 10), (1, 10)));
        Assert.False(r.IsSuccess);
        Assert.Contains("4096", r.Error);
    }

    [Fact]
    public void Decoded_memory_over_limit_is_rejected()
    {
        var r = AnimatedImage.Decode(
            TestImages.BuildGif(4, 4, (0, 10), (1, 10)),
            new ImageLimits { MaxDecodedBytes = 2 * 4 * 4 * 4 - 1 });
        Assert.False(r.IsSuccess);
        Assert.Contains("memoria", r.Error);
    }

    [Fact]
    public void Memory_limit_allows_exact_fit()
    {
        using var anim = Decode(
            TestImages.BuildGif(4, 4, (0, 10), (1, 10)),
            new ImageLimits { MaxDecodedBytes = 2 * 4 * 4 * 4 });
        Assert.Equal(2, anim.FrameCount);
    }

    [Fact]
    public void Truncated_gif_does_not_throw()
    {
        var gif = TestImages.BuildGif(4, 4, (0, 10), (1, 10));
        var r = AnimatedImage.Decode(gif[..30]);
        Assert.False(r.IsSuccess);
    }

    [Fact]
    public void Svg_is_rejected_for_animations_too()
    {
        var r = AnimatedImage.Decode("<svg xmlns=\"http://www.w3.org/2000/svg\"/>"u8.ToArray());
        Assert.Equal(ImageLoader.SvgNotSupported, r.Error);
    }

    [Fact]
    public void ToKeyFrames_renders_every_frame_with_delays()
    {
        using var anim = Decode(TestImages.BuildGif(4, 4, (0, 10), (1, 20)));
        var r = anim.ToKeyFrames(KeyRenderRequest.Key() with { Rotation = 0, Icon = new IconSpec { Data = [], Margin = 0 } }, maxFps: 15);
        Assert.True(r.IsSuccess, r.Error);
        var frames = r.Value!;
        Assert.Equal([100, 200], frames.Select(f => f.DurationMs));
        Assert.All(frames, f => Assert.True(f.Jpeg.Length <= PanelSurface.MaxJpegBytes));

        using var a = TestImages.DecodeJpeg(frames[0].Jpeg);
        using var b = TestImages.DecodeJpeg(frames[1].Jpeg);
        Assert.True(a.GetPixel(56, 56).Red > 200);
        Assert.True(b.GetPixel(56, 56).Blue > 200);
    }

    [Fact]
    public void ToKeyFrames_applies_rotation()
    {
        using var anim = Decode(TestImages.BuildGif(4, 4, (0, 10), (1, 10)));
        var request = KeyRenderRequest.Key() with
        {
            Rotation = 180,
            Background = BackgroundSpec.Gradient(new RgbColor(0, 255, 0), RgbColor.White),
            Icon = new IconSpec { Data = [], Margin = 30 },
        };
        var frames = anim.ToKeyFrames(request).Value!;
        using var bmp = TestImages.DecodeJpeg(frames[0].Jpeg);
        // Gradient starts green at the top; after rotating 180 degrees the top-left is the white end.
        Assert.True(bmp.GetPixel(2, 2).Red > 200);
    }

    [Fact]
    public void ToKeyFrames_merges_frames_faster_than_max_fps()
    {
        // 10 frames of 40 ms at 10 fps (100 ms min): kept frames start at 0, 120 (3 frames), ...
        var gif = TestImages.BuildGif(4, 4, Enumerable.Range(0, 10).Select(i => (i % 2, 4)).ToArray());
        using var anim = Decode(gif);
        var frames = anim.ToKeyFrames(KeyRenderRequest.Key() with { Icon = new IconSpec { Data = [], Margin = 0 } }, maxFps: 10).Value!;
        Assert.True(frames.Count < 10);
        Assert.Equal(anim.TotalDurationMs, frames.Sum(f => f.DurationMs));
        Assert.All(frames.Take(frames.Count - 1), f => Assert.True(f.DurationMs >= 90));
    }

    [Fact]
    public void ToKeyFrames_keeps_all_frames_when_slow_enough()
    {
        var gif = TestImages.BuildGif(4, 4, Enumerable.Repeat((0, 10), 6).ToArray());
        using var anim = Decode(gif);
        var frames = anim.ToKeyFrames(KeyRenderRequest.Key() with { Icon = new IconSpec { Data = [], Margin = 0 } }, maxFps: 15).Value!;
        Assert.Equal(6, frames.Count);
    }

    [Fact]
    public void ToKeyFrames_rejects_non_positive_fps()
    {
        using var anim = Decode(TestImages.BuildGif(4, 4, (0, 10), (1, 10)));
        Assert.False(anim.ToKeyFrames(KeyRenderRequest.Key(), maxFps: 0).IsSuccess);
    }
}
