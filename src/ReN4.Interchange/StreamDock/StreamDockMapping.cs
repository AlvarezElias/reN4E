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
    // ---- device types ---------------------------------------------------------------------------

    /// <summary>
    /// <c>DeviceUUID</c> of the root manifest is the device <b>type</b> (not the serial number). These share the
    /// N4E grid. Compared without surrounding spaces and ignoring case.
    /// </summary>
    public static IReadOnlySet<string> N4Family { get; } =
        new HashSet<string>(["MBox-N4E", "MBox-N4", "N4ProE", "N4Pro"], StringComparer.OrdinalIgnoreCase);

    public static bool IsN4Family(string? deviceType) => deviceType is not null && N4Family.Contains(deviceType.Trim());

    private static readonly Dictionary<string, string> DeviceNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ["MBox-N4E"] = "N4E",
        ["MBox-N4"] = "N4",
        ["N4ProE"] = "N4 Pro E",
        ["N4Pro"] = "N4 Pro",
        ["K1ProUS"] = "K1 Pro",
        ["XL"] = "XL",
        ["MBox-N3"] = "N3",
        ["MBox-N3E"] = "N3E",
        ["MBox-N1E"] = "N1E",
        ["H1Pro"] = "H1 Pro",
        ["H1V3-E"] = "H1 V3 E",
        ["M18V25"] = "M18 V25",
        ["M18V25E"] = "M18 V25E",
        ["293V25"] = "293 V25",
        ["293V3"] = "293 V3",
        ["293V3E"] = "293 V3E",
        ["StreamDock[293S]"] = "293S",
        ["StreamDock[293SV3]"] = "293S V3",
    };

    /// <summary>Readable name of a device type; unknown types show as they are written.</summary>
    public static string DeviceName(string? deviceType)
    {
        var type = deviceType?.Trim() ?? "";
        if (type.Length == 0) return "Equipo sin tipo";
        return DeviceNames.GetValueOrDefault(type, type);
    }

    // ---- N4 family grid: 5 columns by 3 rows -------------------------------------------------------

    public const int N4Columns = 5;
    public const int N4Knobs = 4;

    /// <summary>Row of the source grid that holds the knobs (<c>x</c> 0 to 3 are knobs 1 to 4).</summary>
    public const int N4KnobRow = 0;

    /// <summary>
    /// Source rows 1 and 2 are the two rows of keys. Whether row 1 is the top row is not confirmed on the real
    /// panel (T10): set this to true if it turns out to be the bottom one.
    /// </summary>
    public const bool N4KeyRowsSwapped = false;

    /// <summary>
    /// Maps a coordinate of the N4 family grid. The <c>Controller</c> field is not used: it is empty on many
    /// actions of the knob row. Null means the coordinate does not exist on the panel.
    /// </summary>
    public static MappedSlot? MapN4(int x, int y, bool isTouchbar)
    {
        if (isTouchbar || (x == -1 && y == -1)) return new MappedSlot(TargetKind.Strip, "");

        if (y == N4KnobRow)
        {
            return x >= 0 && x < N4Knobs ? new MappedSlot(TargetKind.Knob, (x + 1).ToString()) : null;
        }

        if (y is < 1 or > 2 || x < 0 || x >= N4Columns) return null;

        var row = N4KeyRowsSwapped ? 3 - y : y;
        return new MappedSlot(TargetKind.Key, $"{row},{x + 1}");
    }

    // ---- other devices ------------------------------------------------------------------------------

    /// <summary>
    /// Grid assumed for profiles of other devices when they are imported on request: columns and rows from 0
    /// (the old reading), knobs by their <c>Controller</c>.
    /// </summary>
    public static DeviceGrid Fallback { get; } = new(KeyColumns: 5, KeyRows: 2, Knobs: 4);

    /// <summary>
    /// Maps a source coordinate of another device to a slot of the N4. Null means the coordinate does not exist
    /// on the panel (the importer reports it instead of dropping it silently).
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

    // ---- macOS apps behind the "touchbar" and quick actions ---------------------------------------

    public const string MissionControlApp = "/System/Applications/Mission Control.app";
    public const string SiriApp = "/System/Applications/Siri.app";
    public const string ScreenSaverApp = "/System/Library/CoreServices/ScreenSaverEngine.app";

    /// <summary>The app grid that replaced Launchpad in macOS 26.</summary>
    public const string AppsApp = "/System/Applications/Apps.app";

    public const string LaunchpadApp = "/System/Applications/Launchpad.app";

    /// <summary>Quick tools that just open an app.</summary>
    public static IReadOnlyDictionary<string, string> QuickToolApps { get; } = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["quicktool.calculator"] = "/System/Applications/Calculator.app",
        ["quicktool.mail"] = "/System/Applications/Mail.app",
        ["quicktool.music"] = "/System/Applications/Music.app",
    };

    public const string SleepScript = "tell application \"System Events\" to sleep";

    /// <summary>Browser buttons of the quick actions, as macOS shortcuts.</summary>
    public static IReadOnlyDictionary<string, string> BrowserHotkeys { get; } = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["hotkey.browser.back"] = "cmd+[",
        ["hotkey.browser.forward"] = "cmd+]",
        ["hotkey.browser.refresh"] = "cmd+r",
    };

    public const string ScreenshotHotkey = "cmd+shift+5";

    /// <summary>Friendly names of the integrations (plugins), by the first segment of their id.</summary>
    public static IReadOnlyDictionary<string, string> IntegrationNames { get; } = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["obsstudio"] = "OBS",
        ["time"] = "Hora",
        ["weather"] = "Clima",
        ["calendar"] = "Calendario",
        ["memo"] = "Notas",
        ["emoticons"] = "Emoticonos",
    };

    public const int VolumeStep = 2;
    public const int BrightnessStep = 10;

    /// <summary>Points per knob click for the Mac screen: one press of the system brightness key (1/16).</summary>
    public const int ScreenBrightnessKnobStep = 6;

    /// <summary>Points per key press for the Mac screen: two presses of the system key.</summary>
    public const int ScreenBrightnessKeyStep = 12;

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
