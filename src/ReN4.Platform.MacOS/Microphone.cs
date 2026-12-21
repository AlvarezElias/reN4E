using System.Runtime.InteropServices;

namespace ReN4.Platform.MacOS;

// Change only the default input's master mute. Zero gain is not equivalent to muting a device.
internal sealed partial class Microphone
{
    private const string Library = "/System/Library/Frameworks/CoreAudio.framework/CoreAudio";
    private readonly Lock _gate = new();

    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct Address(uint Selector, uint Scope, uint Element = 0);

    private static readonly Address DefaultInput = new(0x64496E20, 0x676C6F62); // dIn , glob
    private static readonly Address InputMute = new(0x6D757465, 0x696E7074); // mute, inpt

    [LibraryImport(Library)]
    private static partial int AudioObjectGetPropertyData(uint id, in Address address, uint qualifierSize,
        nint qualifier, ref uint size, out uint data);

    [LibraryImport(Library)]
    private static partial int AudioObjectSetPropertyData(uint id, in Address address, uint qualifierSize,
        nint qualifier, uint size, in uint data);

    private static uint? Read(uint id, Address address)
    {
        uint size = sizeof(uint);
        return AudioObjectGetPropertyData(id, in address, 0, 0, ref size, out var value) == 0 && size == sizeof(uint)
            ? value : null;
    }

    public bool? Muted()
    {
        lock (_gate)
        {
            return OperatingSystem.IsMacOS() && Read(1, DefaultInput) is > 0 and uint device &&
                Read(device, InputMute) is uint value ? value != 0 : null;
        }
    }

    public PlatformResult Set(bool? muted)
    {
        lock (_gate)
        {
            if (!OperatingSystem.IsMacOS() || Read(1, DefaultInput) is not uint device || device == 0 ||
                Read(device, InputMute) is not uint previous)
                return PlatformResult.Fail("El micrófono predeterminado no admite el control de silencio.");
            var desired = (muted ?? previous == 0) ? 1u : 0u;
            if (desired == previous) return PlatformResult.Ok();
            return Read(1, DefaultInput) == device &&
                AudioObjectSetPropertyData(device, in InputMute, 0, 0, sizeof(uint), in desired) == 0
                ? PlatformResult.Ok()
                : PlatformResult.Fail("No se pudo cambiar el silencio del micrófono predeterminado.");
        }
    }
}
