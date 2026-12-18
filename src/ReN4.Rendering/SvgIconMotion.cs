using System.Globalization;
using System.Xml;
using System.Xml.Linq;
using SkiaSharp;

namespace ReN4.Rendering;

public static partial class SvgIconRasterizer
{
    public static bool IsAnimated(string body) => body?.Contains("<animate", StringComparison.Ordinal) == true;

    public static RenderResult<byte[]> RenderIcon(string body, double width, double height, string color, int size, CancellationToken ct = default) =>
        IsAnimated(body) ? RenderMotion(body, width, height, color, size, false, ct) : RenderPng(body, width, height, color, size);

    // Evaluate a bounded subset of SMIL as numbers only. Never pass markup to a browser or an external renderer.
    private sealed record Track(XElement Target, string Name, string? Transform, float Start, float Duration,
        bool Loop, float[][] Values, float[] Times, float[][]? Curves, string? Initial)
    {
        public void Apply(float seconds)
        {
            if (seconds < Start)
            {
                Target.SetAttributeValue(Name, Initial);
                return;
            }
            var t = (seconds - Start) / Duration;
            t = Loop ? t % 1 : Math.Min(1, t);
            var index = 0;
            while (index < Times.Length - 2 && t >= Times[index + 1]) index++;
            var fraction = (t - Times[index]) / (Times[index + 1] - Times[index]);
            if (Curves is not null) fraction = Ease(Curves[index], fraction);
            var values = Values[index].Select((n, j) =>
                (n + fraction * (Values[index + 1][j] - n)).ToString("G9", CultureInfo.InvariantCulture));
            var value = string.Join(" ", values);
            Target.SetAttributeValue(Name, Transform is null ? value : $"{Transform}({value})");
        }

        private static float Ease(float[] curve, float x)
        {
            static float Cubic(float t, float a, float b) =>
                3 * (1 - t) * (1 - t) * t * a + 3 * (1 - t) * t * t * b + t * t * t;
            float lo = 0, hi = 1;
            for (var i = 0; i < 14; i++)
            {
                var t = (lo + hi) / 2;
                if (Cubic(t, curve[0], curve[2]) < x) lo = t;
                else hi = t;
            }
            return Cubic((lo + hi) / 2, curve[1], curve[3]);
        }
    }

    private static float Seconds(string text) => text.EndsWith("ms", StringComparison.Ordinal)
        ? Number(text[..^2]) / 1000 : Number(text.EndsWith('s') ? text[..^1] : text);

    private static Track ReadTrack(XElement e)
    {
        if (e.Name.Namespace != SvgNamespace || e.Parent?.Parent is null || e.HasElements ||
            e.Attributes().Any(a => a.Name.Namespace != XNamespace.None || a.Name.LocalName is not
                ("attributeName" or "type" or "values" or "dur" or "repeatCount" or "begin" or "fill" or "from" or "to" or
                "keyTimes" or "keySplines" or "calcMode" or "id"))) throw Unsupported();
        var target = e.Parent;
        var name = Attr(e, "attributeName") ?? throw Unsupported();
        var initial = Attr(target, name switch
        {
            "transform" or "opacity" or "stroke-opacity" or "fill-opacity" or "stroke-width" or "stroke-dashoffset"
                or "stroke-dasharray" or "r" or "cx" or "cy" or "x" or "y" or "width" or "height" => name,
            _ => throw Unsupported()
        });
        var transform = e.Name.LocalName == "animateTransform" ? Attr(e, "type") ?? throw Unsupported() : null;
        if ((name == "transform") != (transform is not null) || transform is not (null or "rotate" or "scale" or "translate"))
            throw Unsupported();
        var duration = Seconds(Attr(e, "dur") ?? throw Unsupported());
        var start = Seconds(Attr(e, "begin") ?? "0");
        if (duration is < 0.05f or > 6 || start < 0 || start + duration > 6 ||
            Attr(e, "repeatCount") is not (null or "indefinite" or "1")) throw Unsupported();
        var loop = Attr(e, "repeatCount") == "indefinite";
        var raw = Attr(e, "values") ?? (Attr(e, "from") ?? initial ?? throw Unsupported()) + ";" + (Attr(e, "to") ?? throw Unsupported());
        var values = raw.Split(';').Select(Numbers).ToArray();
        if (values.Length is < 2 or > 32 || values.Any(v => v.Length is 0 or > 16 || v.Length != values[0].Length ||
            v.Any(n => Math.Abs(n) > 10000))) throw Unsupported();
        var length = values[0].Length;
        if (transform switch
        {
            "rotate" => length is not (1 or 3),
            "translate" or "scale" => length is not (1 or 2),
            _ when name == "stroke-dasharray" => values.Any(v => v.Any(n => n < 0) || v.Sum() < 0.01f),
            _ => length != 1
        }) throw Unsupported();
        var times = Attr(e, "keyTimes")?.Split(';').Select(Number).ToArray() ??
            Enumerable.Range(0, values.Length).Select(i => (float)i / (values.Length - 1)).ToArray();
        if (times.Length != values.Length || times[0] != 0 || times[^1] != 1 ||
            times.Zip(times.Skip(1)).Any(pair => pair.First >= pair.Second)) throw Unsupported();
        var curves = Attr(e, "keySplines")?.Split(';').Select(Numbers).ToArray();
        if (Attr(e, "calcMode") is not (null or "linear" or "spline") ||
            (Attr(e, "calcMode") == "spline") != (curves is not null) ||
            curves is not null && (curves.Length != times.Length - 1 || curves.Any(c => c.Length != 4 || c.Any(n => n is < 0 or > 1))))
            throw Unsupported();
        e.Remove();
        return new Track(target, name, transform, start, duration, loop, values, times, curves, initial);
    }

    private static RenderResult<byte[]> RenderMotion(string body, double width, double height, string color, int size,
        bool probe, CancellationToken ct)
    {
        if (size is < MinSize or > 256 || body.Length > 16000 || color.Length != 7 || color[0] != '#' ||
            !SKColor.TryParse(color, out var current) || !(width is >= 1 and <= 1024 && height is >= 1 and <= 1024))
            return RenderResult<byte[]>.Fail(NotSupported);
        try
        {
            var root = Parse(body);
            var elements = root.Descendants().ToArray();
            var nodes = elements.Where(e => e.Name.LocalName is "animate" or "animateTransform").ToArray();
            if (elements.Length > 128 || nodes.Length is 0 or > 32) throw Unsupported();
            var tracks = nodes.Select(ReadTrack).ToArray();
            if (tracks.DistinctBy(t => (t.Target, t.Name)).Count() != tracks.Length) throw Unsupported();
            var seconds = tracks.Max(t => t.Start + t.Duration);
            // Align simultaneous loops when their common period fits in our six-second limit.
            var loops = tracks.Where(t => t.Loop).ToArray();
            if (loops.Length > 1)
            {
                for (var multiple = 1; multiple * seconds <= 6; multiple++)
                {
                    var period = multiple * seconds;
                    if (loops.All(t => Math.Abs(period / t.Duration - Math.Round(period / t.Duration)) < 0.001))
                    {
                        seconds = period;
                        break;
                    }
                }
            }
            var count = Math.Clamp((int)Math.Round(seconds * 12), 2, 72);
            var loop = tracks.Any(t => t.Loop);
            using var output = new MemoryStream();
            using var writer = new BinaryWriter(output);
            // Extended WebP with independent full frames and alpha. Skia encodes each image.
            writer.Write("RIFF"u8);
            writer.Write(0);
            writer.Write("WEBPVP8X"u8);
            writer.Write(10);
            writer.Write(0x12);
            Write24(writer, size - 1);
            Write24(writer, size - 1);
            writer.Write("ANIM"u8);
            writer.Write(6);
            writer.Write(0);
            writer.Write((ushort)(loop ? 0 : 1));
            for (var i = 0; i < count; i++)
            {
                ct.ThrowIfCancellationRequested();
                foreach (var track in tracks) track.Apply(seconds * i / (loop ? count : count - 1));
                using var bitmap = DrawFrame(root, width, height, size, current);
                if (probe) return RenderResult<byte[]>.Ok([]);
                using var image = SKImage.FromBitmap(bitmap);
                using var data = image.Encode(SKEncodedImageFormat.Webp, 100);
                if (data is null) throw Unsupported();
                var payload = data.AsSpan()[12..];
                if (payload.StartsWith("VP8X"u8)) payload = payload[18..];
                if (!payload.StartsWith("VP8L"u8) && !payload.StartsWith("VP8 "u8) && !payload.StartsWith("ALPH"u8))
                    throw Unsupported();
                writer.Write("ANMF"u8);
                writer.Write(16 + payload.Length);
                Write24(writer, 0);
                Write24(writer, 0);
                Write24(writer, size - 1);
                Write24(writer, size - 1);
                Write24(writer, (int)Math.Round(seconds * 1000 / count));
                writer.Write((byte)2);
                writer.Write(payload);
            }
            output.Position = 4;
            writer.Write((int)output.Length - 8);
            return RenderResult<byte[]>.Ok(output.ToArray());
        }
        catch (Exception ex) when (ex is XmlException or UnsupportedSvgException)
        {
            return RenderResult<byte[]>.Fail(NotSupported);
        }
    }

    private static void Write24(BinaryWriter writer, int value)
    {
        writer.Write((ushort)value);
        writer.Write((byte)(value >> 16));
    }
}
