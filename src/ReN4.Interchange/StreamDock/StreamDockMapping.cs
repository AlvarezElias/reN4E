namespace ReN4.Interchange.StreamDock;

/// <summary>Panel geometry of a StreamDock model, in StreamDock coordinates (<c>x</c> = column, <c>y</c> = row, from 0).</summary>
public sealed record DeviceGrid(int KeyColumns, int KeyRows, int Knobs);

public enum TargetKind
{
    Key,
    Knob,
    Strip,
}

public readonly record struct MappedSlot(TargetKind Kind, string Key);

/// <summary>
/// Everything that is a guess about StreamDock lives in this file so it is easy to correct once the
/// user checks it against the real application (see docs/formato-streamdock.md).
/// </summary>
public static class StreamDockMapping
{
    /// <summary>Grid by <c>DeviceModel</c>. Edit here when the real coordinates are confirmed.</summary>
    public static IReadOnlyDictionary<string, DeviceGrid> Grids { get; } = new Dictionary<string, DeviceGrid>(StringComparer.Ordinal)
    {
        ["20GBA9901"] = new(KeyColumns: 5, KeyRows: 2, Knobs: 4),
    };

    /// <summary>Used for models that are not in <see cref="Grids"/>: the N4 panel, coordinates from 0.</summary>
    public static DeviceGrid Fallback { get; } = new(KeyColumns: 5, KeyRows: 2, Knobs: 4);

    /// <summary>
    /// Maps a source coordinate to a slot of the N4. Null means the coordinate does not exist on the
    /// panel (the importer reports it instead of dropping it silently).
    /// </summary>
    public static MappedSlot? Map(DeviceGrid grid, string controller, int x, int y, bool isTouchbar)
    {
        if (isTouchbar || (x == -1 && y == -1)) return new MappedSlot(TargetKind.Strip, "");

        if (string.Equals(controller, "Knob", StringComparison.OrdinalIgnoreCase))
        {
            return x >= 0 && x < grid.Knobs ? new MappedSlot(TargetKind.Knob, (x + 1).ToString()) : null;
        }

        return x >= 0 && x < grid.KeyColumns && y >= 0 && y < grid.KeyRows
            ? new MappedSlot(TargetKind.Key, $"{y + 1},{x + 1}")
            : null;
    }

    public const int VolumeStep = 2;
    public const int BrightnessStep = 10;

    /// <summary><c>actionIdx</c> of <c>system.volume</c> on a key. Unconfirmed: reported as a warning.</summary>
    public static IReadOnlyDictionary<int, (string Type, int Step)> VolumeIndexes { get; } = new Dictionary<int, (string, int)>
    {
        [0] = ("audio.volume", VolumeStep),
        [1] = ("audio.volume", -VolumeStep),
        [2] = ("audio.mute", 0),
    };

    /// <summary><c>actionIdx</c> of <c>device.brightness</c> on a key. Unconfirmed.</summary>
    public static IReadOnlyDictionary<int, int> BrightnessIndexes { get; } = new Dictionary<int, int>
    {
        [0] = BrightnessStep,
        [1] = -BrightnessStep,
    };

    /// <summary><c>actionIdx</c> of <c>system.multimedia</c>. Unconfirmed; 3 and 18 have no known meaning.</summary>
    public static IReadOnlyDictionary<int, string> MultimediaIndexes { get; } = new Dictionary<int, string>
    {
        [0] = "playpause",
        [1] = "next",
        [2] = "previous",
    };

    /// <summary>macOS virtual key codes (ANSI layout) to the key names reN4 uses in <c>hotkey</c>.</summary>
    public static IReadOnlyDictionary<int, string> VirtualKeys { get; } = new Dictionary<int, string>
    {
        [0] = "a", [1] = "s", [2] = "d", [3] = "f", [4] = "h", [5] = "g", [6] = "z", [7] = "x", [8] = "c", [9] = "v",
        [11] = "b", [12] = "q", [13] = "w", [14] = "e", [15] = "r", [16] = "y", [17] = "t",
        [18] = "1", [19] = "2", [20] = "3", [21] = "4", [22] = "6", [23] = "5", [24] = "=", [25] = "9", [26] = "7",
        [27] = "-", [28] = "8", [29] = "0", [30] = "]", [31] = "o", [32] = "u", [33] = "[", [34] = "i", [35] = "p",
        [36] = "return", [37] = "l", [38] = "j", [39] = "'", [40] = "k", [41] = ";", [42] = "\\", [43] = ",",
        [44] = "/", [45] = "n", [46] = "m", [47] = ".", [48] = "tab", [49] = "space", [50] = "`",
        [51] = "delete", [53] = "escape",
        [96] = "f5", [97] = "f6", [98] = "f7", [99] = "f3", [100] = "f8", [101] = "f9", [103] = "f11",
        [109] = "f10", [111] = "f12", [115] = "home", [116] = "pageup", [117] = "forwarddelete", [118] = "f4",
        [119] = "end", [120] = "f2", [121] = "pagedown", [122] = "f1",
        [123] = "left", [124] = "right", [125] = "down", [126] = "up",
    };
}
