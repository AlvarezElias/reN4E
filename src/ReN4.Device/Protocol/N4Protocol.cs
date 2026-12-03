// Wire protocol of the MiraBox / HotSpot "CRT" Stream Dock family (N4, N4E).
// Ported from FreeDock (src/freedock/device/protocol.py, MIT, Copyright (c) 2026 agentkyo).
// See THIRD_PARTY_NOTICES.md.

using System.Buffers.Binary;
using System.Text;

namespace ReN4.Device.Protocol;

/// <summary>
/// Builds the exact bytes sent to the device. Every method is pure, so it can be tested without hardware.
/// Packets are the 1024-byte output report payload, without the report-id byte (report id is always 0).
/// </summary>
public static class N4Protocol
{
    public const int PacketSize = 1024;

    /// <summary>Largest JPEG the firmware accepts for one image slot.</summary>
    public const int MaxImageBytes = 10240;

    public const byte ClearAll = 0xFF;

    private static readonly byte[] Prefix = "CRT\0\0"u8.ToArray();

    public static byte[] Command(string name, params ReadOnlySpan<byte> arguments)
    {
        var nameBytes = Encoding.ASCII.GetBytes(name);
        var length = Prefix.Length + nameBytes.Length + arguments.Length;
        if (length > PacketSize)
            throw new ArgumentException($"Command {name} is {length} bytes; the limit is {PacketSize}.", nameof(arguments));

        var packet = new byte[PacketSize];
        Prefix.CopyTo(packet, 0);
        nameBytes.CopyTo(packet, Prefix.Length);
        arguments.CopyTo(packet.AsSpan(Prefix.Length + nameBytes.Length));
        return packet;
    }

    /// <summary><c>DIS</c>: turns the panel on and starts the input stream.</summary>
    public static byte[] Wake() => Command("DIS");

    /// <summary><c>LIG</c>: backlight, 0–100. 0 is the lowest step, not off.</summary>
    public static byte[] Brightness(int percent) => Command("LIG", 0, 0, (byte)Math.Clamp(percent, 0, 100));

    /// <summary><c>CLE</c>: clears one image slot, or every slot with <see cref="ClearAll"/>. Needs <see cref="Flush"/>.</summary>
    public static byte[] Clear(byte imageId = ClearAll) => Command("CLE", 0, 0, 0, imageId);

    /// <summary><c>STP</c>: commits pending image writes to the panel.</summary>
    public static byte[] Flush() => Command("STP");

    /// <summary><c>CONNECT</c>: keep-alive. Without it the firmware returns to its idle screen.</summary>
    public static byte[] Heartbeat() => Command("CONNECT");

    /// <summary><c>HAN</c>: screen off. The input stream stops until <see cref="Wake"/>.</summary>
    public static byte[] Sleep() => Command("HAN");

    /// <summary>
    /// <c>CLE 00 00 'D' 'C'</c>: hands the panel back to the firmware. FreeDock found that a later session
    /// must send it again, wait about a second and then wake the panel, or images are silently ignored.
    /// </summary>
    public static byte[] HandBack() => Command("CLE", 0, 0, (byte)'D', (byte)'C');

    /// <summary>A packet of zeros. Used to drain an image upload that a previous program left unfinished.</summary>
    public static byte[] Blank() => new byte[PacketSize];

    /// <summary><c>BAT</c>: announces <paramref name="length"/> bytes of JPEG for <paramref name="imageId"/>.</summary>
    public static byte[] ImageHeader(byte imageId, int length)
    {
        if (length <= 0)
            throw new ArgumentOutOfRangeException(nameof(length), length, "Image length must be positive.");

        Span<byte> arguments = stackalloc byte[5];
        BinaryPrimitives.WriteUInt32BigEndian(arguments, (uint)length);
        arguments[4] = imageId;
        return Command("BAT", arguments);
    }

    /// <summary>Header plus zero-padded data packets for one image. Send <see cref="Flush"/> after a batch.</summary>
    public static IReadOnlyList<byte[]> Image(byte imageId, ReadOnlySpan<byte> jpeg)
    {
        if (jpeg.Length > MaxImageBytes)
            throw new ArgumentException($"Image is {jpeg.Length} bytes; the firmware accepts at most {MaxImageBytes}.", nameof(jpeg));

        var packets = new List<byte[]>(1 + (jpeg.Length + PacketSize - 1) / PacketSize) { ImageHeader(imageId, jpeg.Length) };
        for (var offset = 0; offset < jpeg.Length; offset += PacketSize)
        {
            var packet = new byte[PacketSize];
            jpeg.Slice(offset, Math.Min(PacketSize, jpeg.Length - offset)).CopyTo(packet);
            packets.Add(packet);
        }
        return packets;
    }

    /// <summary>
    /// Reads <c>(control, state)</c> from an input report: byte 9 is the control id and byte 10 the state.
    /// Returns null for short reports and for reports without a control (acknowledgements).
    /// </summary>
    public static (byte Control, byte State)? ParseInput(ReadOnlySpan<byte> report)
    {
        if (report.Length < 11 || report[9] == 0)
            return null;
        return (report[9], report[10]);
    }
}
