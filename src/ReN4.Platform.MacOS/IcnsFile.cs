using System.Buffers.Binary;

namespace ReN4.Platform.MacOS;

/// <summary>Reads the PNG pictures inside a macOS <c>.icns</c> file. The older raw formats are skipped.</summary>
public static class IcnsFile
{
    private static ReadOnlySpan<byte> PngSignature => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    /// <summary>The smallest PNG at least <paramref name="size"/> pixels wide or, without one, the largest there is.</summary>
    public static byte[]? Png(ReadOnlySpan<byte> file, int size)
    {
        if (file.Length < 8 || !file[..4].SequenceEqual("icns"u8)) return null;
        ReadOnlySpan<byte> best = default;
        var bestWidth = 0;
        var offset = 8;
        while (offset + 8 <= file.Length)
        {
            var length = BinaryPrimitives.ReadUInt32BigEndian(file[(offset + 4)..]);
            if (length < 8 || length > file.Length - offset) break;
            var data = file.Slice(offset + 8, (int)length - 8);
            offset += (int)length;
            if (data.Length < 24 || !data.StartsWith(PngSignature)) continue;
            var width = BinaryPrimitives.ReadInt32BigEndian(data[16..]);
            var better = bestWidth == 0 || (bestWidth < size ? width > bestWidth : width >= size && width < bestWidth);
            if (width <= 0 || !better) continue;
            best = data;
            bestWidth = width;
        }

        return bestWidth == 0 ? null : best.ToArray();
    }
}
