using System.Text.Json.Nodes;
using ReN4.Core.Actions;
using ReN4.Core.Json;
using ReN4.Core.Storage;
using ReN4.Core.Validation;

namespace ReN4.Core.Tests;

public class SchemaAndExamplesTests
{
    private static readonly string ExamplesDir = Path.Combine(TestSupport.RepoRoot, "examples", "profiles");

    [Fact]
    public void Schema_action_types_match_the_code_exactly()
    {
        var schema = JsonNode.Parse(File.ReadAllText(Path.Combine(TestSupport.RepoRoot, "schemas", "profile.v1.json")))!;
        var defs = schema["$defs"]!.AsObject();

        var inSchema = defs
            .Where(d => d.Key.StartsWith("action-", StringComparison.Ordinal))
            .Select(d => d.Value!["properties"]!["type"]!["const"]!.GetValue<string>())
            .Order(StringComparer.Ordinal)
            .ToList();

        Assert.Equal(ActionTypes.Known.Keys.Order(StringComparer.Ordinal), inSchema);

        // The oneOf must reference each of them, or the editor would not offer it.
        var referenced = defs["action"]!["oneOf"]!.AsArray().Select(n => n!["$ref"]!.GetValue<string>()).Order(StringComparer.Ordinal);
        Assert.Equal(ActionTypes.Known.Keys.Select(k => "#/$defs/action-" + k).Order(StringComparer.Ordinal), referenced);
    }

    [Fact]
    public void Schema_is_draft_2020_12_with_spanish_descriptions()
    {
        var schema = JsonNode.Parse(File.ReadAllText(Path.Combine(TestSupport.RepoRoot, "schemas", "profile.v1.json")))!;
        Assert.Equal("https://json-schema.org/draft/2020-12/schema", schema["$schema"]!.GetValue<string>());
        Assert.Contains("Perfil", schema["title"]!.GetValue<string>());
        Assert.Equal(1, schema["properties"]!["schemaVersion"]!["const"]!.GetValue<int>());
    }

    [Theory]
    [InlineData("desarrollo")]
    [InlineData("multimedia")]
    [InlineData("comun")]
    [InlineData("estados")]
    public async Task Examples_load_with_zero_issues(string id)
    {
        var store = new ProfileStore(new DiskProfileFileStore(ExamplesDir));

        var result = await store.LoadAsync(id);

        Assert.Equal(LoadStatus.Loaded, result.Status);
        Assert.Empty(result.Issues);
    }

    [Theory]
    [InlineData("desarrollo")]
    [InlineData("multimedia")]
    [InlineData("comun")]
    [InlineData("estados")]
    public void Examples_round_trip_json_to_model_to_json(string id)
    {
        var original = File.ReadAllText(Path.Combine(ExamplesDir, id, "profile.json"));
        Assert.True(TestSupport.SameJson(original, ProfileJson.Serialize(ProfileJson.Deserialize(original)!)));
    }

    [Fact]
    public void Example_profile_matches_the_plan()
    {
        var profile = TestSupport.Parse(File.ReadAllText(Path.Combine(ExamplesDir, "desarrollo", "profile.json")));
        var tests = (ProcessRunAction)profile.Pages[0].Keys!["1,2"].OnPress!;
        Assert.Equal("${repo}", tests.WorkingDirectory);
        Assert.Equal(300, tests.TimeoutSeconds);
        Assert.False(profile.Pages[0].Keys!["2,1"].OnPress!.IsSensitive);
        Assert.True(tests.IsSensitive);
        Assert.Equal("~/Source/mi-api", profile.Variables!["repo"]);
    }

    [Fact]
    public void Examples_contain_no_personal_data()
    {
        foreach (var file in Directory.EnumerateFiles(ExamplesDir, "profile.json", SearchOption.AllDirectories))
        {
            var text = File.ReadAllText(file);
            Assert.DoesNotContain("/Users/", text);
            Assert.DoesNotContain("@", text);
        }
    }

    [Fact]
    public void States_validate_count_assets_style_and_actions_at_their_own_paths()
    {
        var profile = ProfileJson.Deserialize("""
            {"id":"ok","name":"Demo","knobs":{"1":{"states":[{}]}},
             "pages":[{"id":"a","keys":{"1,1":{"states":[{},{"icon":{"file":"../bad"},
               "style":{"titleSize":999},"onPress":{"type":"media","command":"oops"}}]}}}]}
            """)!;
        var issues = ProfileValidator.Validate(profile);
        Assert.Contains(issues, i => i.Path == "/knobs/1/states" && i.Code == IssueCodes.StatesInvalid);
        foreach (var field in new[] { "icon", "style", "onPress" })
            Assert.Contains(issues, i => i.Path.StartsWith("/pages/0/keys/1,1/states/1/" + field, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("audio.muted", null, 2, true)]
    [InlineData("app.frontmost", "org.example.app", 2, true)]
    [InlineData("app.running", null, 2, false)]
    [InlineData("audio.muted", null, 3, false)]
    [InlineData("audio.muted", null, 0, false)]
    [InlineData("media.playing", "org.example.app", 2, false)]
    [InlineData("media.playing", "com.spotify.client", 2, true)]
    [InlineData("unknown", null, 2, false)]
    public void System_state_source_requires_a_known_source_and_two_states(string type, string? app, int count, bool valid)
    {
        var source = new Model.StateSource { Type = type, BundleId = app };
        var key = new Model.KeySpec { States = count == 0 ? null : new Model.ControlState[count], StateSource = source };
        var page = new Model.Page { Id = "a", Keys = new Dictionary<string, Model.KeySpec> { ["1,1"] = key } };
        var profile = new Model.Profile { Id = "demo", Name = "Demo", Pages = [page] };
        var issues = ProfileValidator.Validate(ProfileJson.Deserialize(ProfileJson.Serialize(profile))!);
        Assert.Equal(valid, !issues.Any(i => i.Code == IssueCodes.StatesInvalid));
    }
}
