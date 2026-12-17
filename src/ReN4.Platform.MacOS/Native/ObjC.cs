using System.Runtime.InteropServices;

namespace ReN4.Platform.MacOS.Native;

/// <summary>
/// The Objective-C runtime. <c>objc_msgSend</c> has no fixed signature, so each shape that is used gets its own
/// typed function pointer. Only calls without struct returns are needed, so no <c>_stret</c> variants.
/// </summary>
internal static unsafe partial class ObjC
{
    private const string Lib = "/usr/lib/libobjc.A.dylib";
    private const string AppKitPath = "/System/Library/Frameworks/AppKit.framework/AppKit";

    private static readonly nint Handle = NativeLibrary.Load(Lib);
    private static readonly nint MsgSend = NativeLibrary.GetExport(Handle, "objc_msgSend");
    private static readonly Lock AppKitLock = new();
    private static bool _appKitLoaded;

    [StructLayout(LayoutKind.Sequential)]
    public struct Point
    {
        public double X;
        public double Y;
    }

    [LibraryImport(Lib, StringMarshalling = StringMarshalling.Utf8)] public static partial nint objc_getClass(string name);
    [LibraryImport(Lib, StringMarshalling = StringMarshalling.Utf8)] public static partial nint sel_registerName(string name);
    [LibraryImport(Lib)] public static partial nint objc_autoreleasePoolPush();
    [LibraryImport(Lib)] public static partial void objc_autoreleasePoolPop(nint pool);

    /// <summary>Loads AppKit (the classes live there) without starting an application or a run loop.</summary>
    public static void EnsureAppKit()
    {
        lock (AppKitLock)
        {
            if (_appKitLoaded)
                return;
            NativeLibrary.Load(AppKitPath);
            _appKitLoaded = true;
        }
    }

    public static nint GetClass(string name)
    {
        EnsureAppKit();
        return objc_getClass(name);
    }

    /// <summary>[receiver selector] returning an object or pointer.</summary>
    public static nint Send(nint receiver, string selector) =>
        ((delegate* unmanaged<nint, nint, nint>)MsgSend)(receiver, sel_registerName(selector));

    public static nint Send(nint receiver, string selector, nint argument) =>
        ((delegate* unmanaged<nint, nint, nint, nint>)MsgSend)(receiver, sel_registerName(selector), argument);

    public static bool SendForBool(nint receiver, string selector) =>
        ((delegate* unmanaged<nint, nint, byte>)MsgSend)(receiver, sel_registerName(selector)) != 0;

    /// <summary>[receiver selector:int] returning an object or pointer.</summary>
    public static nint Send(nint receiver, string selector, int argument) =>
        ((delegate* unmanaged<nint, nint, int, nint>)MsgSend)(receiver, sel_registerName(selector), argument);

    /// <summary>[receiver selector] returning a C string, as <c>UTF8String</c> does.</summary>
    public static string? SendForString(nint receiver, string selector)
    {
        var chars = Send(receiver, selector);
        return chars == 0 ? null : Marshal.PtrToStringUTF8(chars);
    }

    /// <summary>+[NSEvent otherEventWithType:location:modifierFlags:timestamp:windowNumber:context:subtype:data1:data2:]</summary>
    public static nint NewOtherEvent(nint eventClass, nuint type, nuint modifierFlags, short subtype, nint data1, nint data2) =>
        ((delegate* unmanaged<nint, nint, nuint, Point, nuint, double, nint, nint, short, nint, nint, nint>)MsgSend)(
            eventClass,
            sel_registerName("otherEventWithType:location:modifierFlags:timestamp:windowNumber:context:subtype:data1:data2:"),
            type, default, modifierFlags, 0, 0, 0, subtype, data1, data2);
}
