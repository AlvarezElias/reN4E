using ReN4.Core.Actions;
using ReN4.Core.Model;
using ReN4.Core.Validation;

namespace ReN4.Core.Tests;

public class ValidationTests
{
    private static ValidationIssue Single(IReadOnlyList<ValidationIssue> issues, string code) =>
        Assert.Single(issues, i => i.Code == code);

    [Fact]
    public void Minimal_profile_has_no_issues() =>
        Assert.Empty(TestSupport.Validate(TestSupport.ProfileJson()));

    [Theory]
    [InlineData("1,1", false)]
    [InlineData("2,5", false)]
    [InlineData("3,1", true)]
    [InlineData("0,1", true)]
    [InlineData("1,6", true)]
    public void Key_coordinates_must_be_inside_the_panel(string coord, bool outOfRange)
    {
        var issues = TestSupport.Validate(TestSupport.ProfileJson($$"""  "keys": { "{{coord}}": { "title": "x" } } """));
        if (outOfRange)
        {
            var issue = Single(issues, IssueCodes.KeyOutOfRange);
            Assert.Equal($"/pages/0/keys/{coord}", issue.Path);
            Assert.Equal(IssueSeverity.Error, issue.Severity);
        }
        else
        {
            Assert.Empty(issues);
        }
    }

    [Theory]
    [InlineData("a,b")]
    [InlineData("1")]
    [InlineData("1,2,3")]
    [InlineData("01,1")]
    [InlineData(" 1,1")]
    public void Malformed_key_coordinates_are_reported(string coord) =>
        Single(TestSupport.Validate(TestSupport.ProfileJson($$"""  "keys": { "{{coord}}": {} } """)), IssueCodes.KeyInvalid);

    [Fact]
    public void Layout_comes_from_PanelLayout()
    {
        var json = TestSupport.ProfileJson("""  "keys": { "3,1": {} }, "knobs": { "5": {} } """);
        var issues = TestSupport.Validate(json, new ValidationOptions { Layout = new PanelLayout(3, 3, 6, 4) });
        Assert.Empty(issues);
    }

    [Fact]
    public void Knobs_and_zones_outside_range_are_reported()
    {
        var issues = TestSupport.Validate(TestSupport.ProfileJson("""
            "knobs": { "0": {}, "5": {}, "x": {}, "4": {} },
            "strip": { "zones": { "5": {}, "1": {} } }
            """));
        Assert.Equal(3, issues.Count(i => i.Code == IssueCodes.KnobOutOfRange));
        var zone = Single(issues, IssueCodes.ZoneOutOfRange);
        Assert.Equal("/pages/0/strip/zones/5", zone.Path);
    }

    [Fact]
    public void Duplicate_page_ids_are_reported()
    {
        var json = """{ "schemaVersion": 1, "id": "d", "name": "D", "pages": [ { "id": "a" }, { "id": "a" } ] }""";
        var issue = Single(TestSupport.Validate(json), IssueCodes.IdDuplicate);
        Assert.Equal("/pages/1/id", issue.Path);
    }

    [Fact]
    public void Page_goto_to_missing_page_is_reported_with_pointer()
    {
        var issue = Single(TestSupport.ValidateAction("""{ "type": "page.goto", "page": "nada" }"""), IssueCodes.PageNotFound);
        Assert.Equal("/pages/0/keys/1,1/onPress/page", issue.Path);
        Assert.Contains("nada", issue.Message);
    }

    [Fact]
    public void Page_goto_to_existing_page_is_fine() =>
        Assert.Empty(TestSupport.ValidateAction("""{ "type": "page.goto", "page": "p1" }"""));

    [Fact]
    public void Profile_switch_to_missing_profile_is_reported_only_when_known_ids_are_given()
    {
        const string action = """{ "type": "profile.switch", "profile": "otro" }""";
        Assert.Empty(TestSupport.ValidateAction(action));

        var json = TestSupport.ProfileJson($$"""  "keys": { "1,1": { "onPress": {{action}} } } """);
        var issues = TestSupport.Validate(json, new ValidationOptions { KnownProfileIds = new HashSet<string> { "demo" } });
        Single(issues, IssueCodes.ProfileNotFound);
    }

    [Theory]
    [InlineData("/etc/icono.png")]
    [InlineData("../fuera.png")]
    [InlineData("assets/../../fuera.png")]
    [InlineData("~/icono.png")]
    [InlineData("C:\\icono.png")]
    [InlineData("assets\\..\\x.png")]
    public void Unsafe_icon_paths_are_rejected(string file)
    {
        var json = TestSupport.ProfileJson($$"""  "keys": { "1,1": { "icon": { "file": "{{file.Replace("\\", "\\\\")}}" } } } """);
        var issue = Single(TestSupport.Validate(json), IssueCodes.PathNotRelative);
        Assert.Equal("/pages/0/keys/1,1/icon/file", issue.Path);
    }

    [Fact]
    public void Missing_asset_is_reported_only_when_loader_provides_the_check()
    {
        var json = TestSupport.ProfileJson("""  "keys": { "1,1": { "icon": { "file": "assets/a.png" } } } """);
        Assert.Empty(TestSupport.Validate(json));
        Single(TestSupport.Validate(json, new ValidationOptions { AssetExists = _ => false }), IssueCodes.AssetMissing);
        Assert.Empty(TestSupport.Validate(json, new ValidationOptions { AssetExists = f => f == "assets/a.png" }));
    }

    [Fact]
    public void Undefined_variable_is_reported_and_defined_one_is_not()
    {
        const string action = """{ "type": "process.run", "executable": "/bin/ls", "args": ["${falta}", "${repo}"], "workingDirectory": "${repo}" }""";
        var json = TestSupport.ProfileJson($$"""  "keys": { "1,1": { "onPress": {{action}} } } """, """, "variables": { "repo": "~/x" }""");

        var issue = Single(TestSupport.Validate(json), IssueCodes.VariableUndefined);

        Assert.Equal("/pages/0/keys/1,1/onPress/args/0", issue.Path);
        Assert.Contains("falta", issue.Message);
    }

    [Fact]
    public void Invalid_variable_name_is_reported() =>
        Single(TestSupport.Validate(TestSupport.ProfileJson(extra: """, "variables": { "1mal": "x" }""")), IssueCodes.VariableInvalid);

    [Theory]
    [InlineData("""{ "type": "delay", "milliseconds": -1 }""")]
    [InlineData("""{ "type": "delay", "milliseconds": 99999999 }""")]
    [InlineData("""{ "type": "process.run", "executable": "/bin/ls", "timeoutSeconds": 0 }""")]
    [InlineData("""{ "type": "process.run", "executable": "/bin/ls", "timeoutSeconds": 100000 }""")]
    [InlineData("""{ "type": "audio.volume", "step": 0 }""")]
    [InlineData("""{ "type": "audio.volume", "step": 500 }""")]
    [InlineData("""{ "type": "device.brightness", "value": 101 }""")]
    public void Out_of_range_numbers_are_reported(string action) =>
        Assert.Contains(TestSupport.ValidateAction(action), i => i.Code == IssueCodes.OutOfRange && i.Severity == IssueSeverity.Error);

    [Theory]
    [InlineData("""{ "type": "screen.brightness", "value": 101 }""")]
    [InlineData("""{ "type": "screen.brightness", "value": -1 }""")]
    [InlineData("""{ "type": "screen.brightness", "step": 0 }""")]
    [InlineData("""{ "type": "screen.brightness", "step": 101 }""")]
    [InlineData("""{ "type": "screen.brightness", "step": -101 }""")]
    public void Screen_brightness_out_of_range_is_reported(string action) =>
        Assert.Contains(TestSupport.ValidateAction(action), i => i.Code == IssueCodes.OutOfRange && i.Severity == IssueSeverity.Error);

    [Theory]
    [InlineData("""{ "type": "screen.brightness" }""")]
    [InlineData("""{ "type": "screen.brightness", "step": 1, "value": 5 }""")]
    public void Screen_brightness_needs_exactly_one_of_step_or_value(string action) =>
        Single(TestSupport.ValidateAction(action), IssueCodes.ValueInvalid);

    [Theory]
    [InlineData("""{ "type": "audio.volume", "step": 5, "feedback": "ruidoso" }""")]
    [InlineData("""{ "type": "audio.mute", "mode": "on", "feedback": "" }""")]
    public void Unknown_feedback_is_reported(string action) =>
        Assert.Contains(TestSupport.ValidateAction(action), i => i.Severity == IssueSeverity.Error && i.Path.EndsWith("/feedback"));

    [Theory]
    [InlineData("""{ "type": "screen.brightness", "step": 10 }""")]
    [InlineData("""{ "type": "screen.brightness", "value": 0 }""")]
    [InlineData("""{ "type": "audio.volume", "step": 5, "feedback": "system" }""")]
    [InlineData("""{ "type": "audio.mute", "mode": "toggle", "feedback": "silent" }""")]
    public void Valid_new_actions_have_no_issues(string action) =>
        Assert.Empty(TestSupport.ValidateAction(action));

    [Theory]
    [InlineData("""{ "type": "device.brightness" }""")]
    [InlineData("""{ "type": "device.brightness", "step": 1, "value": 5 }""")]
    public void Brightness_needs_exactly_one_of_step_or_value(string action) =>
        Single(TestSupport.ValidateAction(action), IssueCodes.ValueInvalid);

    [Theory]
    [InlineData("""{ "type": "app.open" }""", "bundleId")]
    [InlineData("""{ "type": "url.open" }""", "url")]
    [InlineData("""{ "type": "process.run" }""", "executable")]
    [InlineData("""{ "type": "terminal.run" }""", "command")]
    [InlineData("""{ "type": "hotkey" }""", "keys")]
    [InlineData("""{ "type": "text.type" }""", "text")]
    [InlineData("""{ "type": "shortcut.run" }""", "name")]
    [InlineData("""{ "type": "applescript" }""", "script")]
    [InlineData("""{ "type": "audio.volume" }""", "step")]
    [InlineData("""{ "type": "delay" }""", "milliseconds")]
    [InlineData("""{ "type": "media" }""", "command")]
    public void Required_fields_are_reported_in_spanish(string action, string field)
    {
        var issue = Single(TestSupport.ValidateAction(action), IssueCodes.FieldMissing);
        Assert.EndsWith("/onPress/" + field, issue.Path);
        Assert.StartsWith("Falta el campo obligatorio", issue.Message);
    }

    [Theory]
    [InlineData("""{ "type": "media", "command": "stop" }""")]
    [InlineData("""{ "type": "audio.mute", "mode": "toggle", "microphone": true, "feedback": "system" }""")]
    [InlineData("""{ "type": "app.open", "bundleId": "org.example.App", "toggle": true, "cycleWindows": true }""")]
    [InlineData("""{ "type": "audio.mute", "mode": "maybe" }""")]
    [InlineData("""{ "type": "sequence", "onError": "ignore", "steps": [ { "type": "page.next" } ] }""")]
    [InlineData("""{ "type": "hotkey", "keys": "cmd+" }""")]
    [InlineData("""{ "type": "hotkey", "keys": "cmd+shift" }""")]
    [InlineData("""{ "type": "hotkey", "keys": "a+cmd" }""")]
    public void Invalid_enum_like_values_are_reported(string action) =>
        Single(TestSupport.ValidateAction(action), IssueCodes.ValueInvalid);

    [Theory]
    [InlineData("cmd+shift+4")]
    [InlineData("ctrl+alt+Delete")]
    [InlineData("F5")]
    [InlineData("CMD+Space")]
    public void Valid_hotkeys_pass(string keys) =>
        Assert.Empty(TestSupport.ValidateAction($$"""{ "type": "hotkey", "keys": "{{keys}}" }"""));

    [Fact]
    public void Empty_sequence_is_an_error_and_nested_errors_have_full_path()
    {
        Single(TestSupport.ValidateAction("""{ "type": "sequence", "steps": [] }"""), IssueCodes.FieldMissing);

        var issue = Single(
            TestSupport.ValidateAction("""{ "type": "sequence", "steps": [ { "type": "page.next" }, { "type": "delay", "milliseconds": -5 } ] }"""),
            IssueCodes.OutOfRange);
        Assert.Equal("/pages/0/keys/1,1/onPress/steps/1/milliseconds", issue.Path);
    }

    [Fact]
    public void Deeply_nested_sequences_are_rejected()
    {
        var action = """{ "type": "page.next" }""";
        for (var i = 0; i < 10; i++) action = $$"""{ "type": "sequence", "steps": [ {{action}} ] }""";
        Assert.Contains(TestSupport.ValidateAction(action), i => i.Code == IssueCodes.ActionTooDeep);
    }

    [Fact]
    public void Unknown_action_is_a_warning_not_an_error()
    {
        var issue = Single(TestSupport.ValidateAction("""{ "type": "obs.scene" }"""), IssueCodes.ActionUnknown);
        Assert.Equal(IssueSeverity.Warning, issue.Severity);
        Assert.Contains("obs.scene", issue.Message);
        Assert.False(TestSupport.ValidateAction("""{ "type": "obs.scene" }""").HasErrors());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    public void Unsupported_schema_version_is_an_error(int version)
    {
        var json = TestSupport.ProfileJson().Replace("\"schemaVersion\": 1", $"\"schemaVersion\": {version}");
        Single(TestSupport.Validate(json), IssueCodes.SchemaUnsupported);
    }

    [Theory]
    [InlineData("Mayúsculas")]
    [InlineData("con espacio")]
    [InlineData("../x")]
    [InlineData("")]
    public void Invalid_profile_ids_are_rejected(string id)
    {
        var json = TestSupport.ProfileJson().Replace("\"id\": \"demo\"", $"\"id\": \"{id}\"");
        Single(TestSupport.Validate(json), IssueCodes.IdInvalid);
    }

    [Fact]
    public void Profile_without_pages_or_name_is_reported()
    {
        var issues = TestSupport.Validate("""{ "schemaVersion": 1, "id": "x", "pages": [] }""");
        Single(issues, IssueCodes.PagesEmpty);
        Single(issues, IssueCodes.NameMissing);
    }

    [Fact]
    public void Style_values_are_checked()
    {
        var issues = TestSupport.Validate(TestSupport.ProfileJson("""
            "keys": { "1,1": { "style": { "background": "rojo", "titleColor": "#12", "titleSize": 2, "titlePosition": "left" },
                               "icon": { "fit": "stretch", "maxFps": 60 } },
                      "1,2": { "style": { "background": { "from": "#000000" } } } }
            """));
        Assert.Equal(4, issues.Count(i => i.Code == IssueCodes.ValueInvalid && i.Path.Contains("/1,1/")) );
        Assert.Contains(issues, i => i.Path == "/pages/0/keys/1,1/style/titleSize" && i.Code == IssueCodes.OutOfRange);
        Assert.Contains(issues, i => i.Path == "/pages/0/keys/1,1/icon/maxFps");
        Assert.Contains(issues, i => i.Path == "/pages/0/keys/1,2/style/background/to");
    }

    [Theory]
    [InlineData("""{ "type": "process.run", "executable": "/bin/ls" }""", true)]
    [InlineData("""{ "type": "terminal.run", "command": "ls" }""", true)]
    [InlineData("""{ "type": "hotkey", "keys": "cmd+c" }""", true)]
    [InlineData("""{ "type": "text.type", "text": "x" }""", true)]
    [InlineData("""{ "type": "shortcut.run", "name": "x" }""", true)]
    [InlineData("""{ "type": "applescript", "script": "beep" }""", true)]
    [InlineData("""{ "type": "url.open", "url": "https://example.org" }""", false)]
    [InlineData("""{ "type": "url.open", "url": "HTTP://example.org" }""", false)]
    [InlineData("""{ "type": "url.open", "url": "file:///etc/hosts" }""", true)]
    [InlineData("""{ "type": "url.open", "url": "x-apple.systempreferences:" }""", true)]
    [InlineData("""{ "type": "app.open", "bundleId": "a.b" }""", false)]
    [InlineData("""{ "type": "media", "command": "next" }""", false)]
    [InlineData("""{ "type": "delay", "milliseconds": 5 }""", false)]
    [InlineData("""{ "type": "sequence", "steps": [ { "type": "page.next" }, { "type": "delay", "milliseconds": 5 } ] }""", false)]
    [InlineData("""{ "type": "sequence", "steps": [ { "type": "page.next" }, { "type": "hotkey", "keys": "cmd+c" } ] }""", true)]
    [InlineData("""{ "type": "sequence", "steps": [ { "type": "sequence", "steps": [ { "type": "applescript", "script": "x" } ] } ] }""", true)]
    [InlineData("""{ "type": "obs.scene" }""", true)]
    public void Sensitivity_follows_the_rules(string action, bool sensitive)
    {
        var profile = TestSupport.Parse(TestSupport.ProfileJson($$"""  "keys": { "1,1": { "onPress": {{action}} } } """));
        Assert.Equal(sensitive, profile.Pages[0].Keys!["1,1"].OnPress!.IsSensitive);
    }
}
