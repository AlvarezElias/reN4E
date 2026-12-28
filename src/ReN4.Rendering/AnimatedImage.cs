using SkiaSharp;

namespace ReN4.Rendering;

/// <summary>Fully composed frames of an animated GIF or WebP.</summary>
public sealed class AnimatedImage : IDisposable
{
    /// <summary>Delays below this are treated as <see cref="DefaultDelayMs"/>, like browsers do.</summary>
    public const int MinDelayMs = 20;
    public const int DefaultDelayMs = 100;

    private readonly SKBitmap[] _frames;

    private AnimatedImage(SKBitmap[] frames, int[] delaysMs, int repeatCount)
    {
        _frames = frames;
        DelaysMs = delaysMs;
        RepeatCount = repeatCount;
    }

    public int Width => _frames[0].Width;
    public int Height => _frames[0].Height;
    public int FrameCount => _frames.Length;
    public IReadOnlyList<SKBitmap> Frames => _frames;
    public IReadOnlyList<int> DelaysMs { get; }
    /// <summary>-1 loops forever, 0 plays once, N repeats N more times (SKCodec convention).</summary>
    public int RepeatCount { get; }
    public bool IsAnimated => _frames.Length > 1;
    public int TotalDurationMs => DelaysMs.Sum();

    public static int NormalizeDelay(int delayMs) => delayMs < MinDelayMs ? DefaultDelayMs : delayMs;

    public static RenderResult<AnimatedImage> Decode(byte[] data, ImageLimits? limits = null)
    {
        limits ??= ImageLimits.Default;
        if (data is not { Length: > 0 }) return RenderResult<AnimatedImage>.Fail("La imagen está vacía.");
        if (data.Length > limits.MaxInputBytes) return RenderResult<AnimatedImage>.Fail("La imagen es demasiado grande.");
        if (ImageLoader.LooksLikeSvg(data)) return RenderResult<AnimatedImage>.Fail(ImageLoader.SvgNotSupported);
        // Before the codec: it must never be asked about the frames of a file with too many.
        if (AnimationFrames.Count(data, limits.MaxFrames) > limits.MaxFrames)
            return RenderResult<AnimatedImage>.Fail($"La animación tiene demasiados cuadros; el máximo es {limits.MaxFrames}.");

        using var codec = SKCodec.Create(new SKMemoryStream(data));
        if (codec is null)
            return RenderResult<AnimatedImage>.Fail("No se pudo leer la imagen: formato no soportado o archivo dañado.");

        var size = codec.Info;
        if (size.Width <= 0 || size.Height <= 0
            || size.Width > limits.MaxFrameWidth || size.Height > limits.MaxFrameHeight)
            return RenderResult<AnimatedImage>.Fail($"Los cuadros superan el máximo de {limits.MaxFrameWidth}×{limits.MaxFrameHeight} píxeles.");

        var frameInfos = codec.FrameInfo;
        var count = Math.Max(1, frameInfos.Length);
        if (count > limits.MaxFrames)
            return RenderResult<AnimatedImage>.Fail($"La animación tiene {count} cuadros; el máximo es {limits.MaxFrames}.");
        // Checked before any allocation: the whole decoded animation must fit.
        if ((long)count * size.Width * size.Height * 4 > limits.MaxDecodedBytes)
            return RenderResult<AnimatedImage>.Fail("La animación supera el máximo de memoria permitido al decodificarse.");

        var info = new SKImageInfo(size.Width, size.Height, SKColorType.Rgba8888, SKAlphaType.Premul);
        var frames = new List<SKBitmap>(count);
        var delays = new int[count];
        try
        {
            for (var i = 0; i < count; i++)
            {
                var bitmap = new SKBitmap(info);
                frames.Add(bitmap);
                var options = new SKCodecOptions(i);
                if (frameInfos.Length > 0)
                {
                    var required = frameInfos[i].RequiredFrame;
                    if (required >= 0 && required < i)
                    {
                        // Start from the already composed prior frame so partial frames keep what's underneath.
                        frames[required].GetPixelSpan().CopyTo(bitmap.GetPixelSpan());
                        options = new SKCodecOptions(i, required);
                    }
                    delays[i] = NormalizeDelay(frameInfos[i].Duration);
                }
                else
                {
                    delays[i] = DefaultDelayMs;
                }

                var code = codec.GetPixels(info, bitmap.GetPixels(), options);
                if (code is not (SKCodecResult.Success or SKCodecResult.IncompleteInput))
                {
                    foreach (var f in frames) f.Dispose();
                    return RenderResult<AnimatedImage>.Fail($"No se pudo decodificar el cuadro {i + 1}: archivo dañado.");
                }
            }
        }
        catch
        {
            foreach (var f in frames) f.Dispose();
            throw;
        }

        return RenderResult<AnimatedImage>.Ok(new AnimatedImage([.. frames], delays, codec.RepetitionCount));
    }

    /// <summary>
    /// Renders every frame as a rotated JPEG. Frames faster than <paramref name="maxFps"/> are merged into the
    /// previous kept frame, whose delay grows accordingly.
    /// </summary>
    public RenderResult<IReadOnlyList<KeyFrame>> ToKeyFrames(KeyRenderRequest template, int maxFps = 15)
    {
        if (maxFps <= 0) return RenderResult<IReadOnlyList<KeyFrame>>.Fail("El límite de cuadros por segundo debe ser mayor que cero.");
        var kept = Sample(DelaysMs, maxFps, DelaysMs.Count);
        var result = new List<KeyFrame>(kept.Count);
        foreach (var (index, duration) in kept)
        {
            var rendered = KeyRenderer.RenderBitmap(template, _frames[index]);
            if (!rendered.IsSuccess) return RenderResult<IReadOnlyList<KeyFrame>>.Fail(rendered.Error!);
            result.Add(new KeyFrame(rendered.Value!.Jpeg, duration, rendered.Value.Quality));
        }
        return RenderResult<IReadOnlyList<KeyFrame>>.Ok(result);
    }

    internal static List<(int Index, int Duration)> Sample(IReadOnlyList<int> delays, int maxFps, int limit)
    {
        var minInterval = 1000.0 / maxFps;
        var kept = new List<(int Index, int Duration)>();
        double clock = 0, lastKeptStart = double.NegativeInfinity;
        for (var i = 0; i < delays.Count; i++)
        {
            // Small tolerance so 15 fps accepts 66 ms frames (66.7 ms nominal).
            if (clock - lastKeptStart >= minInterval - 1)
            {
                kept.Add((i, delays[i]));
                lastKeptStart = clock;
            }
            else
            {
                var last = kept[^1];
                kept[^1] = (last.Index, last.Duration + delays[i]);
            }
            clock += delays[i];
        }

        // Keep motion even when the entire clip fits inside one sampling interval.
        if (kept.Count == 1 && delays.Count > 1)
        {
            var last = delays.Count - 1;
            kept[0] = (0, kept[0].Duration - delays[last]);
            kept.Add((last, delays[last]));
        }

        if (kept.Count <= limit) return kept;

        // Spread the budget across the entire clip, preserving elapsed time and the final pose.
        var sampled = new List<(int, int)>(limit);
        for (var i = 0; i < limit; i++)
        {
            var start = i * kept.Count / limit;
            var end = (i + 1) * kept.Count / limit;
            var duration = 0;
            for (var n = start; n < end; n++) duration += kept[n].Duration;
            sampled.Add((i == limit - 1 && limit > 1 ? delays.Count - 1 : kept[start].Index, duration));
        }
        return sampled;
    }

    public void Dispose()
    {
        foreach (var f in _frames) f.Dispose();
    }
}
