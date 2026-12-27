using System.Buffers.Binary;

namespace ReN4.Rendering;

/// <summary>
/// Counts the frames of a GIF or WebP in one pass over its blocks, so a file with too many is turned down before the codec
/// is asked: for some (GIF frames that restore the previous one, very long WebP) that question takes quadratic time.
/// </summary>
internal static class AnimationFrames
{
    private const byte Extension = 0x21;
    private const byte ImageDescriptor = 0x2C;

    /// <summary>
    /// The frames of the file, never fewer than the codec would find, giving up at <paramref name="limit"/> + 1. Zero for a
    /// still WebP and null for any other format.
    /// </summary>
    public static int? Count(ReadOnlySpan<byte> data, int limit)
    {
        if (data.StartsWith("GIF8"u8)) return Gif(data, limit);
        if (data.Length >= 12 && data.StartsWith("RIFF"u8) && data[8..12].SequenceEqual("WEBP"u8)) return WebP(data, limit);
        return null;
    }

    private static int Gif(ReadOnlySpan<byte> data, int limit)
    {
        // Signature and screen descriptor, then the global palette.
        if (data.Length < 13) return 0;
        var at = 13L + Palette(data[10]);
        var frames = 0;
        while (at < data.Length && frames <= limit)
        {
            var block = data[(int)at++];
            if (block == ImageDescriptor)
            {
                frames++;
                if (at + 9 > data.Length) break;
                // Descriptor, local palette and the LZW code size.
                at += 9 + Palette(data[(int)at + 8]) + 1;
            }
            else if (block == Extension) at++;
            // The trailer, or a byte at which the decoder stops too.
            else break;

            while (at < data.Length && data[(int)at] != 0) at += data[(int)at] + 1;
            at++;
        }

        return frames;
    }

    private static int Palette(byte flags) => (flags & 0x80) != 0 ? 3 << ((flags & 7) + 1) : 0;

    private static int WebP(ReadOnlySpan<byte> data, int limit)
    {
        const int ChunkHeader = 8;
        const int FrameHeader = 16;
        var at = 12L;
        var frames = 0;
        while (at + ChunkHeader <= data.Length && frames <= limit)
        {
            var chunk = data[(int)at..];
            if (chunk.StartsWith("ANMF"u8))
            {
                frames++;
                // libwebp also finds frames tucked inside another one, so its content is walked, not skipped.
                at += ChunkHeader + FrameHeader;
            }
            else
            {
                var size = BinaryPrimitives.ReadUInt32LittleEndian(chunk[4..]);
                at += ChunkHeader + size + (size & 1);
            }
        }

        return frames;
    }
}
