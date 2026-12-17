namespace ReN4.Platform.MacOS.Tests;

public class InstalledApplicationsTests
{
    [Fact]
    public void Scan_reads_only_apps_not_helpers_and_skips_duplicates()
    {
        if (!OperatingSystem.IsMacOS()) return;
        using var root = new TempDirectory();
        void Add(string folder, string id, string? display = null)
        {
            var dir = Directory.CreateDirectory(Path.Combine(root.Path, folder, "Contents"));
            File.WriteAllText(Path.Combine(dir.FullName, "Info.plist"), $$"""
                <?xml version="1.0" encoding="UTF-8"?>
                <plist version="1.0"><dict>
                <key>CFBundleIdentifier</key><string>{{id}}</string>
                <key>CFBundlePackageType</key><string>APPL</string>
                <key>CFBundleDisplayName</key><string>{{display}}</string>
                </dict></plist>
                """);
        }
        Add("Utilities/B.app", "org.example.b", "Beta");
        Add("Utilities/B.app/Contents/Helpers/Nested.app", "org.example.nested");
        Add("Alpha.app", "org.example.a");
        Add("Other/Alpha.app", "org.example.a");
        Add("Bad.app", "--invalid");
        Add("Skip.bundle", "org.example.ignore");
        var apps = InstalledApplications.Scan([Path.Combine(root.Path, "missing"), root.Path], default);
        Assert.Equal([("Alpha", "org.example.a"), ("Beta", "org.example.b")], apps);
    }

    [Fact]
    public void Cancellation_stops_the_scan()
    {
        using var temp = new TempDirectory();
        Assert.Throws<OperationCanceledException>(() =>
            InstalledApplications.Scan([temp.Path], new CancellationToken(true)));
    }
}
