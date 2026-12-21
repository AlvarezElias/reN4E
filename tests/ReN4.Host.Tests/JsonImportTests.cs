using System.Net;
using System.Text.Json;
using ReN4.Storage;

namespace ReN4.Host.Tests;

public class JsonImportTests
{
    private const string Endpoint = "/api/import/json";
    private const string Profile = """
        {"schemaVersion":1,"id":"demo","name":"Demo",
         "knobs":{"1":{"onRotateRight":{"type":"screen.brightness","step":6}}},
         "strip":{"zones":{"2":{"onTap":{"type":"audio.mute","mode":"toggle","feedback":"system"}}}},
         "pages":[{"id":"p1","keys":{"1,1":{"onPress":{"type":"terminal.run","command":"echo ejemplo"}}}}]}
        """;

    private static async Task<JsonElement> Import(ApiClient client, string text, bool replace = false, bool dryRun = false)
    {
        using var response = await client.PostJsonAsync(Endpoint, JsonSerializer.Serialize(new { text, replace, dryRun }));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await ApiClient.ReadAsync(response);
    }

    [Fact]
    public async Task Guide_example_imports_and_catalog_includes_system_controls()
    {
        using var home = new CliHome();
        var guide = await home.RunAsync("guide");
        Assert.Equal(0, guide.Exit);
        Assert.Equal(Core.Assistant.AssistantGuide.Build(), guide.Out);
        var actions = await home.RunAsync("actions", "--json");
        Assert.Equal(0, actions.Exit);
        var catalog = JsonElement.Parse(actions.Out).EnumerateArray().ToDictionary(a => a.GetProperty("type").GetString()!);
        Assert.Contains("screen.brightness", catalog.Keys);
        Assert.Contains("feedback", catalog["audio.volume"].ToString());
        Assert.Contains("feedback", catalog["audio.mute"].ToString());
        await using var host = await TestHost.StartAsync();
        var result = await Import(await host.LoginAsync(), Core.Assistant.AssistantGuide.FullExample);
        Assert.True(result.GetProperty("success").GetBoolean(), result.ToString());
        Assert.True(File.Exists(Path.Combine(host.ProfilesDirectory, "reuniones", "profile.json")));
        Assert.Empty(host.Db.Approvals.List("owner"));
    }

    [Fact]
    public async Task Forward_references_can_target_a_second_profile_in_the_same_answer()
    {
        await using var host = await TestHost.StartAsync();
        var second = Profile.Replace("demo", "otro");
        var first = Profile.Replace(""" "type":"terminal.run","command":"echo ejemplo" """.Trim(), """ "type":"profile.switch","profile":"otro" """.Trim());
        var result = await Import(await host.LoginAsync(), $"[{first},{second}]");
        Assert.True(result.GetProperty("success").GetBoolean(), result.ToString());
        Assert.Equal(2, result.GetProperty("profiles").GetArrayLength());
    }

    [Fact]
    public async Task Preview_counts_common_controls_and_never_writes()
    {
        await using var host = await TestHost.StartAsync(fakeRuntime: true);
        var client = await host.LoginAsync();
        var result = await Import(client, "Respuesta\n```json\n" + Profile + "\n```", dryRun: true);
        Assert.True(result.GetProperty("success").GetBoolean(), result.ToString());
        var preview = Assert.Single(result.GetProperty("profiles").EnumerateArray());
        foreach (var name in new[] { "keys", "knobs", "zones" }) Assert.Equal(1, preview.GetProperty(name).GetInt32());
        Assert.False(preview.GetProperty("exists").GetBoolean());
        Assert.Equal("demo", preview.GetProperty("profile").GetProperty("id").GetString());
        Assert.Single(preview.GetProperty("pending").EnumerateArray());
        Assert.False(Directory.Exists(Path.Combine(host.ProfilesDirectory, "demo")));
        Assert.Empty(host.Runtime!.Calls);
        Assert.Empty(host.Db.History.List("owner", "demo"));
    }

    [Fact]
    public async Task Import_then_rename_in_editor_does_not_approve_the_imported_command()
    {
        await using var host = await TestHost.StartAsync(fakeRuntime: true);
        var client = await host.LoginAsync();
        var result = await Import(client, Profile);
        Assert.True(result.GetProperty("success").GetBoolean(), result.ToString());
        Assert.Equal(["reload:demo"], host.Runtime!.Calls);
        Assert.Empty(host.Db.Approvals.List("owner"));
        var loaded = await ApiClient.ReadAsync(await client.GetAsync("/api/profiles/demo"));
        using var saved = await client.PutJsonAsync("/api/profiles/demo?approveEdited=true",
            Profile.Replace("Demo", "Nuevo"), $"\"{loaded.GetProperty("revision").GetString()}\"");
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        Assert.Empty(host.Db.Approvals.List("owner"));
    }

    [Fact]
    public async Task Replacement_requires_consent_backup_and_file_history()
    {
        await using var host = await TestHost.StartAsync(fakeRuntime: true);
        var client = await host.LoginAsync();
        var old = Profiles.Plain();
        host.WriteProfile("demo", old);
        var rejected = await Import(client, Profile);
        Assert.False(rejected.GetProperty("success").GetBoolean());
        Assert.Contains("id.exists", rejected.ToString());
        Assert.True((await Import(client, Profile, true, true)).GetProperty("success").GetBoolean());
        Assert.Empty(host.Db.History.List("owner", "demo"));
        Assert.Empty(host.Runtime!.Calls);
        var saved = await Import(client, Profile, true);
        Assert.True(saved.GetProperty("success").GetBoolean(), saved.ToString());
        Assert.True(File.Exists(Path.Combine(host.Root, saved.GetProperty("backup").GetString()!)));
        var entry = Assert.Single(host.Db.History.List("owner", "demo"));
        Assert.Equal(HistorySource.File, entry.Source);
        Assert.Equal(old, entry.Json);
        Assert.Empty(host.Db.Approvals.List("owner"));
    }

    [Theory]
    [InlineData("null")]
    [InlineData("""{"id":"otro","name":"Otro","pages":[null]}""")]
    [InlineData("""{"id":"otro","name":"Otro","pages":[{"id":"p","keys":{"1,1":null}}]}""")]
    [InlineData("""{"id":"otro","name":"Otro","pages":[]}""")]
    [InlineData(Profile)]
    public async Task Bad_item_stops_entire_batch(string invalid)
    {
        await using var host = await TestHost.StartAsync(fakeRuntime: true);
        var result = await Import(await host.LoginAsync(), $"[{Profile},{invalid}]");
        Assert.False(result.GetProperty("success").GetBoolean());
        Assert.Empty(host.Runtime!.Calls);
        Assert.False(Directory.Exists(Path.Combine(host.ProfilesDirectory, "demo")));
    }

    [Fact]
    public async Task Unknown_action_has_a_path_and_blocks_import()
    {
        await using var host = await TestHost.StartAsync();
        var result = await Import(await host.LoginAsync(), Profile.Replace("terminal.run", "invented.run"));
        Assert.False(result.GetProperty("success").GetBoolean());
        Assert.Contains("/pages/0/keys/1,1/onPress", result.ToString());
    }

    [Fact]
    public async Task Limit_applies_to_utf8_text_and_excludes_envelope()
    {
        await using var host = await TestHost.StartAsync(configure: o => o with { MaxProfileBytes = Profile.Length });
        var client = await host.LoginAsync();
        Assert.True((await Import(client, Profile, dryRun: true)).GetProperty("success").GetBoolean());
        using var response = await client.PostJsonAsync(Endpoint, JsonSerializer.Serialize(new { text = Profile.Replace("Demo", "Demó") }));
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Cli_import_and_validation_with_or_without_running_host(bool running)
    {
        using var home = new CliHome();
        await using var host = running ? await TestHost.StartAsync(fakeRuntime: true, root: home.Root) : null;
        var folder = Directory.CreateDirectory(Path.Combine(home.Root, "input", "demo"));
        var file = Path.Combine(folder.FullName, "profile.json");
        File.WriteAllText(file, Profile);
        var validate = await home.RunAsync("validate", file, "--json");
        Assert.Equal(0, validate.Exit);
        Assert.Empty(JsonElement.Parse(validate.Out).EnumerateArray());
        var preview = await home.RunAsync("import", "json", file, "--dry-run");
        Assert.Equal(0, preview.Exit);
        var target = Path.Combine(home.Root, "users", "owner", "profiles", "demo", "profile.json");
        Assert.False(File.Exists(target));
        var result = await home.RunAsync("import", "json", file);
        Assert.Equal(0, result.Exit);
        Assert.True(File.Exists(target));
        if (host is not null) Assert.Equal(["reload:demo"], host.Runtime!.Calls);
        Assert.NotEqual(0, (await home.RunAsync("import", "json", file)).Exit);
        Assert.Equal(0, (await home.RunAsync("import", "json", file, "--replace")).Exit);
        Assert.Single(Directory.GetFiles(Path.Combine(home.Root, "backups"), "*.ren4"));
        File.WriteAllText(file, Profile.Replace("\"step\":6", "\"step\":500"));
        var invalid = await home.RunAsync("validate", file, "--json");
        Assert.NotEqual(0, invalid.Exit);
        var issue = JsonElement.Parse(invalid.Out)[0];
        foreach (var key in new[] { "path", "code", "severity", "message" }) Assert.True(issue.TryGetProperty(key, out _));
    }
}
