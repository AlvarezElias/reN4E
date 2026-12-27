using System.Buffers.Binary;
using System.Diagnostics;
using System.Text;
using SkiaSharp;

namespace ReN4.Rendering.Tests;

/// <summary>The frames are counted from the bytes, so a hostile file is turned down without asking the codec.</summary>
public class AnimationFramesTests
{
    private static readonly byte[] Screen = [8, 0, 8, 0, 0x80, 0, 0, 255, 0, 0, 0, 0, 255];
    private static readonly byte[] Loop = [0x21, 0xFF, 0x0B, .. "NETSCAPE2.0"u8, 3, 1, 0, 0, 0];
    private static readonly byte[] Comment = [0x21, 0xFE, 5, .. "hola!"u8, 0];
    private static readonly byte[] Unknown = [0x21, 0x99, 2, 1, 2, 0];
    private static readonly byte[] Pixel = [0x2C, 0, 0, 0, 0, 1, 0, 1, 0, 0, 2, 2, 0x44, 0x01, 0];

    // A local palette of four colours, and then the pixel.
    private static readonly byte[] PixelWithPalette =
        [0x2C, 0, 0, 0, 0, 1, 0, 1, 0, 0x81, 0, 255, 0, 0x2C, 0x3B, 0x21, 0, 0, 0, 9, 9, 9, 2, 2, 0x44, 0x01, 0];

    private static byte[] Control(int disposal, bool transparent) =>
        [0x21, 0xF9, 4, (byte)((disposal << 2) | (transparent ? 1 : 0)), 10, 0, 0, 0];

    private static byte[] Gif(params byte[][] blocks) => [.. "GIF89a"u8, .. Screen, .. blocks.SelectMany(b => b), 0x3B];

    private static int CodecFrames(byte[] data)
    {
        using var codec = SKCodec.Create(new SKMemoryStream(data));
        return codec!.FrameCount;
    }

    // Every frame restores the previous one: the codec takes quadratic time to say how many there are.
    private static byte[] Restoring(int frames)
    {
        byte[] frame = [.. Control(3, false), .. Pixel];
        return Gif([.. Enumerable.Repeat(frame, frames)]);
    }

    private static byte[] Chunk(string name, byte[] payload)
    {
        var chunk = new byte[8 + payload.Length + (payload.Length & 1)];
        Encoding.ASCII.GetBytes(name, chunk);
        BinaryPrimitives.WriteInt32LittleEndian(chunk.AsSpan(4), payload.Length);
        payload.CopyTo(chunk, 8);
        return chunk;
    }

    private static byte[] WebPFrame(params byte[][] after)
    {
        using var bitmap = new SKBitmap(1, 1);
        bitmap.Erase(SKColors.Red);
        using var pixels = bitmap.PeekPixels();
        using var encoded = pixels.Encode(new SKWebpEncoderOptions(SKWebpEncoderCompression.Lossless, 100));
        byte[] header = [0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 100, 0, 0, 0];
        return Chunk("ANMF", [.. header, .. encoded!.ToArray()[12..], .. after.SelectMany(a => a)]);
    }

    private static byte[] WebP(params byte[][] frames)
    {
        byte[] body = [.. "WEBP"u8, .. Chunk("VP8X", [0x02, 0, 0, 0, 7, 0, 0, 7, 0, 0]), .. Chunk("ANIM", new byte[6]),
            .. frames.SelectMany(f => f)];
        return Chunk("RIFF", body);
    }

    private static void AssertTurnedDownAtOnce(byte[] data)
    {
        var clock = Stopwatch.StartNew();
        var whole = AnimatedImage.Decode(data);
        var still = StillImage.Png(data);

        Assert.False(whole.IsSuccess);
        Assert.Contains("300", whole.Error);
        Assert.True(still.IsSuccess, still.Error);
        // Asking the codec takes many seconds for these files; walking them, milliseconds.
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(5), $"Tardó {clock.Elapsed}");
    }

    [Fact]
    public void Muchos_cuadros_que_restauran_el_anterior_se_rechazan_sin_demora()
    {
        var gif = Restoring(160_000);

        Assert.Equal(301, AnimationFrames.Count(gif, 300));
        AssertTurnedDownAtOnce(gif);
    }

    [Fact]
    public void Un_WebP_con_muchos_cuadros_se_rechaza_sin_demora()
    {
        var frame = WebPFrame();
        var webp = WebP([.. Enumerable.Repeat(frame, 120_000)]);

        Assert.Equal(301, AnimationFrames.Count(webp, 300));
        AssertTurnedDownAtOnce(webp);
    }

    [Fact]
    public void Los_cuadros_de_un_WebP_escondidos_dentro_de_otro_tambien_cuentan()
    {
        var webp = WebP(WebPFrame([.. Enumerable.Repeat(WebPFrame(), 400)]));

        Assert.Equal(401, CodecFrames(webp));
        Assert.Equal(301, AnimationFrames.Count(webp, 300));
        Assert.False(AnimatedImage.Decode(webp).IsSuccess);
    }

    [Fact]
    public void Un_GIF_con_extensiones_paletas_locales_y_transparencia_se_cuenta_bien()
    {
        var gif = Gif(Loop, Comment, Control(1, true), Pixel, Unknown, Control(2, false), PixelWithPalette, Comment,
            Control(3, true), Pixel, PixelWithPalette);

        Assert.Equal(4, CodecFrames(gif));
        Assert.Equal(4, AnimationFrames.Count(gif, 300));
        using var decoded = AnimatedImage.Decode(gif).Value;
        Assert.Equal(4, decoded!.FrameCount);
    }

    // Where the decoder gives up early the count may be higher, never lower.
    [Theory]
    [InlineData(new byte[] { 0 })]
    [InlineData(new byte[] { 0x55 })]
    [InlineData(new byte[] { 0x3B })]
    [InlineData(new byte[] { 0x21, 0xF9, 2, 1, 2, 0 })]
    [InlineData(new byte[] { 0x2C, 0, 0, 0, 0, 1, 0, 1, 0, 0, 12, 1, 7, 0 })]
    public void Nunca_cuenta_menos_cuadros_que_el_decodificador(byte[] odd)
    {
        var gif = Gif(Pixel, odd, Pixel, Pixel);

        Assert.True(AnimationFrames.Count(gif, 300) >= CodecFrames(gif));
    }

    [Fact]
    public void Cortado_en_cualquier_byte_no_falla()
    {
        var gif = Gif(Loop, Control(1, true), PixelWithPalette, Pixel);
        var webp = WebP(WebPFrame(), WebPFrame());

        for (var length = 0; length < gif.Length; length++) AnimationFrames.Count(gif.AsSpan(0, length), 300);
        for (var length = 0; length < webp.Length; length++) AnimationFrames.Count(webp.AsSpan(0, length), 300);

        Assert.Equal(2, AnimationFrames.Count(webp, 300));
    }

    [Fact]
    public void Un_WebP_animado_propio_se_cuenta_como_el_decodificador()
    {
        const string spin = """
            <circle cx="12" cy="4" r="3" fill="currentColor">
              <animateTransform attributeName="transform" dur="1s" type="rotate" repeatCount="indefinite" values="0 12 12;360 12 12"/>
            </circle>
            """;
        var webp = SvgIconRasterizer.RenderIcon(spin, 24, 24, "#ffffff", 32).Value!;

        Assert.True(CodecFrames(webp) > 1);
        Assert.Equal(CodecFrames(webp), AnimationFrames.Count(webp, 300));
    }

    [Fact]
    public void Lo_que_tiene_un_solo_cuadro_o_no_es_GIF_ni_WebP()
    {
        Assert.Equal(1, AnimationFrames.Count(Gif(Pixel), 300));
        Assert.Equal(0, AnimationFrames.Count(TestImages.Encode(new SKBitmap(2, 2), SKEncodedImageFormat.Webp), 300));
        Assert.Null(AnimationFrames.Count(TestImages.Png(2, 2, (_, _) => SKColors.Red), 300));
    }
}
