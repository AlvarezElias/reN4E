using ReN4.Platform.MacOS.Native;

namespace ReN4.Platform.MacOS;

internal sealed record ActiveApp(int Pid, string? BundleId, string? Path);

internal interface IActiveApplication
{
    ActiveApp? Read();
    bool Hide(int pid);
    PlatformResult CycleWindows(int pid);
}

// Use a fresh PID rather than the last profile-switching poll. No app inventory or simulated keystrokes.
internal sealed class ActiveApplication : IActiveApplication
{
    public ActiveApp? Read()
    {
        var pool = ObjC.objc_autoreleasePoolPush();
        try
        {
            if (ProcessManagerSource.FrontPid() is not { } pid) return null;
            var app = ByPid(pid);
            if (app == 0) return null;
            var id = ObjC.SendForString(ObjC.Send(app, "bundleIdentifier"), "UTF8String");
            var path = ObjC.SendForString(ObjC.Send(ObjC.Send(app, "bundleURL"), "path"), "UTF8String");
            return new(pid, id, path);
        }
        catch (EntryPointNotFoundException)
        {
            // If Process Manager goes away, keep the usual open/focus behavior.
            return null;
        }
        finally
        {
            ObjC.objc_autoreleasePoolPop(pool);
        }
    }

    private readonly WindowCycle _cycle = new();
    public PlatformResult CycleWindows(int pid) => _cycle.Next(pid);

    public bool Hide(int pid)
    {
        var pool = ObjC.objc_autoreleasePoolPush();
        try
        {
            var app = ByPid(pid);
            return app != 0 && ProcessManagerSource.FrontPid() == pid && ObjC.SendForBool(app, "hide");
        }
        finally
        {
            ObjC.objc_autoreleasePoolPop(pool);
        }
    }

    private static nint ByPid(int pid) =>
        ObjC.Send(ObjC.GetClass("NSRunningApplication"), "runningApplicationWithProcessIdentifier:", pid);
}
