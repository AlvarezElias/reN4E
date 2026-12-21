using System.IO.Compression;
using System.Text;
using System.Text.Json.Nodes;
using ReN4.Core.Json;
using ReN4.Core.Storage;

namespace ReN4.Interchange.Tests;

public sealed class Ren4PackageTests
{
    private static async Task<byte[]> ExportAsync(string root, params string[] ids)
    {
        using var ms = new MemoryStream();
        var result = await Ren4Exporter.ExportAsync(new DiskProfileFileStore(root), ids, ms, "1.2.3");
        Assert.True(result.Success, result.ToText());
        return ms.ToArray();
    }

    private static Task<Ren4ImportResult> ImportAsync(byte[] zip, string root) =>
        Ren4Importer.ImportAsync(new MemoryStream(zip), new DiskProfileFileStore(root));

    private static bool IsEmpty(string root) =>
        !Directory.Exists(root) || Directory.EnumerateFileSystemEntries(root).FirstOrDefault() is null;

    // ---------- export ----------

    [Fact]
    public async Task RoundTrip_ExportThenImport_GivesTheSameProfileAndAssets()
    {
        using var source = new TempDir();
        using var target = new TempDir();
        Samples.WriteProfile(source.Path, "demo");

        var zip = await ExportAsync(source.Path, "demo");
        var result = await ImportAsync(zip, target.Path);

        Assert.True(result.Success, result.ToText());
        var imported = Assert.Single(result.Profiles);
        Assert.False(imported.Renamed);
        Assert.Equal(
            ProfileJson.Serialize(Samples.Load(source.Path, "demo")),
            ProfileJson.Serialize(Samples.Load(target.Path, "demo")));
        Assert.Equal(Samples.Png, File.ReadAllBytes(target.Combine("demo", "assets", "web.png")));
    }

    [Fact]
    public async Task RoundTrip_SeveralProfiles()
    {
        using var source = new TempDir();
        using var target = new TempDir();
        Samples.WriteProfile(source.Path, "uno");
        Samples.WriteProfile(source.Path, "dos");

        var result = await ImportAsync(await ExportAsync(source.Path, "uno", "dos"), target.Path);

        Assert.True(result.Success, result.ToText());
        Assert.Equal(["dos", "uno"], await new DiskProfileFileStore(target.Path).ListProfilesAsync());
    }

    [Fact]
    public async Task Export_WritesManifestAndOnlyProfileFiles()
    {
        using var source = new TempDir();
        Samples.WriteProfile(source.Path, "demo");
        File.WriteAllText(source.Combine("demo", "notas-privadas.txt"), "no debe salir");
        File.WriteAllText(source.Combine("ren4.db"), "no debe salir");

        var zip = await ExportAsync(source.Path, "demo");

        using var archive = new ZipArchive(new MemoryStream(zip));
        Assert.Equal(
            ["manifest.json", "profiles/demo/assets/web.png", "profiles/demo/profile.json"],
            archive.Entries.Select(e => e.FullName).Order().ToArray());
        using var reader = new StreamReader(archive.GetEntry("manifest.json")!.Open());
        var manifest = JsonNode.Parse(reader.ReadToEnd())!;
        Assert.Equal(1, (int)manifest["format"]!);
        Assert.Equal("1.2.3", (string)manifest["appVersion"]!);
        Assert.Equal("demo", (string)manifest["profiles"]![0]!["id"]!);
        Assert.NotNull(manifest["createdAt"]);
    }

    [Fact]
    public async Task Export_ReportsSensitiveActionCount()
    {
        using var source = new TempDir();
        Samples.WriteProfile(source.Path, "demo");

        using var ms = new MemoryStream();
        var result = await Ren4Exporter.ExportAsync(new DiskProfileFileStore(source.Path), ["demo"], ms, "1");

        Assert.Equal(1, result.SensitiveActionCount);
        Assert.Contains(result.Messages, m => m.Code == "export.sensitive");
    }

    [Fact]
    public async Task Export_MissingIcon_WarnsAndContinues()
    {
        using var source = new TempDir();
        Samples.WriteProfile(source.Path, "demo", withIcon: false);

        using var ms = new MemoryStream();
        var result = await Ren4Exporter.ExportAsync(new DiskProfileFileStore(source.Path), ["demo"], ms, "1");

        Assert.True(result.Success);
        Assert.Contains(result.Messages, m => m.Code == "asset.missing");
    }

    [Fact]
    public async Task Export_UnknownProfile_FailsWithoutWritingOutput()
    {
        using var source = new TempDir();
        using var ms = new MemoryStream();

        var result = await Ren4Exporter.ExportAsync(new DiskProfileFileStore(source.Path), ["nada"], ms, "1");

        Assert.False(result.Success);
        Assert.Equal(0, ms.Length);
    }

    [Fact]
    public async Task Export_WithoutProfiles_Fails()
    {
        using var source = new TempDir();
        using var ms = new MemoryStream();

        var result = await Ren4Exporter.ExportAsync(new DiskProfileFileStore(source.Path), [], ms, "1");

        Assert.False(result.Success);
    }

    // ---------- import: conflicts and reports ----------

    [Fact]
    public async Task Import_ExistingId_IsRenamedWithSuffix()
    {
        using var source = new TempDir();
        using var target = new TempDir();
        Samples.WriteProfile(source.Path, "demo");
        Samples.WriteProfile(target.Path, "demo");
        var zip = await ExportAsync(source.Path, "demo");

        var first = await ImportAsync(zip, target.Path);
        var second = await ImportAsync(zip, target.Path);

        Assert.Equal("demo-2", Assert.Single(first.Profiles).Id);
        Assert.True(first.Profiles[0].Renamed);
        Assert.Equal("demo-3", Assert.Single(second.Profiles).Id);
        Assert.Contains(first.Messages, m => m.Code == "import.renamed");
        Assert.Equal("demo-2", Samples.Load(target.Path, "demo-2").Id);
    }

    [Fact]
    public async Task Import_RenamedProfile_UpdatesSwitchesBetweenImportedProfiles()
    {
        using var source = new TempDir();
        using var target = new TempDir();
        var link = """, "1,3": { "onPress": { "type": "profile.switch", "profile": "otro" } }""";
        Samples.WriteProfile(source.Path, "demo", Samples.ProfileText("demo", extraAction: link));
        Samples.WriteProfile(source.Path, "otro");
        Samples.WriteProfile(target.Path, "otro");

        var result = await ImportAsync(await ExportAsync(source.Path, "demo", "otro"), target.Path);

        Assert.True(result.Success, result.ToText());
        var action = Samples.Load(target.Path, "demo").Pages[0].Keys!["1,3"].OnPress;
        Assert.Equal("otro-2", ((ReN4.Core.Actions.ProfileSwitchAction)action!).Profile);
    }

    [Fact]
    public async Task Import_SensitiveActions_AreReportedAsUnapproved()
    {
        using var source = new TempDir();
        using var target = new TempDir();
        Samples.WriteProfile(source.Path, "demo");

        var result = await ImportAsync(await ExportAsync(source.Path, "demo"), target.Path);

        Assert.Equal(1, result.SensitiveActionCount);
        Assert.Contains(result.Messages, m => m.Code == "import.sensitive" && m.Text.Contains("sin aprobar"));
        Assert.DoesNotContain(Directory.EnumerateFiles(target.Path, "*", SearchOption.AllDirectories),
            f => f.Contains("approval", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Import_SwitchToMissingProfile_IsOnlyAWarning()
    {
        using var source = new TempDir();
        using var target = new TempDir();
        var link = """, "1,3": { "onPress": { "type": "profile.switch", "profile": "no-existe" } }""";
        Samples.WriteProfile(source.Path, "demo", Samples.ProfileText("demo", extraAction: link));

        var result = await ImportAsync(await ExportAsync(source.Path, "demo"), target.Path);

        Assert.True(result.Success, result.ToText());
        Assert.Contains(result.Messages, m => m.Severity == MessageSeverity.Warning && m.Code == "reference.profile-not-found");
    }

    [Fact]
    public async Task Import_NonSeekableStream_Works()
    {
        using var source = new TempDir();
        using var target = new TempDir();
        Samples.WriteProfile(source.Path, "demo");
        var zip = await ExportAsync(source.Path, "demo");

        var result = await Ren4Importer.ImportAsync(new ForwardOnlyStream(zip), new DiskProfileFileStore(target.Path));

        Assert.True(result.Success, result.ToText());
    }

    // ---------- import: format and content errors ----------

    [Fact]
    public async Task Import_UnknownFormat_IsRejected()
    {
        using var target = new TempDir();
        var entries = Samples.ValidEntries();
        entries[0] = ("manifest.json", Samples.Manifest(2, "demo"));

        var result = await ImportAsync(Samples.Zip(entries), target.Path);

        Assert.False(result.Success);
        Assert.Contains(result.Messages, m => m.Code == "manifest.format");
        Assert.True(IsEmpty(target.Path));
    }

    [Fact]
    public async Task Import_MissingManifest_IsRejected()
    {
        using var target = new TempDir();
        var result = await ImportAsync(Samples.Zip(Samples.ValidEntries().Skip(1)), target.Path);

        Assert.False(result.Success);
        Assert.Contains(result.Messages, m => m.Code == "manifest.missing");
    }

    [Fact]
    public async Task Import_NotAZip_IsRejected()
    {
        using var target = new TempDir();
        var result = await ImportAsync("esto no es un zip"u8.ToArray(), target.Path);

        Assert.False(result.Success);
        Assert.Contains(result.Messages, m => m.Code == "zip.invalid");
    }

    [Fact]
    public async Task Import_InvalidProfile_WritesNothing_EvenForValidOnes()
    {
        using var target = new TempDir();
        var entries = new List<(string, byte[])>
        {
            ("manifest.json", Samples.Manifest(1, "bueno", "malo")),
            ("profiles/bueno/profile.json", Encoding.UTF8.GetBytes(Samples.ProfileText("bueno"))),
            ("profiles/bueno/assets/web.png", Samples.Png),
            ("profiles/malo/profile.json", Encoding.UTF8.GetBytes(Samples.ProfileText("malo", extraAction: """, "9,9": { "onPress": { "type": "app.open", "bundleId": "x" } }"""))),
            ("profiles/malo/assets/web.png", Samples.Png),
        };

        var result = await ImportAsync(Samples.Zip(entries), target.Path);

        Assert.False(result.Success);
        Assert.Contains(result.Messages, m => m.Code == "key.out-of-range");
        Assert.True(IsEmpty(target.Path));
    }

    [Fact]
    public async Task Import_MissingIconInPackage_IsRejected()
    {
        using var target = new TempDir();
        var result = await ImportAsync(Samples.Zip(Samples.ValidEntries().Take(2)), target.Path);

        Assert.False(result.Success);
        Assert.Contains(result.Messages, m => m.Code == "asset.missing");
        Assert.True(IsEmpty(target.Path));
    }

    [Fact]
    public async Task Import_IdDifferentFromFolder_IsRejected()
    {
        using var target = new TempDir();
        var entries = Samples.ValidEntries();
        entries[1] = ("profiles/demo/profile.json", Encoding.UTF8.GetBytes(Samples.ProfileText("otro")));

        var result = await ImportAsync(Samples.Zip(entries), target.Path);

        Assert.False(result.Success);
        Assert.Contains(result.Messages, m => m.Code == "id.mismatch");
    }

    [Fact]
    public async Task Import_FolderNotListedInManifest_IsRejected()
    {
        using var target = new TempDir();
        var entries = Samples.ValidEntries();
        entries.Add(("profiles/extra/profile.json", Encoding.UTF8.GetBytes(Samples.ProfileText("extra"))));

        var result = await ImportAsync(Samples.Zip(entries), target.Path);

        Assert.False(result.Success);
        Assert.True(IsEmpty(target.Path));
    }

    [Fact]
    public async Task Import_ListedProfileWithoutFolder_IsRejected()
    {
        using var target = new TempDir();
        var entries = new List<(string, byte[])> { ("manifest.json", Samples.Manifest(1, "fantasma")) };

        var result = await ImportAsync(Samples.Zip(entries), target.Path);

        Assert.False(result.Success);
    }

    [Fact]
    public async Task Import_FileOutsideProfiles_IsRejected()
    {
        using var target = new TempDir();
        var entries = Samples.ValidEntries();
        entries.Add(("extra.txt", [1]));

        var result = await ImportAsync(Samples.Zip(entries), target.Path);

        Assert.False(result.Success);
        Assert.Contains(result.Messages, m => m.Code == "zip.unexpected");
    }

    [Fact]
    public async Task Import_WriteFailureWhileCopyingAssets_LeavesNoVisibleProfile()
    {
        using var source = new TempDir();
        using var target = new TempDir();
        Samples.WriteProfile(source.Path, "uno");
        Samples.WriteProfile(source.Path, "dos");
        var zip = await ExportAsync(source.Path, "uno", "dos");
        var store = new FailingStore(new DiskProfileFileStore(target.Path), (id, path) => id == "dos" && path.StartsWith("assets/"));

        var result = await Ren4Importer.ImportAsync(new MemoryStream(zip), store);

        Assert.False(result.Success);
        Assert.Empty(await store.ListProfilesAsync());
    }

    // ---------- import: malicious ZIPs ----------

    private static async Task AssertRejectedAsync(byte[] zip, string code)
    {
        using var target = new TempDir();
        var result = await ImportAsync(zip, target.Path);

        Assert.False(result.Success);
        Assert.Contains(result.Messages, m => m.Code == code);
        Assert.True(IsEmpty(target.Path), "No debe escribirse nada.");
    }

    [Fact]
    public Task Zip_TooManyEntries_IsRejected()
    {
        var entries = Enumerable.Range(0, ZipGuard.MaxEntries + 1)
            .Select(i => ($"profiles/demo/assets/f{i}.png", Array.Empty<byte>()));
        return AssertRejectedAsync(Samples.Zip(entries), "zip.too-many-entries");
    }

    [Theory]
    [InlineData("../fuera.txt")]
    [InlineData("profiles/demo/../../fuera.txt")]
    [InlineData("profiles/demo/assets/../../../fuera.txt")]
    public Task Zip_ParentTraversal_IsRejected(string name) =>
        AssertRejectedAsync(Samples.Zip([("manifest.json", Samples.Manifest(1, "demo")), (name, [1])]), "zip.bad-name");

    [Theory]
    [InlineData("/etc/passwd")]
    [InlineData("C:/Windows/x.txt")]
    public Task Zip_AbsolutePath_IsRejected(string name) =>
        AssertRejectedAsync(Samples.Zip([("manifest.json", Samples.Manifest(1, "demo")), (name, [1])]), "zip.bad-name");

    [Fact]
    public Task Zip_Backslash_IsRejected() =>
        AssertRejectedAsync(Samples.Zip([("manifest.json", Samples.Manifest(1, "demo")), ("profiles\\demo\\profile.json", [1])]), "zip.bad-name");

    [Fact]
    public Task Zip_ControlCharacters_AreRejected() =>
        AssertRejectedAsync(Samples.Zip([("manifest.json", Samples.Manifest(1, "demo")), ("profiles/demo/a\u0007b.png", [1])]), "zip.bad-name");

    [Fact]
    public Task Zip_Symlink_IsRejected()
    {
        var zip = Samples.Zip(Samples.ValidEntries(), entry =>
        {
            if (entry.FullName.EndsWith("web.png")) entry.ExternalAttributes = (0xA000 | 0x1FF) << 16;
        });
        return AssertRejectedAsync(zip, "zip.symlink");
    }

    [Fact]
    public async Task Zip_RegularUnixFile_IsNotMistakenForSymlink()
    {
        var zip = Samples.Zip(Samples.ValidEntries(), entry => entry.ExternalAttributes = (0x8000 | 0x1A4) << 16);
        using var target = new TempDir();

        var result = await ImportAsync(zip, target.Path);

        Assert.True(result.Success, result.ToText());
    }

    [Fact]
    public Task Zip_DuplicateNamesIgnoringCase_AreRejected()
    {
        var entries = Samples.ValidEntries();
        entries.Add(("profiles/demo/assets/WEB.png", Samples.Png));
        return AssertRejectedAsync(Samples.Zip(entries), "zip.duplicate");
    }

    [Fact]
    public Task Zip_EntryOverPerFileLimit_IsRejected()
    {
        var zip = Samples.Zip(Samples.ValidEntries(), level: CompressionLevel.NoCompression);
        var size = (uint)(ZipGuard.MaxEntryBytes + 1);
        Samples.PatchCentralDirectory(zip, name => name.EndsWith("web.png") ? (size, size) : null);
        return AssertRejectedAsync(zip, "zip.entry-too-big");
    }

    [Fact]
    public Task Zip_TotalOverLimit_IsRejected()
    {
        // Eight entries of 31 MB each, with matching compressed size so the ratio stays at 1.
        var entries = new List<(string, byte[])> { ("manifest.json", Samples.Manifest(1, "demo")) };
        entries.AddRange(Enumerable.Range(0, 8).Select(i => ($"profiles/demo/assets/f{i}.bin", new byte[] { 1 })));
        var zip = Samples.Zip(entries, level: CompressionLevel.NoCompression);
        const uint size = 31 * 1024 * 1024;
        Samples.PatchCentralDirectory(zip, name => name.EndsWith(".bin") ? (size, size) : null);
        return AssertRejectedAsync(zip, "zip.too-big");
    }

    [Fact]
    public Task Zip_CompressionRatioOver100_IsRejected()
    {
        var zip = Samples.Zip(Samples.ValidEntries(), level: CompressionLevel.NoCompression);
        Samples.PatchCentralDirectory(zip, name => name.EndsWith("web.png") ? (8u, 8u * 101) : null);
        return AssertRejectedAsync(zip, "zip.ratio");
    }

    [Fact]
    public async Task Zip_HighlyCompressibleButUnderRatio_IsAccepted()
    {
        using var target = new TempDir();
        var entries = Samples.ValidEntries();
        entries[2] = (entries[2].Item1, Enumerable.Range(0, 20_000).SelectMany(i => BitConverter.GetBytes(i * 7919)).ToArray());

        var result = await ImportAsync(Samples.Zip(entries), target.Path);

        Assert.True(result.Success, result.ToText());
    }

    [Fact]
    public void ZipGuard_NameProblem_FlagsEmptySegmentsAndAcceptsDirectories()
    {
        Assert.NotNull(ZipGuard.NameProblem("profiles//demo/x"));
        Assert.NotNull(ZipGuard.NameProblem("profiles/./demo"));
        Assert.Null(ZipGuard.NameProblem("profiles/demo/"));
        Assert.Null(ZipGuard.NameProblem("profiles/demo/assets/ícono.png"));
    }

    private sealed class ForwardOnlyStream(byte[] data) : Stream
    {
        private readonly MemoryStream _inner = new(data);
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => _inner.Read(buffer, offset, count);
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    [Fact]
    public void Package_includes_state_assets_and_rewrites_hidden_actions()
    {
        var profile = ProfileJson.Deserialize("""
            {"id":"demo","name":"Demo","knobs":{"1":{"states":[{},{"icon":{"file":"assets/a.gif"}}]}},
             "pages":[{"id":"a","keys":{"1,1":{"states":[{},{"icon":{"file":"assets/b.png"},
               "onPress":{"type":"hotkey","keys":"cmd+k"}}]}}}]}
            """)!;
        Assert.Equal(["assets/a.gif", "assets/b.png"], ProfileActions.IconFiles(profile));
        Assert.Equal(1, ProfileActions.CountSensitive(profile));
        var changed = ProfileActions.Rewrite(profile, (_, _) => new ReN4.Core.Actions.MediaAction { Command = "next" });
        Assert.Equal(0, ProfileActions.CountSensitive(changed));
        Assert.Equal("/pages/0/keys/1,1/states/1/onPress", Assert.Single(ProfileActions.Enumerate(changed)).Path);
    }
}
