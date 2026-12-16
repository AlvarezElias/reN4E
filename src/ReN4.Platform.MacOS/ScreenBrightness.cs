using System.Runtime.InteropServices;
using ReN4.Platform.MacOS.Native;

namespace ReN4.Platform.MacOS;

/// <summary>Exact brightness of the Mac's main display. Optional: the system keys work without it.</summary>
public interface IScreenBrightness
{
    /// <summary>Brightness 0-100, or null when this Mac does not answer.</summary>
    int? Get();

    PlatformResult Set(int percent);
}

/// <summary>
/// Reads and sets the brightness through the private <c>DisplayServices</c> framework (<c>DisplayServicesGetBrightness</c>
/// and <c>DisplayServicesSetBrightness</c>). It is loaded at runtime and never required: if the framework or a symbol
/// is missing, or the display does not answer, the functions report it instead of failing.
/// </summary>
public sealed unsafe class ScreenBrightness : IScreenBrightness
{
    private const string LibraryPath = "/System/Library/PrivateFrameworks/DisplayServices.framework/DisplayServices";

    private readonly Lazy<(nint Get, nint Set)> _symbols = new(Load);

    public static string UnavailableMessage => "Este Mac no permite fijar el brillo exacto; usa un paso.";

    public int? Get()
    {
        var (get, _) = _symbols.Value;
        if (get == 0)
        {
            return null;
        }

        float level = 0;
        var status = ((delegate* unmanaged<uint, float*, int>)get)(CoreGraphics.CGMainDisplayID(), &level);
        return status == 0 && level is >= 0 and <= 1 ? (int)Math.Round(level * 100) : null;
    }

    public PlatformResult Set(int percent)
    {
        var (_, set) = _symbols.Value;
        if (set == 0 || Get() is null)
        {
            return PlatformResult.Fail(UnavailableMessage);
        }

        var status = ((delegate* unmanaged<uint, float, int>)set)(CoreGraphics.CGMainDisplayID(), Math.Clamp(percent, 0, 100) / 100f);
        return status == 0 ? PlatformResult.Ok() : PlatformResult.Fail(UnavailableMessage);
    }

    private static (nint Get, nint Set) Load()
    {
        if (!NativeLibrary.TryLoad(LibraryPath, out var handle))
        {
            return (0, 0);
        }

        NativeLibrary.TryGetExport(handle, "DisplayServicesGetBrightness", out var get);
        NativeLibrary.TryGetExport(handle, "DisplayServicesSetBrightness", out var set);
        return (get, set);
    }
}
