using System.Diagnostics;
using SkiaSharp;

namespace ReN4.Rendering;

/// <summary>Renders a GIF or WebP to panel JPEGs using one full-size working bitmap.</summary>
public sealed record PanelAnimation(IReadOnlyList<KeyFrame> Frames, int RepeatCount)
{
    // Limit CPU work even for highly compressed inputs. Skia may rewind to reconstruct partial frames.
    private const long MaxPixels = 128L * 1024 * 1024;
    private const int MaxSourceFrames = 4096;

    public static RenderResult<PanelAnimation> Render(KeyRenderRequest template, int maxFps,
        ImageLimits? limits = null, CancellationToken ct = default, Action<TimeSpan, TimeSpan>? timing = null)
    {
        limits ??= ImageLimits.Default;
        if (template.Icon?.Data is not { Length: > 0 } data || data.Length > limits.MaxInputBytes)
            return RenderResult<PanelAnimation>.Fail("La animación está vacía o supera el límite de entrada.");
        if (maxFps is < 1 or > 30 || limits.MaxFrames < 1)
            return RenderResult<PanelAnimation>.Fail("El límite de cuadros no es válido.");

        ct.ThrowIfCancellationRequested();
        var started = timing is null ? 0 : Stopwatch.GetTimestamp();
        var composition = TimeSpan.Zero;
        using var codec = SKCodec.Create(new SKMemoryStream(data));
        if (codec is null) return RenderResult<PanelAnimation>.Fail("No se pudo leer la animación.");
        var size = codec.Info;
        long pixels = (long)size.Width * size.Height;
        if (size.Width <= 0 || size.Height <= 0 || size.Width > limits.MaxFrameWidth
            || size.Height > limits.MaxFrameHeight || pixels > limits.MaxDecodedBytes / 4)
            return RenderResult<PanelAnimation>.Fail("Un cuadro supera el tamaño permitido.");

        var info = new SKImageInfo(size.Width, size.Height, SKColorType.Rgba8888, SKAlphaType.Premul);
        using var bitmap = new SKBitmap(info);
        // For exceptionally long clips keep a still rather than allocate unbounded metadata.
        // Counted from the blocks: just asking the codec takes quadratic time for some of those.
        var metadata = AnimationFrames.Count(data, MaxSourceFrames) > MaxSourceFrames ? [] : codec.FrameInfo;
        int[] delays = metadata.Length == 0
            ? [AnimatedImage.DefaultDelayMs]
            : metadata.Select(f => AnimatedImage.NormalizeDelay(f.Duration)).ToArray();
        if (delays.Sum(d => (long)d) > int.MaxValue)
            return RenderResult<PanelAnimation>.Fail("La animación dura demasiado.");

        var budget = Math.Max(1, MaxPixels / pixels);
        var plan = AnimatedImage.Sample(delays, maxFps, (int)Math.Min(limits.MaxFrames, budget));
        var frames = new List<KeyFrame>(plan.Count);
        var previous = -1;
        var pending = new Stack<int>();
        var minimum = (int)Math.Ceiling(1000d / maxFps);
        foreach (var (index, duration) in plan)
        {
            ct.ThrowIfCancellationRequested();
            // A skipped frame may still be needed to compose a later partial update. Walk back to
            // the canvas we have, or to an independent frame, and only encode the sampled result.
            for (var i = index; i >= 0 && i != previous;)
            {
                pending.Push(i);
                var required = metadata.Length == 0 ? -1 : metadata[i].RequiredFrame;
                if (required >= i) return RenderResult<PanelAnimation>.Fail("La secuencia de cuadros no es válida.");
                i = required;
            }
            if (pending.Count > budget) break;

            while (pending.TryPop(out var i))
            {
                ct.ThrowIfCancellationRequested();
                budget--;
                var reuse = previous >= 0 && metadata[i].RequiredFrame == previous;
                if (!reuse) bitmap.Erase(SKColors.Transparent);
                var options = reuse ? new SKCodecOptions(i, previous) : new SKCodecOptions(i);
                var result = codec.GetPixels(info, bitmap.GetPixels(), options);
                if (result is not (SKCodecResult.Success or SKCodecResult.IncompleteInput))
                    return RenderResult<PanelAnimation>.Fail($"No se pudo leer el cuadro {i + 1}.");
                previous = i;
            }
            bitmap.NotifyPixelsChanged();
            var beforeRender = timing is null ? 0 : Stopwatch.GetTimestamp();
            var rendered = KeyRenderer.RenderBitmap(template, bitmap);
            if (timing is not null) composition += Stopwatch.GetElapsedTime(beforeRender);
            if (rendered.Value is not { } image) return RenderResult<PanelAnimation>.Fail(rendered.Error!);
            frames.Add(new KeyFrame(image.Jpeg, Math.Max(minimum, duration), image.Quality));
        }

        timing?.Invoke(Stopwatch.GetElapsedTime(started) - composition, composition);
        return RenderResult<PanelAnimation>.Ok(new PanelAnimation(frames, codec.RepetitionCount));
    }
}
