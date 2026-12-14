using ReN4.Interchange.StreamDock;

namespace ReN4.Interchange.Tests;

/// <summary>Builds .mbg files with the inverse of the algorithm in docs/formato-streamdock.md, from GIFs generated here.</summary>
internal static class Mbg
{
    /// <summary>A 64-byte ASCII marker invented for the tests.</summary>
    public static readonly byte[] Marker = "ZZ-marcador-de-prueba-ZZ-marcador-de-prueba-ZZ-marcador-de-prueb"u8.ToArray();

    /// <summary>
    /// A small but structurally complete animated GIF: header, screen descriptor, global color table, a comment padding
    /// block (so the file is longer than the encoded prefix), two frames with their graphic control blocks, and the trailer.
    /// </summary>
    public static byte[] Gif(int paddingBytes = 700)
    {
        var bytes = new List<byte>("GIF89a"u8.ToArray());
        bytes.AddRange([0x02, 0x00, 0x02, 0x00, 0x80, 0x00, 0x00]);      // 2x2, global color table of 2 entries
        bytes.AddRange([0xFF, 0x00, 0x00, 0x00, 0xFF, 0x00]);            // the color table
        bytes.AddRange([0x21, 0xFE]);                                     // comment extension, used as padding
        var remaining = paddingBytes;
        while (remaining > 0)
        {
            var size = Math.Min(remaining, 255);
            bytes.Add((byte)size);
            bytes.AddRange(Enumerable.Range(0, size).Select(i => (byte)('a' + i % 26)));
            remaining -= size;
        }

        bytes.Add(0x00);
        for (var frame = 0; frame < 2; frame++)
        {
            bytes.AddRange([0x21, 0xF9, 0x04, 0x00, 0x0A, 0x00, 0x00, 0x00]);                  // graphic control
            bytes.AddRange([0x2C, 0x00, 0x00, 0x00, 0x00, 0x02, 0x00, 0x02, 0x00, 0x00]);      // image descriptor
            bytes.AddRange([0x02, 0x02, 0x4C, 0x01, 0x00]);                                    // LZW data
        }

        bytes.Add(0x3B);
        return [.. bytes];
    }

    /// <summary><c>"mbg89a" + filler + A' + M + B + M</c> where A' is the first <paramref name="prefix"/> bytes after the GIF header, plus 1.</summary>
    public static byte[] Encode(byte[] gif, int prefix = 582, byte[]? marker = null)
    {
        marker ??= Marker;
        var body = gif.AsSpan(6);
        prefix = Math.Min(prefix, body.Length);
        var file = new List<byte>("mbg89a"u8.ToArray());
        file.AddRange("HJG9:b"u8.ToArray());
        file.AddRange(body[..prefix].ToArray().Select(b => unchecked((byte)(b + 1))));
        file.AddRange(marker);
        file.AddRange(body[prefix..].ToArray());
        file.AddRange(marker);
        return [.. file];
    }
}

public sealed class MbgTests
{
    [Fact]
    public void TheGeneratedGif_IsAWholeGif()
    {
        Assert.True(GifStructure.IsComplete(Mbg.Gif()));
        Assert.True(GifStructure.IsComplete(Mbg.Gif(0)));
    }

    [Fact]
    public void EveryAppearanceOfTheMarker_IsRemoved_NotOnlyTheTwoThatFrameTheRest()
    {
        // A GIF whose comment block repeats the marker bytes: the format says to drop every appearance.
        var gif = Mbg.Gif(700);
        var withMarker = Mbg.Encode(gif);
        var inner = new List<byte>(withMarker);
        var middle = inner.Count - Mbg.Marker.Length - 100;
        inner.InsertRange(middle, Mbg.Marker);

        var decoded = MbgDecoder.Decode([.. inner]);

        Assert.NotNull(decoded);
        Assert.Equal(gif, decoded);
    }

    [Theory]
    [InlineData(700, 582)]
    [InlineData(700, 100)]
    [InlineData(0, 582)]
    [InlineData(1000, 1)]
    public void Decoding_GivesBackExactlyTheOriginalGif(int padding, int prefix)
    {
        var gif = Mbg.Gif(padding);

        var decoded = MbgDecoder.Decode(Mbg.Encode(gif, prefix));

        Assert.NotNull(decoded);
        Assert.Equal(gif, decoded);
    }

    [Fact]
    public void TheMarkerIsFoundByContent_NotByAFixedPosition()
    {
        var gif = Mbg.Gif(900);
        var other = "marcador-distinto-de-64-bytes-0123456789-0123456789-0123456789-a"u8.ToArray();
        Assert.Equal(64, other.Length);

        Assert.Equal(gif, MbgDecoder.Decode(Mbg.Encode(gif, 300, other)));
    }

    [Fact]
    public void FileWithoutTheMbgMagic_IsRejected()
    {
        var file = Mbg.Encode(Mbg.Gif());
        file[0] = (byte)'x';

        Assert.Null(MbgDecoder.Decode(file));
    }

    [Fact]
    public void TruncatedFile_IsRejected()
    {
        var file = Mbg.Encode(Mbg.Gif());

        Assert.Null(MbgDecoder.Decode(file.AsSpan(0, file.Length - 10)));
        Assert.Null(MbgDecoder.Decode(file.AsSpan(0, 40)));
        Assert.Null(MbgDecoder.Decode([]));
    }

    [Fact]
    public void ResultThatIsNotAWholeGif_IsRejected()
    {
        var gif = Mbg.Gif();
        var withoutTrailer = gif[..^1];

        Assert.Null(MbgDecoder.Decode(Mbg.Encode(withoutTrailer)));
    }

    [Fact]
    public void GifWithTrailingJunk_OrABrokenBlock_IsNotComplete()
    {
        var gif = Mbg.Gif();

        Assert.False(GifStructure.IsComplete([.. gif, 0x00]));
        Assert.False(GifStructure.IsComplete(gif.AsSpan(0, gif.Length / 2)));
        Assert.False(GifStructure.IsComplete("NOTGIF-----------"u8));
    }
}
