using System.Text.Json;
using System.Text.Json.Nodes;
using ReN4.Core.Actions;
using ReN4.Core.Json;
using ReN4.Core.Model;

namespace ReN4.Core.Tests;

public class JsonTests
{
    private static readonly string[] ActionSamples =
    [
        """{ "type": "app.open", "bundleId": "com.apple.Safari" }""",
        """{ "type": "url.open", "url": "https://example.org" }""",
        """{ "type": "file.open", "path": "~/Documentos" }""",
        """{ "type": "process.run", "executable": "/usr/bin/env", "args": ["ls", "-la"], "workingDirectory": "~", "env": { "A": "b" }, "timeoutSeconds": 30, "showResult": true }""",
        """{ "type": "terminal.run", "command": "ls | wc -l", "keepOpen": false }""",
        """{ "type": "hotkey", "keys": "cmd+shift+4" }""",
        """{ "type": "text.type", "text": "hola" }""",
        """{ "type": "media", "command": "playpause" }""",
        """{ "type": "audio.volume", "step": -3 }""",
        """{ "type": "audio.volume", "step": 5, "feedback": "system" }""",
        """{ "type": "audio.mute", "mode": "toggle" }""",
        """{ "type": "audio.mute", "mode": "on", "feedback": "system" }""",
        """{ "type": "device.brightness", "value": 40 }""",
        """{ "type": "screen.brightness", "step": -12 }""",
        """{ "type": "screen.brightness", "value": 40 }""",
        """{ "type": "page.goto", "page": "p1" }""",
        """{ "type": "page.next" }""",
        """{ "type": "page.previous" }""",
        """{ "type": "profile.switch", "profile": "otro" }""",
        """{ "type": "profile.next" }""",
        """{ "type": "profile.previous" }""",
        """{ "type": "sequence", "onError": "continue", "steps": [ { "type": "delay", "milliseconds": 10 }, { "type": "page.next" } ] }""",
        """{ "type": "delay", "milliseconds": 500 }""",
        """{ "type": "shortcut.run", "name": "Mi atajo" }""",
        """{ "type": "applescript", "script": "beep" }""",
    ];

    public static TheoryData<string> AllActions => new(ActionSamples);

    [Theory]
    [MemberData(nameof(AllActions))]
    public void Every_action_type_round_trips(string actionJson)
    {
        var json = TestSupport.ProfileJson($$"""  "keys": { "1,1": { "onPress": {{actionJson}} } } """);
        var profile = TestSupport.Parse(json);

        var action = profile.Pages[0].Keys!["1,1"].OnPress!;
        Assert.IsNotType<UnknownAction>(action);
        Assert.True(TestSupport.SameJson(json, ProfileJson.Serialize(profile)));
    }

    [Fact]
    public void Every_known_action_type_is_covered_by_the_theory()
    {
        var covered = ActionSamples
            .Select(a => JsonNode.Parse(a)!["type"]!.GetValue<string>())
            .ToHashSet();
        Assert.Equal(ActionTypes.Known.Keys.Order(), covered.Order());
    }

    [Fact]
    public void Unknown_action_is_preserved_byte_for_content()
    {
        const string unknown = """{ "type": "obs.scene", "scene": "Juego", "nested": { "n": [1, 2, { "x": null }] }, "flag": true }""";
        var json = TestSupport.ProfileJson($$"""  "keys": { "1,1": { "onPress": {{unknown}} } } """);

        var profile = TestSupport.Parse(json);

        var action = Assert.IsType<UnknownAction>(profile.Pages[0].Keys!["1,1"].OnPress);
        Assert.Equal("obs.scene", action.Type);
        Assert.True(TestSupport.SameJson(json, ProfileJson.Serialize(profile)));
    }

    [Fact]
    public void Unknown_action_inside_a_sequence_is_preserved()
    {
        const string seq = """{ "type": "sequence", "steps": [ { "type": "futuro.cosa", "a": 1 }, { "type": "page.next" } ] }""";
        var json = TestSupport.ProfileJson($$"""  "keys": { "1,1": { "onPress": {{seq}} } } """);

        var profile = TestSupport.Parse(json);

        var steps = ((SequenceAction)profile.Pages[0].Keys!["1,1"].OnPress!).Steps!;
        Assert.IsType<UnknownAction>(steps[0]);
        Assert.IsType<PageNextAction>(steps[1]);
        Assert.True(TestSupport.SameJson(json, ProfileJson.Serialize(profile)));
    }

    [Fact]
    public void Action_without_type_or_not_an_object_becomes_unknown()
    {
        var json = TestSupport.ProfileJson("""  "strip": { "onSwipeLeft": { "foo": 1 }, "onSwipeRight": "texto" } """);
        var strip = TestSupport.Parse(json).Pages[0].Strip!;
        Assert.IsType<UnknownAction>(strip.OnSwipeLeft);
        Assert.IsType<UnknownAction>(strip.OnSwipeRight);
        Assert.True(TestSupport.SameJson(json, ProfileJson.Serialize(TestSupport.Parse(json))));
    }

    [Fact]
    public void Serialized_action_starts_with_type()
    {
        var text = ProfileJson.Serialize(TestSupport.Parse(
            TestSupport.ProfileJson("""  "keys": { "1,1": { "onPress": { "type": "process.run", "executable": "/bin/ls" } } } """)));
        var onPress = JsonNode.Parse(text)!["pages"]![0]!["keys"]!["1,1"]!["onPress"]!.AsObject();
        Assert.Equal("type", onPress.First().Key);
    }

    [Fact]
    public void Background_accepts_color_and_gradient_and_round_trips()
    {
        var json = TestSupport.ProfileJson("""
            "keys": {
              "1,1": { "style": { "background": "#112233", "titleColor": "#FFFFFF", "titleSize": 14, "titlePosition": "top", "showTitle": false } },
              "1,2": { "style": { "background": { "from": "#000000", "to": "#FFFFFF" } } } }
            """);

        var keys = TestSupport.Parse(json).Pages[0].Keys!;

        Assert.Equal("#112233", keys["1,1"].Style!.Background!.Color);
        Assert.True(keys["1,2"].Style!.Background!.IsGradient);
        Assert.Equal("#FFFFFF", keys["1,2"].Style!.Background!.To);
        Assert.True(TestSupport.SameJson(json, ProfileJson.Serialize(TestSupport.Parse(json))));
    }

    [Fact]
    public void Absent_optional_fields_stay_absent_after_a_round_trip()
    {
        var json = TestSupport.ProfileJson();
        var output = JsonNode.Parse(ProfileJson.Serialize(TestSupport.Parse(json)))!.AsObject();
        Assert.False(output.ContainsKey("variables"));
        Assert.False(output.ContainsKey("activateWhen"));
        Assert.False(output["pages"]![0]!.AsObject().ContainsKey("keys"));
    }

    [Fact]
    public void Wrong_data_type_is_reported_as_spanish_issue_not_exception()
    {
        var node = JsonNode.Parse("""{ "schemaVersion": "uno", "id": "x", "name": "x", "pages": [] }""")!;

        Assert.False(ProfileJson.TryDeserialize(node, out var profile, out var issue));
        Assert.Null(profile);
        Assert.Equal("json.invalid", issue!.Code);
        Assert.Contains("formato", issue.Message);
    }

    [Fact]
    public void Malformed_json_is_reported_with_line()
    {
        Assert.False(ProfileJson.TryParseNode("{\n \"a\": }"u8, out _, out var issue));
        Assert.Equal("json.invalid", issue!.Code);
        Assert.Contains("línea", issue.Message);
    }

    [Fact]
    public void Comments_and_trailing_commas_are_tolerated()
    {
        const string text = "{ \"schemaVersion\": 1, // nota\n \"id\": \"x\", \"name\": \"x\", \"pages\": [ { \"id\": \"p\", }, ], }";
        Assert.True(ProfileJson.TryParseNode(System.Text.Encoding.UTF8.GetBytes(text), out var node, out _));
        Assert.True(ProfileJson.TryDeserialize(node!, out var profile, out _));
        Assert.Single(profile!.Pages);
    }

    [Fact]
    public void Utf8_bom_is_accepted()
    {
        var bytes = new byte[] { 0xEF, 0xBB, 0xBF }.Concat("{}"u8.ToArray()).ToArray();
        Assert.True(ProfileJson.TryParseNode(bytes, out _, out _));
    }

    [Fact]
    public void Json_pointer_converts_system_text_json_paths()
    {
        Assert.Equal("/pages/0/keys/1,2/onPress", ReN4.Core.Validation.JsonPointer.FromJsonPath("$.pages[0].keys['1,2'].onPress"));
        Assert.Equal("", ReN4.Core.Validation.JsonPointer.FromJsonPath("$"));
        Assert.Equal("/a~1b", ReN4.Core.Validation.JsonPointer.Append("", "a/b"));
    }
}
