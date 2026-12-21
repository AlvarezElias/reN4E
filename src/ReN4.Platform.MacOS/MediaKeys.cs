using ReN4.Platform.MacOS.Native;

namespace ReN4.Platform.MacOS;

/// <summary>Values of <c>NX_KEYTYPE_*</c> in <c>IOKit/hidsystem/ev_keymap.h</c>.</summary>
public enum MediaKey
{
    SoundUp = 0,
    SoundDown = 1,
    BrightnessUp = 2,
    BrightnessDown = 3,
    Mute = 7,
    PlayPause = 16,
    Next = 17,
    Previous = 18,
}

public interface IMediaKeys
{
    PlatformResult Send(MediaKey key);
}

/// <summary>
/// Volume and brightness through the system keys: macOS decides the step (1/16 per press) and shows its own
/// indicator. A step in percentage points is translated into a number of presses.
/// </summary>
public static class SystemKeySteps
{
    public const double PointsPerPress = 6.25;
    public const int MaxPresses = 16;

    /// <summary>Presses for <paramref name="step"/>: round(|step| / 6.25), at least 1 and at most 16.</summary>
    public static int PressesFor(int step) =>
        Math.Clamp((int)Math.Round(Math.Abs(step) / PointsPerPress, MidpointRounding.AwayFromZero), 1, MaxPresses);

    /// <summary>Presses the key <paramref name="presses"/> times; stops at the first failure.</summary>
    public static PlatformResult Press(IMediaKeys media, MediaKey key, int presses)
    {
        for (var i = 0; i < presses; i++)
        {
            var result = media.Send(key);
            if (!result.Success)
            {
                return result;
            }
        }

        return PlatformResult.Ok();
    }
}

/// <summary>
/// Media keys are not ordinary key codes: macOS delivers them as system-defined events (<c>NSSystemDefined</c>,
/// subtype 8) whose <c>data1</c> carries the key and its state. The only public way to build one is
/// <c>+[NSEvent otherEventWithType:...]</c>, so this goes through the Objective-C runtime and posts the event's
/// <c>CGEvent</c> at the HID level. Needs the Accessibility permission, like the keyboard.
/// </summary>
public sealed class MediaKeys : IMediaKeys
{
    private const nuint EventTypeSystemDefined = 14;
    private const short SubtypeAuxControlButtons = 8;
    private const int KeyDownState = 0xA;
    private const int KeyUpState = 0xB;

    private readonly IAccessibilityPermission _permission;

    public MediaKeys(IAccessibilityPermission? permission = null) => _permission = permission ?? new AccessibilityPermission();

    public PlatformResult Send(MediaKey key)
    {
        if (!Enum.IsDefined(key))
            return PlatformResult.Fail("Tecla multimedia desconocida.");
        if (!_permission.IsTrusted())
            return PlatformResult.Fail(Keyboard.AccessibilityMessage);

        var pool = ObjC.objc_autoreleasePoolPush();
        try
        {
            var eventClass = ObjC.GetClass("NSEvent");
            if (eventClass == 0)
                return PlatformResult.Fail("No se encontró NSEvent en este macOS.");

            foreach (var down in new[] { true, false })
            {
                var cgEvent = CreateCgEvent(eventClass, key, down);
                if (cgEvent == 0)
                    return PlatformResult.Fail("macOS no creó el evento multimedia.");
                CoreGraphics.CGEventPost(CoreGraphics.HidEventTap, cgEvent);
            }

            return PlatformResult.Ok();
        }
        finally
        {
            ObjC.objc_autoreleasePoolPop(pool);
        }
    }

    /// <summary>The <c>data1</c> and modifier flags of the system-defined event. Pure, so it can be tested.</summary>
    internal static (nint Data1, nuint ModifierFlags) Encode(MediaKey key, bool down)
    {
        var state = down ? KeyDownState : KeyUpState;
        return (((int)key << 16) | (state << 8), (nuint)(state << 8));
    }

    /// <summary>
    /// Builds the event and reports its Quartz type without posting it, to check on a real Mac that the Objective-C
    /// call works. Returns null when it does not.
    /// </summary>
    internal static uint? ProbeEventType(MediaKey key)
    {
        var pool = ObjC.objc_autoreleasePoolPush();
        try
        {
            var eventClass = ObjC.GetClass("NSEvent");
            var cgEvent = eventClass == 0 ? 0 : CreateCgEvent(eventClass, key, down: true);
            return cgEvent == 0 ? null : CoreGraphics.CGEventGetType(cgEvent);
        }
        finally
        {
            ObjC.objc_autoreleasePoolPop(pool);
        }
    }

    // The CGEvent belongs to the NSEvent, which the autorelease pool of the caller keeps alive.
    private static nint CreateCgEvent(nint eventClass, MediaKey key, bool down)
    {
        var (data1, flags) = Encode(key, down);
        var nsEvent = ObjC.NewOtherEvent(eventClass, EventTypeSystemDefined, flags, SubtypeAuxControlButtons, data1, -1);
        return nsEvent == 0 ? 0 : ObjC.Send(nsEvent, "CGEvent");
    }
}
