using System.Text;
using ReN4.Platform.MacOS.Native;

namespace ReN4.Platform.MacOS;

public static class InstalledApplications
{
    private const int IconSize = 256;
    private const long MaxIconFile = 16 * 1024 * 1024;

    private static string[] Roots => ["/Applications", "/System/Applications",
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Applications")];

    public static IReadOnlyList<(string Name, string BundleId)> List(CancellationToken ct) => Scan(Roots, ct);

    /// <summary>The app's icon as PNG, or null when the app is not installed or does not have one that can be read.</summary>
    public static byte[]? Icon(string bundleId, CancellationToken ct) => Icon([.. Roots, "/System/Library/CoreServices"], bundleId, ct);

    internal static byte[]? Icon(IEnumerable<string> roots, string bundleId, CancellationToken ct)
    {
        foreach (var root in roots)
        {
            foreach (var path in Bundles(root, 0, ct))
            {
                if (Info(path) is not { } info || !string.Equals(info.BundleId, bundleId, StringComparison.OrdinalIgnoreCase)) continue;
                return info.IconFile is { Length: > 0 } icon ? ReadIcon(path, icon) : null;
            }
        }

        return null;
    }

    private static byte[]? ReadIcon(string bundle, string icon)
    {
        // The name comes from the app: it has to stay a file of its own Resources folder.
        if (icon != Path.GetFileName(icon)) return null;
        if (!icon.EndsWith(".icns", StringComparison.OrdinalIgnoreCase)) icon += ".icns";
        try
        {
            var file = new FileInfo(Path.Combine(bundle, "Contents", "Resources", icon));
            return file is { Exists: true, Length: <= MaxIconFile } ? IcnsFile.Png(File.ReadAllBytes(file.FullName), IconSize) : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    // Never enter bundles (helpers and plug-ins), follow directory links or walk the whole home folder.
    internal static IReadOnlyList<(string Name, string BundleId)> Scan(IEnumerable<string> roots, CancellationToken ct)
    {
        var apps = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var path in roots.SelectMany(root => Bundles(root, 0, ct)))
        {
            if (Info(path) is { } app) apps.TryAdd(app.BundleId, app.Name);
        }

        return apps.OrderBy(p => p.Value, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(p => p.Key, StringComparer.OrdinalIgnoreCase).Select(p => (p.Value, p.Key)).ToList();
    }

    private static IEnumerable<string> Bundles(string parent, int depth, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        string[] folders;
        try
        {
            folders = Directory.GetDirectories(parent, "*", new EnumerationOptions
            {
                IgnoreInaccessible = true,
                AttributesToSkip = FileAttributes.Hidden | FileAttributes.ReparsePoint,
            });
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // An optional folder can be absent or disappear during enumeration.
            yield break;
        }

        foreach (var path in folders)
        {
            ct.ThrowIfCancellationRequested();
            if (path.EndsWith(".app", StringComparison.OrdinalIgnoreCase)) yield return path;
            else if (depth < 3)
            {
                foreach (var inner in Bundles(path, depth + 1, ct)) yield return inner;
            }
        }
    }

    private static unsafe (string Name, string BundleId, string? IconFile)? Info(string path)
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
            return (string.IsNullOrEmpty(name) ? Path.GetFileNameWithoutExtension(path) : name, id, Field("CFBundleIconFile"));
        }
        finally
        {
            if (info != 0) CoreFoundation.CFRelease(info);
            CoreFoundation.CFRelease(url);
        }
    }
}
