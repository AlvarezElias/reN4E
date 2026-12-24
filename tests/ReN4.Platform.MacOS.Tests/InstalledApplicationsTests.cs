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

    [Theory]
    [InlineData("AppIcon", true)]
    [InlineData("AppIcon.icns", true)]
    [InlineData("Missing", false)]
    [InlineData("../Outside", false)]
    public void Icon_reads_the_file_the_app_names(string name, bool found)
    {
        if (!OperatingSystem.IsMacOS()) return;
        using var root = new TempDirectory();
        var contents = Path.Combine(root.Path, "Example.app", "Contents");
        Directory.CreateDirectory(Path.Combine(contents, "Resources"));
        File.WriteAllText(Path.Combine(contents, "Info.plist"), $"""
            <?xml version="1.0" encoding="UTF-8"?>
            <plist version="1.0"><dict>
            <key>CFBundleIdentifier</key><string>org.example.icon</string>
            <key>CFBundlePackageType</key><string>APPL</string>
            <key>CFBundleIconFile</key><string>{name}</string>
            </dict></plist>
            """);
        var file = Icns(Png(128), Png(256), Png(1024));
        File.WriteAllBytes(Path.Combine(contents, "Resources", "AppIcon.icns"), file);
        File.WriteAllBytes(Path.Combine(contents, "Outside.icns"), file);

        Assert.Equal(found ? Png(256) : null, InstalledApplications.Icon([root.Path], "org.example.icon", default));
        Assert.Null(InstalledApplications.Icon([root.Path], "org.example.other", default));
    }

    [Fact]
    public void Icns_picks_the_closest_size_and_survives_broken_files()
    {
        Assert.Equal(Png(128), IcnsFile.Png(Icns(Png(32), Png(128)), 256));
        Assert.Equal(Png(512), IcnsFile.Png(Icns(Png(1024), Png(512), Png(64)), 256));
        Assert.Null(IcnsFile.Png(Icns([1, 2, 3]), 256));
        Assert.Null(IcnsFile.Png([], 256));
        var whole = Icns(Png(256));
        Assert.Null(IcnsFile.Png(whole.AsSpan(0, whole.Length - 1), 256));
        Assert.Null(IcnsFile.Png([.. "icns"u8, 0, 0, 0, 16, .. "ic08"u8, 0, 0, 0, 0], 256));
    }

    /// <summary>Only the header matters here: signature, IHDR and the width.</summary>
    private static byte[] Png(int width) =>
        [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13, .. "IHDR"u8, 0, 0, (byte)(width >> 8), (byte)width, 0, 0, (byte)(width >> 8), (byte)width];

    private static byte[] Icns(params byte[][] pictures)
    {
        var body = pictures.SelectMany(p => (byte[])[.. "ic08"u8, 0, 0, 0, (byte)(p.Length + 8), .. p]).ToArray();
        return [.. "icns"u8, 0, 0, 0, (byte)(body.Length + 8), .. body];
    }
}
