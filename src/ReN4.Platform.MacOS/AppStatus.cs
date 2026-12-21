using ReN4.Platform.MacOS.Native;

namespace ReN4.Platform.MacOS;

public static class AppStatus
{
    /// <summary>Looks up one bundle without launching it or scanning the installed apps.</summary>
    public static bool? IsRunning(string bundleId)
    {
        if (!OperatingSystem.IsMacOS() || string.IsNullOrWhiteSpace(bundleId)) return null;
        var pool = ObjC.objc_autoreleasePoolPush();
        var id = CoreFoundation.CreateString(bundleId);
        try
        {
            if (id == 0) return null;
            var apps = ObjC.Send(ObjC.GetClass("NSRunningApplication"), "runningApplicationsWithBundleIdentifier:", id);
            return apps == 0 ? null : CoreFoundation.CFArrayGetCount(apps) > 0;
        }
        finally
        {
            if (id != 0) CoreFoundation.CFRelease(id);
            ObjC.objc_autoreleasePoolPop(pool);
        }
    }

    /// <summary>Only fixed AppleScript sources are allowed. The caller first checks the player is running.</summary>
    public static async Task<bool?> IsPlayingAsync(IProcessRunner runner, string bundleId, CancellationToken ct)
    {
        var script = bundleId switch
        {
            "com.apple.Music" => "if application id \"com.apple.Music\" is running then tell application id \"com.apple.Music\" to return (player state is playing)",
            "com.spotify.client" => "if application id \"com.spotify.client\" is running then tell application id \"com.spotify.client\" to return (player state is playing)",
            _ => null,
        };
        if (script is null) return null;

        var result = await runner.RunAsync(new ProcessSpec
        {
            FileName = "/usr/bin/osascript",
            Arguments = ["-e", script],
            Timeout = TimeSpan.FromSeconds(4),
        }, ct).ConfigureAwait(false);
        return result.Success && bool.TryParse(result.StandardOutput.Trim(), out var playing) ? playing : null;
    }
}
