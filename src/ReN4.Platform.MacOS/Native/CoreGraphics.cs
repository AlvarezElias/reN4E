using System.Runtime.InteropServices;

namespace ReN4.Platform.MacOS.Native;

/// <summary>Quartz event services and the window list.</summary>
internal static unsafe partial class CoreGraphics
{
    private const string Lib = "/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics";

    public const int EventSourceStateHidSystem = 1;
    public const int HidEventTap = 0;

    public const uint WindowListOptionOnScreenOnly = 1 << 0;
    public const uint WindowListExcludeDesktopElements = 1 << 4;

    [LibraryImport(Lib)] public static partial nint CGEventSourceCreate(int stateId);
    [LibraryImport(Lib)] public static partial nint CGEventCreateKeyboardEvent(nint source, ushort virtualKey, [MarshalAs(UnmanagedType.U1)] bool keyDown);
    [LibraryImport(Lib)] public static partial void CGEventSetFlags(nint cgEvent, ulong flags);
    [LibraryImport(Lib)] public static partial void CGEventKeyboardSetUnicodeString(nint cgEvent, nint length, ushort* text);
    [LibraryImport(Lib)] public static partial void CGEventPost(int tap, nint cgEvent);
    [LibraryImport(Lib)] public static partial uint CGEventGetType(nint cgEvent);
    [LibraryImport(Lib)] public static partial uint CGMainDisplayID();
    [LibraryImport(Lib)] public static partial int CGGetOnlineDisplayList(uint capacity, uint* displays, uint* count);
    [LibraryImport(Lib)] public static partial uint CGDisplayIsAsleep(uint display);
    [LibraryImport(Lib)] public static partial nint CGWindowListCopyWindowInfo(uint option, uint relativeToWindow);
}
