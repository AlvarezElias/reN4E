using System.Text;
using ReN4.Device.Models;
using ReN4.Device.Protocol;

namespace ReN4.Device.Tests;

public class ProtocolTests
{
    private static string Ascii(byte[] packet, int start, int length) => Encoding.ASCII.GetString(packet, start, length);

    [Fact]
    public void Commands_are_one_zero_padded_packet_with_the_CRT_prefix()
    {
        var packet = N4Protocol.Wake();

        Assert.Equal(N4Protocol.PacketSize, packet.Length);
        Assert.Equal("CRT\0\0DIS", Ascii(packet, 0, 8));
        Assert.All(packet[8..], b => Assert.Equal(0, b));
    }

    [Theory]
    [InlineData(-5, 0)]
    [InlineData(42, 42)]
    [InlineData(250, 100)]
    public void Brightness_is_clamped_to_0_100(int requested, byte expected)
    {
        var packet = N4Protocol.Brightness(requested);

        Assert.Equal("LIG", Ascii(packet, 5, 3));
        Assert.Equal(new byte[] { 0, 0, expected }, packet[8..11]);
    }

    [Fact]
    public void Hand_back_and_clear_use_the_documented_bytes()
    {
        Assert.Equal(new byte[] { (byte)'C', (byte)'L', (byte)'E', 0, 0, (byte)'D', (byte)'C' }, N4Protocol.HandBack()[5..12]);
        Assert.Equal(new byte[] { (byte)'C', (byte)'L', (byte)'E', 0, 0, 0, 0xFF }, N4Protocol.Clear()[5..12]);
        Assert.Equal("CONNECT", Ascii(N4Protocol.Heartbeat(), 5, 7));
        Assert.Equal("STP", Ascii(N4Protocol.Flush(), 5, 3));
        Assert.Equal("HAN", Ascii(N4Protocol.Sleep(), 5, 3));
    }

    [Fact]
    public void Image_header_carries_a_big_endian_length_and_the_slot()
    {
        var header = N4Protocol.ImageHeader(imageId: 11, length: 0x0102_0304);

        Assert.Equal("BAT", Ascii(header, 5, 3));
        Assert.Equal(new byte[] { 0x01, 0x02, 0x03, 0x04, 11 }, header[8..13]);
    }

    [Fact]
    public void Image_data_is_split_into_padded_packets_without_prefix()
    {
        var jpeg = Enumerable.Range(0, 2500).Select(i => (byte)(i % 251 + 1)).ToArray();

        var packets = N4Protocol.Image(6, jpeg);

        Assert.Equal(4, packets.Count);
        Assert.Equal(jpeg[..1024], packets[1]);
        Assert.Equal(jpeg[1024..2048], packets[2]);
        Assert.Equal(jpeg[2048..], packets[3][..452]);
        Assert.All(packets[3][452..], b => Assert.Equal(0, b));
    }

    [Fact]
    public void Images_over_the_firmware_limit_are_rejected()
    {
        var jpeg = new byte[N4Protocol.MaxImageBytes + 1];

        Assert.Throws<ArgumentException>(() => N4Protocol.Image(1, jpeg));
    }

    [Fact]
    public void Input_reads_control_and_state_from_bytes_9_and_10()
    {
        var report = new byte[512];
        "ACK\0\0OK\0\0"u8.CopyTo(report);
        report[9] = 0x37;
        report[10] = 0x01;

        Assert.Equal(((byte)0x37, (byte)0x01), N4Protocol.ParseInput(report));
        Assert.Null(N4Protocol.ParseInput(report[..10]));
        Assert.Null(N4Protocol.ParseInput(new byte[512]));
    }
}

public class ModelTests
{
    private static readonly DeviceModel N4E = KnownModels.MiraboxN4E;

    [Fact]
    public void N4E_is_the_N4_layout_behind_another_usb_id()
    {
        Assert.Equal((0x6603, 0x1007), (N4E.VendorId, N4E.ProductId));
        Assert.Same(N4E, KnownModels.Find(0x6603, 0x1007));
        Assert.Equal(KnownModels.MiraboxN4.KeyImageIds, N4E.KeyImageIds);
        Assert.Equal(new PixelSize(176, 112), N4E.ZoneSize);
    }

    [Fact]
    public void Top_left_key_reads_as_input_1_but_draws_on_image_11()
    {
        var decoded = N4E.Decode(0x01, 0x01);

        Assert.Equal(new ControlEvent(ControlKind.Key, 0, InputAction.Down, 0x01, 0x01), decoded);
        Assert.Equal(11, N4E.KeyImageIds[0]);
        Assert.Equal((1, 1), N4E.KeyPosition(0));
        Assert.Equal((2, 5), N4E.KeyPosition(9));
        Assert.Equal(10, N4E.KeyImageIds[9]);
    }

    [Theory]
    [InlineData(0xA0, 0, InputAction.RotateLeft)]
    [InlineData(0x51, 1, InputAction.RotateRight)]
    [InlineData(0x90, 2, InputAction.RotateLeft)]
    [InlineData(0x71, 3, InputAction.RotateRight)]
    public void Knob_rotation_ids_map_to_the_right_knob(byte control, int knob, InputAction action)
    {
        var decoded = N4E.Decode(control, 0);

        Assert.Equal(ControlKind.Knob, decoded?.Kind);
        Assert.Equal(knob, decoded?.Index);
        Assert.Equal(action, decoded?.Action);
    }

    [Fact]
    public void Knob_pushes_zones_swipes_and_unknown_controls_decode()
    {
        Assert.Equal((ControlKind.Knob, 3, InputAction.Up), Pick(N4E.Decode(0x36, 0)));
        Assert.Equal((ControlKind.Zone, 2, InputAction.Up), Pick(N4E.Decode(0x42, 0)));
        Assert.Equal((ControlKind.Swipe, 0, InputAction.SwipeRight), Pick(N4E.Decode(0x39, 0)));
        Assert.Null(N4E.Decode(0x99, 0));

        static (ControlKind, int, InputAction) Pick(ControlEvent? e) => (e!.Value.Kind, e.Value.Index, e.Value.Action);
    }
}
