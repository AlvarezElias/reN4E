using System.Runtime.InteropServices;

namespace ReN4.Platform.MacOS.Native;

/// <summary>Accessibility trust, Apple Events permission and the legacy Process Manager.</summary>
internal static unsafe partial class ApplicationServices
{
    private const string Lib = "/System/Library/Frameworks/ApplicationServices.framework/ApplicationServices";

    public const int ErrAEEventNotPermitted = -1743;
    public const int ErrAEEventWouldRequireUserConsent = -1744;
    public const int ErrProcNotFound = -600;

    private static readonly nint Handle = NativeLibrary.Load(Lib);

    public static readonly nint TrustedCheckOptionPrompt = *(nint*)NativeLibrary.GetExport(Handle, "kAXTrustedCheckOptionPrompt");

    [StructLayout(LayoutKind.Sequential)]
    public struct ProcessSerialNumber
    {
        public uint High;
        public uint Low;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct AEDesc
    {
        public uint DescriptorType;
        public nint DataHandle;
    }

    [LibraryImport(Lib)]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool AXIsProcessTrusted();

    [LibraryImport(Lib)]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool AXIsProcessTrustedWithOptions(nint options);

    [LibraryImport(Lib)] public static partial short AECreateDesc(uint typeCode, byte* data, nint size, AEDesc* result);
    [LibraryImport(Lib)] public static partial short AEDisposeDesc(AEDesc* desc);
    [LibraryImport(Lib)] public static partial int AEDeterminePermissionToAutomateTarget(AEDesc* target, uint eventClass, uint eventId, [MarshalAs(UnmanagedType.U1)] bool askUserIfNeeded);

    [LibraryImport(Lib)] public static partial int GetFrontProcess(ProcessSerialNumber* psn);
    [LibraryImport(Lib)] public static partial int GetProcessPID(ProcessSerialNumber* psn, int* pid);
}
