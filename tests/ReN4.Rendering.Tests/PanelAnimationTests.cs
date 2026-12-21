namespace ReN4.Rendering.Tests;

public class PanelAnimationTests
{
    private static KeyRenderRequest Template(byte[] gif, bool zone = false) =>
        (zone ? KeyRenderRequest.Zone() : KeyRenderRequest.Key()) with { Icon = new IconSpec { Data = gif, Margin = 0 } };

    [Theory]
    [InlineData(false, 112)]
    [InlineData(true, 176)]
    public void Long_clip_is_sampled_across_the_whole_duration(bool zone, int width)
    {
        var gif = TestImages.BuildGif(4, 4, Enumerable.Range(0, 601).Select(i => (i == 600 ? 1 : 0, 10)).ToArray());
        var result = PanelAnimation.Render(Template(gif, zone), 15);
        Assert.True(result.IsSuccess, result.Error);
        var frames = result.Value!.Frames;
        Assert.Equal(300, frames.Count);
        Assert.Equal(60100, frames.Sum(f => f.DurationMs));
        Assert.Equal(-1, result.Value.RepeatCount);
        Assert.All(frames, frame => Assert.InRange(frame.Jpeg.Length, 1, PanelSurface.MaxJpegBytes));
        using var first = TestImages.DecodeJpeg(frames[0].Jpeg);
        using var last = TestImages.DecodeJpeg(frames[^1].Jpeg);
        Assert.Equal((width, 112), (first.Width, first.Height));
        Assert.True(first.GetPixel(width / 2, 56).Red > 200);
        Assert.True(last.GetPixel(width / 2, 56).Blue > 200);
    }

    [Fact]
    public void Decoded_memory_only_has_to_fit_a_single_frame()
    {
        var gif = TestImages.BuildGif(16, 16, (0, 10), (1, 10), (2, 10));
        var limits = new ImageLimits { MaxDecodedBytes = 16 * 16 * 4 };
        Assert.False(AnimatedImage.Decode(gif, limits).IsSuccess);
        var result = PanelAnimation.Render(Template(gif), 15, limits);
        Assert.Equal(3, result.Value!.Frames.Count);
        Assert.False(PanelAnimation.Render(Template(gif), 15, limits with { MaxDecodedBytes = 1023 }).IsSuccess);
        Assert.False(PanelAnimation.Render(Template(gif), 15, limits with { MaxInputBytes = gif.Length - 1 }).IsSuccess);
    }

    [Fact]
    public void Partial_frames_preserve_the_underlying_canvas_even_when_a_frame_is_dropped()
    {
        var full = TestImages.BuildGif(8, 8, (0, 10));
        var patch = TestImages.BuildGif(4, 4, (1, 10));
        var last = TestImages.BuildGif(2, 2, (2, 10));
        // Append two partial updates to the top left of the original screen.
        var gif = full[..^1].Concat(patch[44..^1]).Concat(last[44..]).ToArray();
        var request = Template(gif) with { Rotation = 0 };
        var result = PanelAnimation.Render(request, 10);
        Assert.True(result.IsSuccess, result.Error);
        var frames = result.Value!.Frames;
        Assert.Equal(3, frames.Count);
        using var second = TestImages.DecodeJpeg(frames[1].Jpeg);
        Assert.True(second.GetPixel(20, 20).Blue > 200);
        Assert.True(second.GetPixel(90, 90).Red > 200);
        var skipped = PanelAnimation.Render(request, 10, new ImageLimits { MaxFrames = 2 });
        Assert.True(skipped.IsSuccess, skipped.Error);
        Assert.Equal(2, skipped.Value!.Frames.Count);
        using var composed = TestImages.DecodeJpeg(skipped.Value.Frames[1].Jpeg);
        Assert.True(composed.GetPixel(8, 8).Green > 200);
        Assert.True(composed.GetPixel(40, 40).Blue > 200);
        Assert.True(composed.GetPixel(90, 90).Red > 200);
    }

    [Fact]
    public void Refuses_bad_inputs_and_observes_cancellation()
    {
        Assert.False(PanelAnimation.Render(Template("GIF89a"u8.ToArray()), 10).IsSuccess);
        Assert.False(PanelAnimation.Render(Template(TestImages.BuildGif(4097, 1, (0, 2))), 10).IsSuccess);
        Assert.False(PanelAnimation.Render(Template([1]), 0).IsSuccess);
        Assert.Throws<OperationCanceledException>(() => PanelAnimation.Render(Template([1]), 10, ct: new CancellationToken(true)));
    }
}
