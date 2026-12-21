using System.Runtime.InteropServices;
using System.Text;

namespace ReN4.Platform.MacOS.Native;

/// <summary>The CoreFoundation calls the platform services need.</summary>
internal static unsafe partial class CoreFoundation
{
    private const string Lib = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";

    public const uint StringEncodingUtf8 = 0x08000100;
    public const nint NumberSInt64 = 4;

    private static readonly nint Handle = NativeLibrary.Load(Lib);

    public static readonly nint TypeDictionaryKeyCallBacks = NativeLibrary.GetExport(Handle, "kCFTypeDictionaryKeyCallBacks");
    public static readonly nint TypeDictionaryValueCallBacks = NativeLibrary.GetExport(Handle, "kCFTypeDictionaryValueCallBacks");
    public static readonly nint BooleanTrue = *(nint*)NativeLibrary.GetExport(Handle, "kCFBooleanTrue");

    [LibraryImport(Lib)] public static partial nint CFURLCreateFromFileSystemRepresentation(nint allocator, byte* bytes, nint length, byte directory);
    [LibraryImport(Lib)] public static partial nint CFBundleCopyInfoDictionaryForURL(nint url);
    [LibraryImport(Lib)] public static partial byte CFEqual(nint first, nint second);
    [LibraryImport(Lib)] public static partial void CFRelease(nint cf);
    [LibraryImport(Lib)] public static partial nuint CFGetTypeID(nint cf);
    [LibraryImport(Lib)] public static partial nuint CFStringGetTypeID();
    [LibraryImport(Lib)] public static partial nuint CFNumberGetTypeID();
    [LibraryImport(Lib)] public static partial nint CFStringCreateWithBytes(nint allocator, byte* bytes, nint length, uint encoding, byte isExternal);
    [LibraryImport(Lib)] public static partial nint CFStringGetLength(nint text);
    [LibraryImport(Lib)] public static partial nint CFStringGetMaximumSizeForEncoding(nint length, uint encoding);

    [LibraryImport(Lib)]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool CFStringGetCString(nint text, byte* buffer, nint size, uint encoding);

    [LibraryImport(Lib)]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool CFNumberGetValue(nint number, nint type, void* value);

    [LibraryImport(Lib)] public static partial nint CFArrayGetCount(nint array);
    [LibraryImport(Lib)] public static partial nint CFArrayGetValueAtIndex(nint array, nint index);
    [LibraryImport(Lib)] public static partial nint CFDictionaryCreateMutable(nint allocator, nint capacity, nint keyCallBacks, nint valueCallBacks);
    [LibraryImport(Lib)] public static partial void CFDictionarySetValue(nint dictionary, nint key, nint value);
    [LibraryImport(Lib)] public static partial nint CFDictionaryGetValue(nint dictionary, nint key);

    /// <summary>Creates a CFString. The caller releases it.</summary>
    public static nint CreateString(string value)
    {
        var bytes = Encoding.UTF8.GetBytes(value);
        fixed (byte* p = bytes)
            return CFStringCreateWithBytes(0, p, bytes.Length, StringEncodingUtf8, 0);
    }

    public static string? ReadString(nint cf)
    {
        if (cf == 0 || CFGetTypeID(cf) != CFStringGetTypeID())
            return null;
        var size = CFStringGetMaximumSizeForEncoding(CFStringGetLength(cf), StringEncodingUtf8) + 1;
        var buffer = new byte[size];
        fixed (byte* p = buffer)
            return CFStringGetCString(cf, p, size, StringEncodingUtf8) ? Marshal.PtrToStringUTF8((nint)p) : null;
    }

    public static long? ReadNumber(nint cf)
    {
        if (cf == 0 || CFGetTypeID(cf) != CFNumberGetTypeID())
            return null;
        long value;
        return CFNumberGetValue(cf, NumberSInt64, &value) ? value : null;
    }

    /// <summary>Looks a value up by a key written as plain text. The returned value is not retained.</summary>
    public static nint GetValue(nint dictionary, string key)
    {
        var cfKey = CreateString(key);
        try
        {
            return CFDictionaryGetValue(dictionary, cfKey);
        }
        finally
        {
            CFRelease(cfKey);
        }
    }
}
