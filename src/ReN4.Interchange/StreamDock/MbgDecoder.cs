namespace ReN4.Interchange.StreamDock;

/// <summary>
/// StreamDock's <c>.mbg</c> is a GIF in disguise (docs/formato-streamdock.md, "Hallazgos del 2026-12-14"):
/// <code>
/// "mbg89a" + 6 filler bytes + C,   C = A' + M + B + M
///   A' = the first bytes of the GIF without its "GIF89a" header, each plus 1 (mod 256)
///   M  = a fixed 64-byte ASCII marker,  B = the rest of the GIF, ending in 0x3B
/// </code>
/// </summary>
internal static class MbgDecoder
{
    private static readonly byte[] Magic = "mbg89a"u8.ToArray();
    private static readonly byte[] GifHeader = "GIF89a"u8.ToArray();
    private const int FillerLength = 6;
    private const int MarkerLength = 64;

    /// <summary>Decodes to a complete GIF, or returns null when the file does not follow the layout or the result is not a whole GIF.</summary>
    public static byte[]? Decode(ReadOnlySpan<byte> file)
    {
        var bodyStart = Magic.Length + FillerLength;
        if (file.Length < bodyStart + 2 * MarkerLength || !file[..Magic.Length].SequenceEqual(Magic)) return null;

        var body = file[bodyStart..];

        // The marker is the last 64 bytes; its first appearance (not assumed to be at a fixed offset) ends A'.
        var marker = body[^MarkerLength..];
        var first = body.IndexOf(marker);
        if (first < 0 || first > body.Length - 2 * MarkerLength) return null;

        // Every appearance of the marker is removed, as the format says, not just the two that frame B.
        var rest = new List<byte>(body.Length);
        var tail = body[(first + MarkerLength)..^MarkerLength];
        while (tail.IndexOf(marker) is var at and >= 0)
        {
            rest.AddRange(tail[..at]);
            tail = tail[(at + MarkerLength)..];
        }

        rest.AddRange(tail);

        var gif = new byte[GifHeader.Length + first + rest.Count];
        GifHeader.CopyTo(gif, 0);
        for (var i = 0; i < first; i++) gif[GifHeader.Length + i] = unchecked((byte)(body[i] - 1));
        rest.CopyTo(gif, GifHeader.Length + first);

        return GifStructure.IsComplete(gif) ? gif : null;
    }
}

/// <summary>Walks a GIF (header, screen descriptor, blocks, trailer) to check that the file is whole.</summary>
internal static class GifStructure
{
    public static bool IsComplete(ReadOnlySpan<byte> gif)
    {
        if (gif.Length < 14 || !(gif[..6].SequenceEqual("GIF89a"u8) || gif[..6].SequenceEqual("GIF87a"u8))) return false;

        var position = 10;
        var flags = gif[position++];
        position += 2; // background color index and pixel aspect ratio
        if ((flags & 0x80) != 0) position += 3 * (1 << ((flags & 0x07) + 1));

        var frames = 0;
        while (position < gif.Length)
        {
            var block = gif[position++];
            switch (block)
            {
                case 0x3B:
                    return frames > 0 && position == gif.Length;
                case 0x21: // extension: label, then data sub-blocks
                    if (position >= gif.Length) return false;
                    position++;
                    if (!SkipSubBlocks(gif, ref position)) return false;
                    break;
                case 0x2C: // image: descriptor, optional local color table, LZW minimum code size, sub-blocks
                    if (position + 9 > gif.Length) return false;
                    var local = gif[position + 8];
                    position += 9;
                    if ((local & 0x80) != 0) position += 3 * (1 << ((local & 0x07) + 1));
                    if (position >= gif.Length) return false;
                    position++;
                    if (!SkipSubBlocks(gif, ref position)) return false;
                    frames++;
                    break;
                default:
                    return false;
            }
        }

        return false;
    }

    private static bool SkipSubBlocks(ReadOnlySpan<byte> gif, ref int position)
    {
        while (position < gif.Length)
        {
            var size = gif[position++];
            if (size == 0) return true;
            position += size;
        }

        return false;
    }
}
