using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using SkiaSharp;

namespace ReN4.Rendering;

/// <summary>
/// A deliberately small SVG renderer for the body of one monochrome icon (the fragment Iconify serves). It only draws the
/// elements it knows: any other element, and any paint or transform it cannot read, makes the whole icon be rejected, so a
/// hostile SVG (script, external image, style, gradient...) never gets near anything. Unknown presentation attributes (for
/// example <c>display</c>) are ignored, not rejected. DTDs are refused and no external resource is ever opened.
/// </summary>
public static partial class SvgIconRasterizer
{
    public const int MinSize = 8;
    public const int MaxSize = 1024;
    public const int MaxBodyChars = 200_000;
    private const int MaxElements = 2_000;
    private const int MaxDepth = 32;
    private const int MaxPathChars = 100_000;
    private const string SvgNamespace = "http://www.w3.org/2000/svg";

    /// <summary>The message shown for an icon that cannot be drawn safely.</summary>
    public const string NotSupported = "El icono no es compatible (usa elementos que reN4 no dibuja).";

    /// <summary>Draws the icon on a transparent <paramref name="size"/>×<paramref name="size"/> PNG. <paramref name="color"/> is <c>#RRGGBB</c>.</summary>
    public static RenderResult<byte[]> RenderPng(string body, double width, double height, string color, int size)
    {
        if (size is < MinSize or > MaxSize)
        {
            return RenderResult<byte[]>.Fail($"El tamaño debe estar entre {MinSize} y {MaxSize} píxeles.");
        }

        if (!SKColor.TryParse(color, out var current) || color.Length != 7 || color[0] != '#')
        {
            return RenderResult<byte[]>.Fail("El color debe tener la forma #RRGGBB.");
        }

        if (!(width > 0 && height > 0 && width <= 10_000 && height <= 10_000))
        {
            return RenderResult<byte[]>.Fail("El icono declara un tamaño no válido.");
        }

        if (string.IsNullOrWhiteSpace(body) || body.Length > MaxBodyChars)
        {
            return RenderResult<byte[]>.Fail(NotSupported);
        }

        XElement root;
        try
        {
            root = Parse(body);
        }
        catch (XmlException)
        {
            return RenderResult<byte[]>.Fail(NotSupported);
        }

        try
        {
            using var bitmap = DrawFrame(root, width, height, size, current);
            using var image = SKImage.FromBitmap(bitmap);
            using var data = image.Encode(SKEncodedImageFormat.Png, 100);
            return RenderResult<byte[]>.Ok(data.ToArray());
        }
        catch (UnsupportedSvgException)
        {
            return RenderResult<byte[]>.Fail(NotSupported);
        }
    }

    private static SKBitmap DrawFrame(XElement root, double width, double height, int size, SKColor current)
    {
        var bitmap = new SKBitmap(new SKImageInfo(size, size, SKColorType.Rgba8888, SKAlphaType.Premul));
        try
        {
            using (var canvas = new SKCanvas(bitmap))
            {
                canvas.Clear(SKColors.Transparent);
                var scale = (float)(size / Math.Max(width, height));
                canvas.Translate((float)((size - width * scale) / 2), (float)((size - height * scale) / 2));
                canvas.Scale(scale);
                var drawer = new Drawer(canvas, current);
                drawer.DrawChildren(root, Style.Initial, 0);
            }
            return bitmap;
        }
        catch
        {
            bitmap.Dispose();
            throw;
        }
    }

    /// <summary>True when the icon can be drawn. Used by the search to leave out the ones that cannot.</summary>
    public static bool IsSupported(string body, double width, double height) =>
        IsAnimated(body) ? RenderMotion(body, width, height, "#000000", MinSize, true, default).IsSuccess
            : RenderPng(body, width, height, "#000000", MinSize).IsSuccess;

    private static XElement Parse(string body)
    {
        var settings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            IgnoreComments = true,
            IgnoreProcessingInstructions = true,
            MaxCharactersFromEntities = 0,
            MaxCharactersInDocument = MaxBodyChars + 200,
        };
        var wrapped = $"<svg xmlns=\"{SvgNamespace}\">{body}</svg>";

        // Building the tree is quadratic with nesting, so the limits are checked first, on a plain forward-only pass.
        using (var scan = XmlReader.Create(new StringReader(wrapped), settings))
        {
            var elements = 0;
            while (scan.Read())
            {
                if (scan.NodeType == XmlNodeType.Element && (++elements > MaxElements || scan.Depth > MaxDepth + 1))
                {
                    throw new XmlException("Demasiados elementos o demasiado anidados.");
                }
            }
        }

        using var reader = XmlReader.Create(new StringReader(wrapped), settings);
        return XDocument.Load(reader, LoadOptions.None).Root!;
    }

    private sealed class UnsupportedSvgException : Exception;

    private static UnsupportedSvgException Unsupported() => new();

    private sealed record Style(
        SKColor? Fill, SKColor? Stroke, float StrokeWidth, SKStrokeCap Cap, SKStrokeJoin Join, bool EvenOdd, float FillOpacity, float StrokeOpacity, float[]? Dashes = null, float Offset = 0)
    {
        public static Style Initial { get; } = new(null, null, 1f, SKStrokeCap.Butt, SKStrokeJoin.Miter, false, 1f, 1f);
    }

    private sealed class Drawer(SKCanvas canvas, SKColor current)
    {
        private int _elements;

        // The root has no paint of its own: Iconify icons are filled with currentColor unless they say otherwise.
        public void DrawChildren(XElement parent, Style style, int depth)
        {
            if (depth == 0)
            {
                style = style with { Fill = current };
            }

            if (depth > MaxDepth)
            {
                throw Unsupported();
            }

            foreach (var child in parent.Elements())
            {
                Draw(child, style, depth + 1);
            }
        }

        private void Draw(XElement element, Style parent, int depth)
        {
            if (++_elements > MaxElements || element.Name.Namespace != SvgNamespace)
            {
                throw Unsupported();
            }

            var name = element.Name.LocalName;
            if (name is not ("g" or "path" or "circle" or "ellipse" or "rect" or "line" or "polyline" or "polygon"))
            {
                throw Unsupported();
            }

            foreach (var attribute in element.Attributes())
            {
                // A style attribute or a reference to something else is not drawn: reject instead of guessing.
                if (attribute.IsNamespaceDeclaration
                    ? attribute.Value != SvgNamespace
                    : attribute.Name.Namespace != XNamespace.None || attribute.Name.LocalName is "style" or "href" or "filter" or "mask" or "clip-path")
                {
                    throw Unsupported();
                }
            }

            var style = Inherit(element, parent);
            var saved = canvas.Save();
            try
            {
                if (Attr(element, "transform") is { } transform)
                {
                    foreach (var matrix in ParseTransform(transform))
                    {
                        var m = matrix;
                        canvas.Concat(in m);
                    }
                }

                var opacity = Attr(element, "opacity") is { } o ? Clamp01(Number(o)) : 1f;
                if (opacity < 1f)
                {
                    using var layer = new SKPaint { Color = SKColors.White.WithAlpha((byte)Math.Round(opacity * 255)) };
                    canvas.SaveLayer(layer);
                }

                if (name == "g")
                {
                    if (depth > MaxDepth)
                    {
                        throw Unsupported();
                    }

                    foreach (var child in element.Elements())
                    {
                        Draw(child, style, depth + 1);
                    }
                }
                else
                {
                    if (element.HasElements) throw Unsupported();
                    using var path = BuildPath(element, name);
                    Paint(path, style);
                }
            }
            finally
            {
                canvas.RestoreToCount(saved);
            }
        }

        private void Paint(SKPath path, Style style)
        {
            if (style.Fill is { } fill)
            {
                path.FillType = style.EvenOdd ? SKPathFillType.EvenOdd : SKPathFillType.Winding;
                using var paint = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Fill, Color = Faded(fill, style.FillOpacity) };
                canvas.DrawPath(path, paint);
            }

            if (style.Stroke is { } stroke && style.StrokeWidth > 0)
            {
                using var paint = new SKPaint
                {
                    IsAntialias = true,
                    Style = SKPaintStyle.Stroke,
                    StrokeWidth = style.StrokeWidth,
                    StrokeCap = style.Cap,
                    StrokeJoin = style.Join,
                    Color = Faded(stroke, style.StrokeOpacity),
                };
                using var dash = style.Dashes is { } pattern ? SKPathEffect.CreateDash(pattern, style.Offset) : null;
                paint.PathEffect = dash;
                canvas.DrawPath(path, paint);
            }
        }

        private Style Inherit(XElement e, Style parent)
        {
            var style = parent;
            if (Attr(e, "stroke-dasharray") is { } pattern && pattern != "none")
            {
                var parts = Numbers(pattern);
                if (parts.Length is 0 or > 32 || parts.Any(n => n is < 0 or > 10000) || parts.Sum() < 0.01f)
                    throw Unsupported();
                style = style with { Dashes = parts.Length % 2 == 0 ? parts : [.. parts, .. parts] };
            }
            if (Attr(e, "stroke-dashoffset") is { } offset) style = style with { Offset = Number(offset) };
            if (Attr(e, "fill") is { } fill) style = style with { Fill = Paint(fill, parent.Fill) };
            if (Attr(e, "stroke") is { } stroke) style = style with { Stroke = Paint(stroke, parent.Stroke) };
            if (Attr(e, "stroke-width") is { } width) style = style with { StrokeWidth = Math.Max(0, Number(width)) };
            if (Attr(e, "fill-opacity") is { } fo) style = style with { FillOpacity = Clamp01(Number(fo)) };
            if (Attr(e, "stroke-opacity") is { } so) style = style with { StrokeOpacity = Clamp01(Number(so)) };
            if (Attr(e, "fill-rule") is { } rule)
            {
                style = style with { EvenOdd = rule switch { "evenodd" => true, "nonzero" => false, _ => throw Unsupported() } };
            }

            if (Attr(e, "stroke-linecap") is { } cap)
            {
                style = style with { Cap = cap switch { "butt" => SKStrokeCap.Butt, "round" => SKStrokeCap.Round, "square" => SKStrokeCap.Square, _ => throw Unsupported() } };
            }

            if (Attr(e, "stroke-linejoin") is { } join)
            {
                style = style with { Join = join switch { "miter" => SKStrokeJoin.Miter, "round" => SKStrokeJoin.Round, "bevel" => SKStrokeJoin.Bevel, _ => throw Unsupported() } };
            }

            return style;
        }

        private SKColor? Paint(string value, SKColor? inherited)
        {
            value = value.Trim();
            if (value == "none") return null;
            if (value == "inherit") return inherited;
            if (string.Equals(value, "currentColor", StringComparison.OrdinalIgnoreCase)) return current;
            if (value == "black") return SKColors.Black;
            if (value == "white") return SKColors.White;
            if (value.Length is 4 or 7 && value[0] == '#' && value.Skip(1).All(Uri.IsHexDigit))
            {
                var hex = value.Length == 4 ? "#" + string.Concat(value.Skip(1).Select(c => new string(c, 2))) : value;
                if (SKColor.TryParse(hex, out var color)) return color;
            }

            // Gradients (url(...)), named colours and anything else.
            throw Unsupported();
        }

        private static SKColor Faded(SKColor color, float opacity) => color.WithAlpha((byte)Math.Round(color.Alpha * opacity));

        private static SKPath BuildPath(XElement e, string name)
        {
            if (name == "path")
            {
                var data = Attr(e, "d") ?? "";
                return data.Length <= MaxPathChars && SKPath.ParseSvgPathData(data) is { } parsed ? parsed : throw Unsupported();
            }

            using var builder = new SKPathBuilder();
            switch (name)
            {
                case "circle":
                    builder.AddCircle(Length(e, "cx"), Length(e, "cy"), Length(e, "r"), SKPathDirection.Clockwise);
                    break;
                case "ellipse":
                    builder.AddOval(SKRect.Create(Length(e, "cx") - Length(e, "rx"), Length(e, "cy") - Length(e, "ry"), Length(e, "rx") * 2, Length(e, "ry") * 2), SKPathDirection.Clockwise);
                    break;
                case "rect":
                    var rect = SKRect.Create(Length(e, "x"), Length(e, "y"), Length(e, "width"), Length(e, "height"));
                    var rx = Attr(e, "rx") is null ? (Attr(e, "ry") is null ? 0 : Length(e, "ry")) : Length(e, "rx");
                    var ry = Attr(e, "ry") is null ? rx : Length(e, "ry");
                    if (rx > 0 || ry > 0) builder.AddRoundRect(rect, rx, ry, SKPathDirection.Clockwise);
                    else builder.AddRect(rect, SKPathDirection.Clockwise);
                    break;
                case "line":
                    builder.MoveTo(Length(e, "x1"), Length(e, "y1"));
                    builder.LineTo(Length(e, "x2"), Length(e, "y2"));
                    break;
                default:
                    var points = Numbers(Attr(e, "points") ?? "");
                    if (points.Length % 2 != 0)
                    {
                        throw Unsupported();
                    }

                    for (var i = 0; i + 1 < points.Length; i += 2)
                    {
                        if (i == 0) builder.MoveTo(points[i], points[i + 1]);
                        else builder.LineTo(points[i], points[i + 1]);
                    }

                    if (name == "polygon") builder.Close();
                    break;
            }

            return builder.Detach();
        }
    }

    private static string? Attr(XElement e, string name) => e.Attribute(name)?.Value;

    private static float Length(XElement e, string name) => Attr(e, name) is { } v ? Number(v) : 0f;

    private static float Clamp01(float v) => Math.Clamp(v, 0f, 1f);

    private static float Number(string text)
    {
        text = text.Trim();
        if (text.EndsWith("px", StringComparison.Ordinal)) text = text[..^2];
        if (!float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) || !float.IsFinite(value))
        {
            throw Unsupported();
        }

        return value;
    }

    private static float[] Numbers(string text) =>
        text.Split([' ', ',', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries).Select(Number).ToArray();

    [GeneratedRegex(@"\G\s*(?<name>[a-zA-Z]+)\s*\((?<args>[^)]*)\)\s*,?")]
    private static partial Regex TransformItem();

    private static List<SKMatrix> ParseTransform(string text)
    {
        var result = new List<SKMatrix>();
        var position = 0;
        text = text.Trim();
        while (position < text.Length)
        {
            var match = TransformItem().Match(text, position);
            if (!match.Success || match.Index != position || result.Count >= 16)
            {
                throw Unsupported();
            }

            position += match.Length;
            var a = Numbers(match.Groups["args"].Value);
            result.Add((match.Groups["name"].Value, a.Length) switch
            {
                ("translate", 1) => SKMatrix.CreateTranslation(a[0], 0),
                ("translate", 2) => SKMatrix.CreateTranslation(a[0], a[1]),
                ("scale", 1) => SKMatrix.CreateScale(a[0], a[0]),
                ("scale", 2) => SKMatrix.CreateScale(a[0], a[1]),
                ("rotate", 1) => SKMatrix.CreateRotationDegrees(a[0]),
                ("rotate", 3) => SKMatrix.CreateRotationDegrees(a[0], a[1], a[2]),
                ("matrix", 6) => new SKMatrix { ScaleX = a[0], SkewY = a[1], SkewX = a[2], ScaleY = a[3], TransX = a[4], TransY = a[5], Persp2 = 1 },
                _ => throw Unsupported(),
            });
        }

        return result;
    }
}
