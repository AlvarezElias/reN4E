using System.Text.RegularExpressions;
using ReN4.Platform.MacOS.Native;

namespace ReN4.Platform.MacOS;

/// <summary>One way of asking macOS which app is in front. Returns its bundle id, or null when it cannot tell.</summary>
public interface IFrontmostAppSource
{
    string Name { get; }

    ValueTask<string?> GetBundleIdAsync(CancellationToken cancellationToken = default);
}

/// <summary>Bundle id of a running process, through <c>NSRunningApplication</c>.</summary>
internal static class RunningApplication
{
    public static string? BundleIdForPid(int pid)
    {
        var pool = ObjC.objc_autoreleasePoolPush();
        try
        {
            var cls = ObjC.GetClass("NSRunningApplication");
            var app = cls == 0 ? 0 : ObjC.Send(cls, "runningApplicationWithProcessIdentifier:", pid);
            return app == 0 ? null : ObjC.SendForString(ObjC.Send(app, "bundleIdentifier"), "UTF8String");
        }
        finally
        {
            ObjC.objc_autoreleasePoolPop(pool);
        }
    }
}

/// <summary><c>NSWorkspace.frontmostApplication</c>. AppKit keeps this value current from run loop notifications.</summary>
public sealed class NsWorkspaceSource : IFrontmostAppSource
{
    public string Name => "NSWorkspace.frontmostApplication";

    public ValueTask<string?> GetBundleIdAsync(CancellationToken cancellationToken = default)
    {
        var pool = ObjC.objc_autoreleasePoolPush();
        try
        {
            var workspace = ObjC.Send(ObjC.GetClass("NSWorkspace"), "sharedWorkspace");
            var app = workspace == 0 ? 0 : ObjC.Send(workspace, "frontmostApplication");
            var bundleId = app == 0 ? null : ObjC.SendForString(ObjC.Send(app, "bundleIdentifier"), "UTF8String");
            return ValueTask.FromResult(bundleId);
        }
        finally
        {
            ObjC.objc_autoreleasePoolPop(pool);
        }
    }
}

/// <summary>The owner of the front-most normal window (<c>CGWindowListCopyWindowInfo</c>), then its bundle id.</summary>
public sealed class WindowListSource : IFrontmostAppSource
{
    public string Name => "CGWindowList + NSRunningApplication";

    public ValueTask<string?> GetBundleIdAsync(CancellationToken cancellationToken = default)
    {
        var windows = CoreGraphics.CGWindowListCopyWindowInfo(
            CoreGraphics.WindowListOptionOnScreenOnly | CoreGraphics.WindowListExcludeDesktopElements, 0);
        if (windows == 0)
            return ValueTask.FromResult<string?>(null);
        try
        {
            // The list is ordered front to back. Layer 0 is a normal app window (the menu bar, Dock and overlays are higher).
            var count = CoreFoundation.CFArrayGetCount(windows);
            for (nint i = 0; i < count; i++)
            {
                var window = CoreFoundation.CFArrayGetValueAtIndex(windows, i);
                if (CoreFoundation.ReadNumber(CoreFoundation.GetValue(window, "kCGWindowLayer")) != 0)
                    continue;
                if (CoreFoundation.ReadNumber(CoreFoundation.GetValue(window, "kCGWindowOwnerPID")) is { } pid)
                    return ValueTask.FromResult(RunningApplication.BundleIdForPid((int)pid));
            }

            return ValueTask.FromResult<string?>(null);
        }
        finally
        {
            CoreFoundation.CFRelease(windows);
        }
    }
}

/// <summary>The Process Manager's front process (<c>GetFrontProcess</c>, deprecated but still present), then its bundle id.</summary>
public sealed unsafe class ProcessManagerSource : IFrontmostAppSource
{
    public string Name => "GetFrontProcess + NSRunningApplication";

    public ValueTask<string?> GetBundleIdAsync(CancellationToken cancellationToken = default)
    {
        ApplicationServices.ProcessSerialNumber psn = default;
        if (ApplicationServices.GetFrontProcess(&psn) != 0)
            return ValueTask.FromResult<string?>(null);
        int pid;
        if (ApplicationServices.GetProcessPID(&psn, &pid) != 0)
            return ValueTask.FromResult<string?>(null);
        return ValueTask.FromResult(RunningApplication.BundleIdForPid(pid));
    }
}

/// <summary><c>/usr/bin/lsappinfo front</c> and <c>info</c>: the same LaunchServices data the system itself uses.</summary>
public sealed partial class LsAppInfoSource : IFrontmostAppSource
{
    public const string LsAppInfoPath = "/usr/bin/lsappinfo";

    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(3);

    private readonly IProcessRunner _runner;

    public LsAppInfoSource(IProcessRunner? runner = null) => _runner = runner ?? new ProcessRunner();

    public string Name => "lsappinfo";

    public async ValueTask<string?> GetBundleIdAsync(CancellationToken cancellationToken = default)
    {
        var front = await RunAsync(["front"], cancellationToken).ConfigureAwait(false);
        var asn = ParseAsn(front);
        if (asn is null)
            return null;

        var info = await RunAsync(["info", "-only", "bundleid", asn], cancellationToken).ConfigureAwait(false);
        return ParseBundleId(info);
    }

    /// <summary>Extracts <c>ASN:0x0-0x1c01c:</c> from the output of <c>lsappinfo front</c>.</summary>
    internal static string? ParseAsn(string? output)
    {
        var match = AsnPattern().Match(output ?? "");
        return match.Success ? match.Value : null;
    }

    /// <summary>Extracts the bundle id from the output of <c>lsappinfo info</c>.</summary>
    internal static string? ParseBundleId(string? output)
    {
        var match = BundleIdPattern().Match(output ?? "");
        return match.Success ? match.Groups[1].Value : null;
    }

    private async Task<string?> RunAsync(string[] arguments, CancellationToken cancellationToken)
    {
        var result = await _runner.RunAsync(new ProcessSpec
        {
            FileName = LsAppInfoPath,
            Arguments = arguments,
            Timeout = Timeout,
            MaxOutputChars = 4096,
        }, cancellationToken).ConfigureAwait(false);
        return result.Success ? result.StandardOutput : null;
    }

    [GeneratedRegex(@"ASN:0x[0-9a-fA-F]+-0x[0-9a-fA-F]+:")]
    private static partial Regex AsnPattern();

    [GeneratedRegex("bundleID=\"([^\"]+)\"")]
    private static partial Regex BundleIdPattern();
}
