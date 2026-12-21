using ReN4.Platform.MacOS.Native;

namespace ReN4.Platform.MacOS;

public static class DisplayPower
{
    /// <summary>Checks all online displays, including sleeping ones omitted by the active display list.</summary>
    public static unsafe bool? IsAwake()
    {
        if (!OperatingSystem.IsMacOS()) return null;

        const int capacity = 32;
        uint* displays = stackalloc uint[capacity];
        uint count;
        if (CoreGraphics.CGGetOnlineDisplayList(capacity, displays, &count) != 0 || count == 0 || count > capacity)
        {
            return null;
        }

        for (var i = 0; i < count; i++)
        {
            if (CoreGraphics.CGDisplayIsAsleep(displays[i]) == 0) return true;
        }

        return false;
    }
}
