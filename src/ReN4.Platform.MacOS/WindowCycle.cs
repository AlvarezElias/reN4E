using System.Runtime.InteropServices;
using ReN4.Platform.MacOS.Native;

namespace ReN4.Platform.MacOS;

// Keep a single AX snapshot so changing z-order can't bounce between just the two front windows.
internal sealed partial class WindowCycle
{
    private const string Lib = "/System/Library/Frameworks/ApplicationServices.framework/ApplicationServices";
    [LibraryImport(Lib)] private static partial nint AXUIElementCreateApplication(int pid);
    [LibraryImport(Lib)] private static partial int AXUIElementCopyAttributeValue(nint element, nint attribute, out nint result);
    [LibraryImport(Lib)] private static partial int AXUIElementPerformAction(nint element, nint action);

    private sealed class Owned(nint value) : SafeHandle(0, true)
    {
        public override bool IsInvalid => handle == 0;
        public nint Value { get; } = value;
        protected override bool ReleaseHandle() { CoreFoundation.CFRelease(handle); return true; }
        public static Owned Take(nint value)
        {
            var result = new Owned(value);
            result.SetHandle(value);
            return result;
        }
    }

    private static Owned Copy(nint element, string name)
    {
        using var attribute = Owned.Take(CoreFoundation.CreateString(name));
        return Owned.Take(AXUIElementCopyAttributeValue(element, attribute.Value, out var value) == 0 ? value : 0);
    }

    private readonly Lock _gate = new();
    private Owned? _snapshot;
    private int _pid;
    private List<nint> _order = [];

    internal static List<T> Order<T>(List<T> visible, List<T> previous, T focused, Func<T, T, bool> equal)
    {
        var result = visible.OrderBy(item =>
        {
            var rank = previous.FindIndex(other => equal(item, other));
            return rank < 0 ? int.MaxValue : rank;
        }).ToList();
        var index = result.FindIndex(item => equal(item, focused));
        if (index >= 0) return [.. result.Skip(index + 1), .. result.Take(index + 1)];
        return result;
    }

    public PlatformResult Next(int pid)
    {
        if (!ApplicationServices.AXIsProcessTrusted())
            return PlatformResult.Fail("Para recorrer ventanas habilita Accesibilidad para reN4 o la terminal que lo ejecuta.");
        lock (_gate)
        {
            using var app = Owned.Take(AXUIElementCreateApplication(pid));
            if (app.IsInvalid) return PlatformResult.Fail("No se encontró la app.");
            using var focused = Copy(app.Value, "AXFocusedWindow");
            var snapshot = Copy(app.Value, "AXWindows");
            if (snapshot.IsInvalid) return PlatformResult.Fail("No se pudieron consultar las ventanas de la app.");
            var visible = new List<nint>();
            var count = CoreFoundation.CFArrayGetCount(snapshot.Value);
            for (var i = 0; i < count; i++)
            {
                var window = CoreFoundation.CFArrayGetValueAtIndex(snapshot.Value, i);
                using var minimized = Copy(window, "AXMinimized");
                using var subrole = Copy(window, "AXSubrole");
                if (minimized.Value != CoreFoundation.BooleanTrue && CoreFoundation.ReadString(subrole.Value) == "AXStandardWindow")
                    visible.Add(window);
            }

            _order = Order(visible, _pid == pid ? _order : [], focused.Value, (a, b) => b != 0 && CoreFoundation.CFEqual(a, b) != 0);
            _snapshot?.Dispose();
            _snapshot = snapshot;
            _pid = pid;
            if (_order.Count == 0) return PlatformResult.Ok();
            using var raise = Owned.Take(CoreFoundation.CreateString("AXRaise"));
            var ok = ProcessManagerSource.FrontPid() == pid && AXUIElementPerformAction(_order[0], raise.Value) == 0;
            GC.KeepAlive(snapshot);
            return ok ? PlatformResult.Ok() : PlatformResult.Fail("No se pudo traer la siguiente ventana al frente.");
        }
    }
}
