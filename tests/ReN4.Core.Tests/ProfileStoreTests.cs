using ReN4.Core.Json;
using ReN4.Core.Model;
using ReN4.Core.Storage;
using ReN4.Core.Validation;

namespace ReN4.Core.Tests;

public sealed class ProfileStoreTests : IDisposable
{
    private readonly TempFolder _folder = new();
    private readonly DiskProfileFileStore _disk;
    private readonly ProfileStore _store;

    public ProfileStoreTests()
    {
        _disk = new DiskProfileFileStore(_folder.Path);
        _store = new ProfileStore(_disk);
    }

    public void Dispose() => _folder.Dispose();

    private string ProfilePath(string id) => Path.Combine(_folder.Path, id, "profile.json");

    private void WriteRaw(string id, string content)
    {
        Directory.CreateDirectory(Path.Combine(_folder.Path, id));
        File.WriteAllText(ProfilePath(id), content);
    }

    private static string Json(string id = "demo", string name = "Demo") =>
        TestSupport.ProfileJson().Replace("\"id\": \"demo\"", $"\"id\": \"{id}\"").Replace("\"Demo\"", $"\"{name}\"");

    [Fact]
    public async Task Missing_profile_is_not_found()
    {
        var result = await _store.LoadAsync("nada");
        Assert.Equal(LoadStatus.NotFound, result.Status);
        Assert.False(result.IsUsable);
        Assert.Equal(IssueCodes.FileNotFound, Assert.Single(result.Issues).Code);
    }

    [Fact]
    public async Task Loads_profile_with_revision_equal_to_sha256_of_file()
    {
        WriteRaw("demo", Json());

        var result = await _store.LoadAsync("demo");

        Assert.Equal(LoadStatus.Loaded, result.Status);
        Assert.Equal("Demo", result.Profile!.Name);
        var expected = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(ProfilePath("demo"))));
        Assert.Equal(expected, result.Revision);
    }

    [Fact]
    public async Task Id_must_match_folder_name()
    {
        WriteRaw("carpeta", Json("otro"));
        var result = await _store.LoadAsync("carpeta");
        Assert.Equal(LoadStatus.Failed, result.Status);
        Assert.Contains(result.Issues, i => i.Code == IssueCodes.IdMismatch);
    }

    [Fact]
    public async Task Saves_new_profile_and_load_returns_same_content()
    {
        var profile = TestSupport.Parse(Json());

        var saved = await _store.SaveAsync(profile, expectedRevision: null);

        Assert.Equal(SaveStatus.Saved, saved.Status);
        var loaded = await _store.LoadAsync("demo");
        Assert.Equal(saved.Revision, loaded.Revision);
        Assert.True(TestSupport.SameJson(Json(), ProfileJson.Serialize(loaded.Profile!)));
        Assert.EndsWith("\n", File.ReadAllText(ProfilePath("demo")));
    }

    [Fact]
    public async Task Save_leaves_no_temporary_files()
    {
        await _store.SaveAsync(TestSupport.Parse(Json()), null);
        Assert.Equal(["profile.json"], Directory.GetFiles(Path.Combine(_folder.Path, "demo")).Select(Path.GetFileName));
    }

    [Fact]
    public async Task Save_with_stale_revision_is_a_conflict_and_does_not_write()
    {
        WriteRaw("demo", Json());
        var opened = await _store.LoadAsync("demo");

        // Someone else edits the file by hand after the editor opened it.
        WriteRaw("demo", Json(name: "Cambiado a mano"));
        var before = File.ReadAllBytes(ProfilePath("demo"));

        var result = await _store.SaveAsync(opened.Profile! with { Name = "Desde el editor" }, opened.Revision);

        Assert.Equal(SaveStatus.Conflict, result.Status);
        Assert.Equal(IssueCodes.SaveConflict, Assert.Single(result.Issues).Code);
        Assert.Equal(before, File.ReadAllBytes(ProfilePath("demo")));
        Assert.Equal(ProfileStore.ComputeRevision(before), result.Revision);
    }

    [Fact]
    public async Task Save_with_current_revision_succeeds_and_returns_new_revision()
    {
        WriteRaw("demo", Json());
        var opened = await _store.LoadAsync("demo");

        var result = await _store.SaveAsync(opened.Profile! with { Name = "Nuevo" }, opened.Revision);

        Assert.Equal(SaveStatus.Saved, result.Status);
        Assert.NotEqual(opened.Revision, result.Revision);
        Assert.Equal("Nuevo", (await _store.LoadAsync("demo")).Profile!.Name);
    }

    [Fact]
    public async Task Creating_over_an_existing_file_without_revision_is_a_conflict()
    {
        WriteRaw("demo", Json());
        var result = await _store.SaveAsync(TestSupport.Parse(Json()), null);
        Assert.Equal(SaveStatus.Conflict, result.Status);
    }

    [Fact]
    public async Task Invalid_profile_is_not_saved()
    {
        var bad = TestSupport.Parse(TestSupport.ProfileJson("""  "keys": { "9,9": {} } """));

        var result = await _store.SaveAsync(bad, null);

        Assert.Equal(SaveStatus.Invalid, result.Status);
        Assert.Contains(result.Issues, i => i.Code == IssueCodes.KeyOutOfRange);
        Assert.False(File.Exists(ProfilePath("demo")));
    }

    [Fact]
    public async Task Broken_edit_keeps_last_valid_version_and_reports_why()
    {
        WriteRaw("demo", Json(name: "Bueno"));
        var good = await _store.LoadAsync("demo");

        WriteRaw("demo", Json(name: "Roto").Replace("\"p1\"", "\"p1\", \"keys\": { \"7,7\": {} }"));
        var result = await _store.LoadAsync("demo");

        Assert.Equal(LoadStatus.UsingLastValid, result.Status);
        Assert.Equal("Bueno", result.Profile!.Name);
        Assert.NotEqual(good.Revision, result.Revision);
        Assert.Contains(result.Issues, i => i.Code == IssueCodes.KeyOutOfRange);
    }

    [Fact]
    public async Task Syntax_error_keeps_last_valid_version()
    {
        WriteRaw("demo", Json());
        await _store.LoadAsync("demo");
        WriteRaw("demo", "{ esto no es json");

        var result = await _store.LoadAsync("demo");

        Assert.Equal(LoadStatus.UsingLastValid, result.Status);
        Assert.Equal(IssueCodes.JsonInvalid, Assert.Single(result.Issues).Code);
    }

    [Fact]
    public async Task Broken_file_without_previous_version_fails()
    {
        WriteRaw("demo", "[]");
        var result = await _store.LoadAsync("demo");
        Assert.Equal(LoadStatus.Failed, result.Status);
        Assert.Null(result.Profile);
    }

    [Fact]
    public async Task Recovers_when_file_is_fixed()
    {
        WriteRaw("demo", Json());
        await _store.LoadAsync("demo");
        WriteRaw("demo", "{");
        await _store.LoadAsync("demo");
        WriteRaw("demo", Json(name: "Arreglado"));

        var result = await _store.LoadAsync("demo");

        Assert.Equal(LoadStatus.Loaded, result.Status);
        Assert.Equal("Arreglado", result.Profile!.Name);
    }

    [Fact]
    public async Task Newer_schema_version_is_rejected_without_modifying_the_file()
    {
        var content = Json().Replace("\"schemaVersion\": 1", "\"schemaVersion\": 99");
        WriteRaw("demo", content);
        var before = File.ReadAllBytes(ProfilePath("demo"));

        var result = await _store.LoadAsync("demo");

        Assert.Equal(LoadStatus.Failed, result.Status);
        Assert.Equal(IssueCodes.SchemaTooNew, Assert.Single(result.Issues).Code);
        Assert.Equal(before, File.ReadAllBytes(ProfilePath("demo")));
    }

    [Fact]
    public async Task Missing_icon_file_is_checked_by_the_loader()
    {
        var json = TestSupport.ProfileJson("""  "keys": { "1,1": { "icon": { "file": "assets/a.png" } } } """);
        WriteRaw("demo", json);
        Assert.Contains((await _store.LoadAsync("demo")).Issues, i => i.Code == IssueCodes.AssetMissing);

        Directory.CreateDirectory(Path.Combine(_folder.Path, "demo", "assets"));
        File.WriteAllBytes(Path.Combine(_folder.Path, "demo", "assets", "a.png"), [1]);
        var fixedResult = await _store.LoadAsync("demo");
        Assert.Equal(LoadStatus.Loaded, fixedResult.Status);
        Assert.Empty(fixedResult.Issues);
    }

    [Fact]
    public async Task Profile_switch_is_checked_against_existing_profiles()
    {
        var json = TestSupport.ProfileJson("""  "keys": { "1,1": { "onPress": { "type": "profile.switch", "profile": "otro" } } } """);
        WriteRaw("demo", json);
        Assert.Contains((await _store.LoadAsync("demo")).Issues, i => i.Code == IssueCodes.ProfileNotFound);

        WriteRaw("otro", Json("otro"));
        Assert.Equal(LoadStatus.Loaded, (await _store.LoadAsync("demo")).Status);
    }

    [Fact]
    public async Task Disk_store_lists_profiles_and_rejects_path_escapes()
    {
        WriteRaw("b", Json("b"));
        WriteRaw("a", Json("a"));
        Directory.CreateDirectory(Path.Combine(_folder.Path, "vacia"));

        Assert.Equal(["a", "b"], await _disk.ListProfilesAsync());
        await Assert.ThrowsAsync<ArgumentException>(() => _disk.ReadAsync("a", "../b/profile.json"));
        await Assert.ThrowsAsync<ArgumentException>(() => _disk.ReadAsync("a", "/etc/passwd"));
        await Assert.ThrowsAsync<ArgumentException>(() => _disk.ReadAsync("../a", "profile.json"));
    }
}
