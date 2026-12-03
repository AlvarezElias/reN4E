// Layout data cross-checked against FreeDock (layout.py, MIT), the MiraboxSpace StreamDock-Device-SDK (MIT)
// and the Bitfocus Companion Stream Dock module (MIT). See THIRD_PARTY_NOTICES.md.

namespace ReN4.Device.Models;

public readonly record struct PixelSize(int Width, int Height)
{
    public override string ToString() => $"{Width}x{Height}";
}

public enum ControlKind { Key, Zone, Knob, Swipe }

public enum InputAction { Down, Up, RotateLeft, RotateRight, SwipeLeft, SwipeRight }

/// <summary>A decoded input. <see cref="Index"/> is zero-based; keys are numbered row by row from the top left.</summary>
public readonly record struct ControlEvent(ControlKind Kind, int Index, InputAction Action, byte RawControl, byte RawState);

/// <summary>Everything that differs between models lives here as data, so supporting a model needs no new code.</summary>
public sealed record DeviceModel
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required ushort VendorId { get; init; }
    public required ushort ProductId { get; init; }
    public required ushort UsagePage { get; init; }
    public required ushort Usage { get; init; }
    public required int Columns { get; init; }
    public required PixelSize KeySize { get; init; }
    public required PixelSize ZoneSize { get; init; }

    /// <summary>Image slot of each key, by key index.</summary>
    public required byte[] KeyImageIds { get; init; }

    /// <summary>Image slot of each strip zone, left to right.</summary>
    public required byte[] ZoneImageIds { get; init; }

    public required byte[] KeyInputIds { get; init; }
    public required byte[] ZoneInputIds { get; init; }
    public required byte[] KnobPushIds { get; init; }
    public required (byte Left, byte Right)[] KnobRotateIds { get; init; }
    public required (byte Left, byte Right) SwipeIds { get; init; }

    /// <summary>Clockwise rotation, in degrees, that images need before upload.</summary>
    public required int Rotation { get; init; }

    /// <summary>True until the model has been checked on real hardware.</summary>
    public bool Experimental { get; init; } = true;

    public int KeyCount => KeyImageIds.Length;
    public int ZoneCount => ZoneImageIds.Length;
    public int KnobCount => KnobPushIds.Length;

    public (int Row, int Column) KeyPosition(int keyIndex) => (keyIndex / Columns + 1, keyIndex % Columns + 1);

    public ControlEvent? Decode(byte control, byte state)
    {
        int index;
        if ((index = Array.IndexOf(KeyInputIds, control)) >= 0)
            return new(ControlKind.Key, index, state != 0 ? InputAction.Down : InputAction.Up, control, state);
        if ((index = Array.IndexOf(ZoneInputIds, control)) >= 0)
            return new(ControlKind.Zone, index, state != 0 ? InputAction.Down : InputAction.Up, control, state);
        if ((index = Array.IndexOf(KnobPushIds, control)) >= 0)
            return new(ControlKind.Knob, index, state != 0 ? InputAction.Down : InputAction.Up, control, state);
        for (var knob = 0; knob < KnobRotateIds.Length; knob++)
        {
            if (control == KnobRotateIds[knob].Left)
                return new(ControlKind.Knob, knob, InputAction.RotateLeft, control, state);
            if (control == KnobRotateIds[knob].Right)
                return new(ControlKind.Knob, knob, InputAction.RotateRight, control, state);
        }
        if (control == SwipeIds.Left)
            return new(ControlKind.Swipe, 0, InputAction.SwipeLeft, control, state);
        if (control == SwipeIds.Right)
            return new(ControlKind.Swipe, 0, InputAction.SwipeRight, control, state);
        return null;
    }

    public string Describe(ControlEvent e) => e.Kind switch
    {
        ControlKind.Key => $"key r{KeyPosition(e.Index).Row}c{KeyPosition(e.Index).Column}",
        ControlKind.Zone => $"zone {e.Index + 1}",
        ControlKind.Knob => $"knob {e.Index + 1}",
        _ => "strip",
    };
}

public static class KnownModels
{
    /// <summary>MiraBox N4: 2×5 keys of 112×112, a strip of four 176×112 zones and four knobs.</summary>
    public static readonly DeviceModel MiraboxN4 = new()
    {
        Id = "mirabox-n4",
        Name = "MiraBox N4",
        VendorId = 0x6602,
        ProductId = 0x1001,
        UsagePage = 0xFFA0,
        Usage = 0x01,
        Columns = 5,
        KeySize = new(112, 112),
        ZoneSize = new(176, 112),
        // The firmware numbers images strip first, then the bottom row, then the top row.
        KeyImageIds = [11, 12, 13, 14, 15, 6, 7, 8, 9, 10],
        ZoneImageIds = [1, 2, 3, 4],
        KeyInputIds = [1, 2, 3, 4, 5, 6, 7, 8, 9, 10],
        ZoneInputIds = [0x40, 0x41, 0x42, 0x43],
        KnobPushIds = [0x37, 0x35, 0x33, 0x36],
        KnobRotateIds = [(0xA0, 0xA1), (0x50, 0x51), (0x90, 0x91), (0x70, 0x71)],
        SwipeIds = (0x38, 0x39),
        Rotation = 180,
    };

    /// <summary>
    /// MiraBox N4E: the N4 panel behind another USB id. Verified on hardware (firmware V3.293N4E.01.007):
    /// every image slot, input id and orientation matches. See docs/protocolo-n4e.md.
    /// </summary>
    public static readonly DeviceModel MiraboxN4E = MiraboxN4 with
    {
        Id = "mirabox-n4e",
        Name = "MiraBox N4E",
        VendorId = 0x6603,
        ProductId = 0x1007,
        Experimental = false,
    };

    public static IReadOnlyList<DeviceModel> All { get; } = [MiraboxN4E, MiraboxN4];

    public static DeviceModel? Find(ushort vendorId, ushort productId) =>
        All.FirstOrDefault(m => m.VendorId == vendorId && m.ProductId == productId);
}
