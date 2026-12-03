using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;

namespace ReN4.Device.Platform.MacOS;

/// <summary>The few CoreFoundation calls the HID layer needs.</summary>
[SupportedOSPlatform("macos")]
internal static unsafe partial class CoreFoundation
{
    private const string Lib = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";

    public const nint NumberSInt32 = 3;
    public const nint NumberSInt64 = 4;
    public const nint NumberFloat64 = 6;
    public const uint StringEncodingUtf8 = 0x08000100;

    private static readonly nint Handle = NativeLibrary.Load(Lib);

    public static readonly nint TypeDictionaryKeyCallBacks = NativeLibrary.GetExport(Handle, "kCFTypeDictionaryKeyCallBacks");
    public static readonly nint TypeDictionaryValueCallBacks = NativeLibrary.GetExport(Handle, "kCFTypeDictionaryValueCallBacks");
    public static readonly nint RunLoopDefaultMode = *(nint*)NativeLibrary.GetExport(Handle, "kCFRunLoopDefaultMode");

    [LibraryImport(Lib)] public static partial void CFRelease(nint cf);
    [LibraryImport(Lib)] public static partial nint CFRetain(nint cf);
    [LibraryImport(Lib)] public static partial nuint CFGetTypeID(nint cf);
    [LibraryImport(Lib)] public static partial nuint CFNumberGetTypeID();
    [LibraryImport(Lib)] public static partial nuint CFStringGetTypeID();
    [LibraryImport(Lib)] public static partial nint CFNumberCreate(nint allocator, nint type, void* value);

    [LibraryImport(Lib)]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool CFNumberGetValue(nint number, nint type, void* value);

    [LibraryImport(Lib)] public static partial nint CFStringCreateWithBytes(nint allocator, byte* bytes, nint length, uint encoding, byte isExternal);
    [LibraryImport(Lib)] public static partial nint CFStringGetLength(nint text);
    [LibraryImport(Lib)] public static partial nint CFStringGetMaximumSizeForEncoding(nint length, uint encoding);

    [LibraryImport(Lib)]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool CFStringGetCString(nint text, byte* buffer, nint size, uint encoding);

    [LibraryImport(Lib)] public static partial nint CFSetGetCount(nint set);
    [LibraryImport(Lib)] public static partial void CFSetGetValues(nint set, nint* values);
    [LibraryImport(Lib)] public static partial nint CFDictionaryCreateMutable(nint allocator, nint capacity, nint keyCallBacks, nint valueCallBacks);
    [LibraryImport(Lib)] public static partial void CFDictionarySetValue(nint dictionary, nint key, nint value);
    [LibraryImport(Lib)] public static partial nint CFDataCreateMutable(nint allocator, nint capacity);
    [LibraryImport(Lib)] public static partial nint CFDataGetLength(nint data);
    [LibraryImport(Lib)] public static partial byte* CFDataGetBytePtr(nint data);
    [LibraryImport(Lib)] public static partial nint CFRunLoopGetCurrent();
    [LibraryImport(Lib)] public static partial int CFRunLoopRunInMode(nint mode, double seconds, byte returnAfterSourceHandled);
    [LibraryImport(Lib)] public static partial void CFRunLoopStop(nint runLoop);

    /// <summary>Creates a CFString. The caller releases it.</summary>
    public static nint CreateString(string value)
    {
        var bytes = Encoding.UTF8.GetBytes(value);
        fixed (byte* p = bytes)
            return CFStringCreateWithBytes(0, p, bytes.Length, StringEncodingUtf8, 0);
    }

    /// <summary>Creates a CFNumber. The caller releases it.</summary>
    public static nint CreateNumber(long value) => CFNumberCreate(0, NumberSInt64, &value);

    public static nint CreateNumber(double value) => CFNumberCreate(0, NumberFloat64, &value);

    public static long? ReadNumber(nint cf)
    {
        if (cf == 0 || CFGetTypeID(cf) != CFNumberGetTypeID())
            return null;
        long value;
        return CFNumberGetValue(cf, NumberSInt64, &value) ? value : null;
    }

    public static string? ReadString(nint cf)
    {
        if (cf == 0 || CFGetTypeID(cf) != CFStringGetTypeID())
            return null;
        var size = CFStringGetMaximumSizeForEncoding(CFStringGetLength(cf), StringEncodingUtf8) + 1;
        var buffer = new byte[size];
        fixed (byte* p = buffer)
        {
            if (!CFStringGetCString(cf, p, size, StringEncodingUtf8))
                return null;
            return Marshal.PtrToStringUTF8((nint)p);
        }
    }
}

/// <summary>The IOKit HID Manager calls, in the shape Apple documents them.</summary>
[SupportedOSPlatform("macos")]
internal static unsafe partial class IOKit
{
    private const string Lib = "/System/Library/Frameworks/IOKit.framework/IOKit";

    public const uint OptionsNone = 0;
    public const int ReportTypeInput = 0;
    public const int ReportTypeOutput = 1;
    public const int ReportTypeFeature = 2;

    [LibraryImport(Lib)] public static partial nint IOHIDManagerCreate(nint allocator, uint options);
    [LibraryImport(Lib)] public static partial void IOHIDManagerSetDeviceMatching(nint manager, nint matching);
    [LibraryImport(Lib)] public static partial nint IOHIDManagerCopyDevices(nint manager);

    [LibraryImport(Lib)] public static partial nint IOHIDDeviceGetProperty(nint device, nint key);
    [LibraryImport(Lib)] public static partial int IOHIDDeviceOpen(nint device, uint options);
    [LibraryImport(Lib)] public static partial int IOHIDDeviceClose(nint device, uint options);
    [LibraryImport(Lib)] public static partial int IOHIDDeviceSetReport(nint device, int type, nint reportId, byte* report, nint length);
    [LibraryImport(Lib)] public static partial int IOHIDDeviceGetReport(nint device, int type, nint reportId, byte* report, nint* length);
    [LibraryImport(Lib)] public static partial void IOHIDDeviceScheduleWithRunLoop(nint device, nint runLoop, nint mode);
    [LibraryImport(Lib)] public static partial void IOHIDDeviceUnscheduleFromRunLoop(nint device, nint runLoop, nint mode);

    [LibraryImport(Lib)]
    public static partial void IOHIDDeviceRegisterInputReportCallback(
        nint device, byte* report, nint reportLength,
        delegate* unmanaged[Cdecl]<nint, int, nint, int, uint, byte*, nint, void> callback, nint context);

    [LibraryImport(Lib)]
    public static partial void IOHIDDeviceRegisterRemovalCallback(
        nint device, delegate* unmanaged[Cdecl]<nint, int, nint, void> callback, nint context);

    public static string Describe(int code) => code switch
    {
        0 => "success",
        unchecked((int)0xE00002E2) => "not permitted (kIOReturnNotPermitted)",
        unchecked((int)0xE00002C5) => "another program holds the device exclusively (kIOReturnExclusiveAccess)",
        unchecked((int)0xE00002C0) => "device not found (kIOReturnNoDevice)",
        unchecked((int)0xE00002D6) => "timed out (kIOReturnTimeout)",
        unchecked((int)0xE00002BC) => "general error (kIOReturnError)",
        unchecked((int)0xE00002ED) => "device not responding (kIOReturnNotResponding)",
        unchecked((int)0xE00002EB) => "device not ready (kIOReturnNotReady)",
        unchecked((int)0xE00002CD) => "device not open (kIOReturnNotOpen)",
        _ => $"IOReturn 0x{code:x8}",
    };
}
