namespace ReN4.Platform.MacOS;

/// <summary>
/// Virtual key codes from <c>Carbon/HIToolbox/Events.h</c> (<c>kVK_*</c>). They name physical positions on an ANSI
/// keyboard, so <c>z</c> is the key that types z on a US layout, wherever that character sits on another one.
/// </summary>
public static class KeyCodes
{
    public const ushort Return = 0x24;
    public const ushort Tab = 0x30;
    public const ushort Space = 0x31;
    public const ushort Delete = 0x33;
    public const ushort Escape = 0x35;

    public const ushort Command = 0x37;
    public const ushort Shift = 0x38;
    public const ushort Option = 0x3A;
    public const ushort Control = 0x3B;

    private static readonly Dictionary<string, ushort> Keys = new(StringComparer.OrdinalIgnoreCase)
    {
        ["a"] = 0x00, ["s"] = 0x01, ["d"] = 0x02, ["f"] = 0x03, ["h"] = 0x04, ["g"] = 0x05, ["z"] = 0x06, ["x"] = 0x07,
        ["c"] = 0x08, ["v"] = 0x09, ["b"] = 0x0B, ["q"] = 0x0C, ["w"] = 0x0D, ["e"] = 0x0E, ["r"] = 0x0F, ["y"] = 0x10,
        ["t"] = 0x11, ["o"] = 0x1F, ["u"] = 0x20, ["i"] = 0x22, ["p"] = 0x23, ["l"] = 0x25, ["j"] = 0x26, ["k"] = 0x28,
        ["n"] = 0x2D, ["m"] = 0x2E,

        ["1"] = 0x12, ["2"] = 0x13, ["3"] = 0x14, ["4"] = 0x15, ["5"] = 0x17, ["6"] = 0x16, ["7"] = 0x1A, ["8"] = 0x1C,
        ["9"] = 0x19, ["0"] = 0x1D,

        ["f1"] = 0x7A, ["f2"] = 0x78, ["f3"] = 0x63, ["f4"] = 0x76, ["f5"] = 0x60, ["f6"] = 0x61, ["f7"] = 0x62,
        ["f8"] = 0x64, ["f9"] = 0x65, ["f10"] = 0x6D, ["f11"] = 0x67, ["f12"] = 0x6F, ["f13"] = 0x69, ["f14"] = 0x6B,
        ["f15"] = 0x71, ["f16"] = 0x6A, ["f17"] = 0x40, ["f18"] = 0x4F, ["f19"] = 0x50, ["f20"] = 0x5A,

        ["left"] = 0x7B, ["right"] = 0x7C, ["down"] = 0x7D, ["up"] = 0x7E,

        ["space"] = Space, ["return"] = Return, ["enter"] = Return, ["tab"] = Tab, ["esc"] = Escape, ["escape"] = Escape,
        ["delete"] = Delete, ["backspace"] = Delete, ["forwarddelete"] = 0x75,
        ["home"] = 0x73, ["end"] = 0x77, ["pageup"] = 0x74, ["pagedown"] = 0x79,

        ["-"] = 0x1B, ["minus"] = 0x1B, ["="] = 0x18, ["equal"] = 0x18, ["plus"] = 0x18,
        ["["] = 0x21, ["]"] = 0x1E, ["\\"] = 0x2A, [";"] = 0x29, ["'"] = 0x27, [","] = 0x2B, ["comma"] = 0x2B,
        ["."] = 0x2F, ["period"] = 0x2F, ["/"] = 0x2C, ["slash"] = 0x2C, ["`"] = 0x32,
    };

    private static readonly Dictionary<string, KeyModifiers> Modifiers = new(StringComparer.OrdinalIgnoreCase)
    {
        ["cmd"] = KeyModifiers.Command, ["command"] = KeyModifiers.Command,
        ["ctrl"] = KeyModifiers.Control, ["control"] = KeyModifiers.Control,
        ["alt"] = KeyModifiers.Option, ["option"] = KeyModifiers.Option, ["opt"] = KeyModifiers.Option,
        ["shift"] = KeyModifiers.Shift,
    };

    public static bool TryGetKey(string name, out ushort keyCode) => Keys.TryGetValue(name, out keyCode);

    public static bool TryGetModifier(string name, out KeyModifiers modifier) => Modifiers.TryGetValue(name, out modifier);

    /// <summary>The key that is physically pressed for a modifier.</summary>
    public static ushort ModifierKey(KeyModifiers modifier) => modifier switch
    {
        KeyModifiers.Command => Command,
        KeyModifiers.Shift => Shift,
        KeyModifiers.Option => Option,
        KeyModifiers.Control => Control,
        _ => throw new ArgumentOutOfRangeException(nameof(modifier), modifier, "Expected a single modifier."),
    };

    /// <summary>
    /// The <c>CGEventFlags</c> of a key event. macOS marks the arrows as function and keypad keys, and the shortcuts for
    /// spaces and Mission Control expect those marks, so setting the modifiers must not erase them.
    /// </summary>
    public static ulong EventFlags(ushort keyCode, ulong modifierFlags) =>
        keyCode is >= 0x7B and <= 0x7E ? modifierFlags | ArrowFlags : modifierFlags;

    // kCGEventFlagMaskSecondaryFn | kCGEventFlagMaskNumericPad
    private const ulong ArrowFlags = 0x00800000 | 0x00200000;

    /// <summary>The <c>CGEventFlags</c> mask for a modifier.</summary>
    public static ulong FlagMask(KeyModifiers modifier) => modifier switch
    {
        KeyModifiers.Shift => 0x00020000,
        KeyModifiers.Control => 0x00040000,
        KeyModifiers.Option => 0x00080000,
        KeyModifiers.Command => 0x00100000,
        _ => throw new ArgumentOutOfRangeException(nameof(modifier), modifier, "Expected a single modifier."),
    };

    internal static IEnumerable<KeyValuePair<string, ushort>> AllKeys => Keys;
}
