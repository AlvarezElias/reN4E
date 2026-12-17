using System.Text;
using ReN4.Platform.MacOS.Native;

namespace ReN4.Platform.MacOS;

public static class InstalledApplications
{
    public static IReadOnlyList<(string Name, string BundleId)> List(CancellationToken ct) =>
        Scan(["/Applications", "/System/Applications",
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Applications")], ct);

    // Never enter bundles (helpers and plug-ins), follow directory links or walk the whole home folder.
    internal static IReadOnlyList<(string Name, string BundleId)> Scan(IEnumerable<string> roots, CancellationToken ct)
    {
        var apps = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var options = new EnumerationOptions
        {
            IgnoreInaccessible = true,
            AttributesToSkip = FileAttributes.Hidden | FileAttributes.ReparsePoint
        };

        void Visit(string parent, int depth)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                foreach (var path in Directory.EnumerateDirectories(parent, "*", options))
                {
                    ct.ThrowIfCancellationRequested();
                    if (path.EndsWith(".app", StringComparison.OrdinalIgnoreCase))
                    {
                        if (Read(path) is { } app) apps.TryAdd(app.BundleId, app.Name);
                    }
                    else if (depth < 3) Visit(path, depth + 1);
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // An optional folder can be absent or disappear during enumeration.
            }
        }

        foreach (var root in roots) Visit(root, 0);
        return apps.OrderBy(p => p.Value, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(p => p.Key, StringComparer.OrdinalIgnoreCase).Select(p => (p.Value, p.Key)).ToList();
    }

    private static unsafe (string Name, string BundleId)? Read(string path)
    {
        var bytes = Encoding.UTF8.GetBytes(path);
        nint url;
        fixed (byte* p = bytes) url = CoreFoundation.CFURLCreateFromFileSystemRepresentation(0, p, bytes.Length, 1);
        if (url == 0) return null;
        nint info = 0;
        try
        {
            info = CoreFoundation.CFBundleCopyInfoDictionaryForURL(url);
            if (info == 0) return null;
            string? Field(string key) => CoreFoundation.ReadString(CoreFoundation.GetValue(info, key))?.Trim();
            var id = Field("CFBundleIdentifier");
            if (string.IsNullOrEmpty(id) || AppLauncher.BuildAppArguments(id).Arguments is not ["-b", _]) return null;
            var name = Field("CFBundleDisplayName");
            if (string.IsNullOrEmpty(name)) name = Field("CFBundleName");
            return (string.IsNullOrEmpty(name) ? Path.GetFileNameWithoutExtension(path) : name, id);
        }
        finally
        {
            if (info != 0) CoreFoundation.CFRelease(info);
            CoreFoundation.CFRelease(url);
        }
    }
}
