using ReN4.Core.Actions;
using ReN4.Core.Json;
using ReN4.Core.Model;
using ReN4.Core.Storage;
using ReN4.Core.Validation;

namespace ReN4.Core.Tests;

public sealed class CommonControlsTests : IDisposable
{
    private readonly TempFolder _folder = new();

    public void Dispose() => _folder.Dispose();

    private const string Shared = """
        , "knobs": { "1": { "title": "Volumen", "onPress": { "type": "audio.mute", "mode": "toggle" } },
                     "2": { "title": "Común" } },
          "strip": { "zones": { "1": { "onTap": { "type": "media", "command": "next" } } },
                     "onSwipeLeft": { "type": "page.next" }, "onSwipeRight": { "type": "page.previous" } }
        """;

    private static Profile Make(string pageBody = "") => TestSupport.Parse(TestSupport.ProfileJson(pageBody, Shared));

    // ---- resolution ----

    [Fact]
    public void A_knob_the_page_does_not_define_comes_from_the_profile()
    {
        var profile = Make();
        var knob = ProfileControls.Knob(profile, profile.Pages[0], "1");
        Assert.True(knob!.Value.IsCommon);
        Assert.Equal("Volumen", knob.Value.Value.Title);
    }

    [Fact]
    public void A_page_knob_replaces_the_common_one_whole()
    {
        var profile = Make(""" "knobs": { "1": { "title": "Propia" } } """);
        var knob = ProfileControls.Knob(profile, profile.Pages[0], "1")!.Value;
        Assert.False(knob.IsCommon);
        Assert.Equal("Propia", knob.Value.Title);
        Assert.Null(knob.Value.OnPress);
    }

    [Fact]
    public void An_empty_page_knob_blanks_the_common_one()
    {
        var profile = Make(""" "knobs": { "1": {} } """);
        var knob = ProfileControls.Knob(profile, profile.Pages[0], "1")!.Value;
        Assert.False(knob.IsCommon);
        Assert.True(knob.Value is { Title: null, OnPress: null, OnRotateLeft: null });
    }

    [Fact]
    public void A_knob_defined_nowhere_resolves_to_null()
    {
        var profile = Make();
        Assert.Null(ProfileControls.Knob(profile, profile.Pages[0], "4"));
    }

    [Fact]
    public void Zones_are_resolved_one_by_one()
    {
        var profile = Make(""" "strip": { "zones": { "2": { "onTap": { "type": "media", "command": "previous" } } } } """);
        var page = profile.Pages[0];
        Assert.True(ProfileControls.Zone(profile, page, "1")!.Value.IsCommon);
        Assert.False(ProfileControls.Zone(profile, page, "2")!.Value.IsCommon);
        Assert.Null(ProfileControls.Zone(profile, page, "3"));
    }

    [Fact]
    public void Each_swipe_is_inherited_separately()
    {
        var profile = Make(""" "strip": { "onSwipeLeft": { "type": "media", "command": "next" } } """);
        var page = profile.Pages[0];
        var left = ProfileControls.Swipe(profile, page, left: true)!.Value;
        var right = ProfileControls.Swipe(profile, page, left: false)!.Value;
        Assert.False(left.IsCommon);
        Assert.IsType<MediaAction>(left.Value);
        Assert.True(right.IsCommon);
        Assert.IsType<PagePreviousAction>(right.Value);
    }

    [Fact]
    public void Pointers_name_the_owner_of_the_action()
    {
        Assert.Equal("/knobs/2/onRotateLeft", ProfileControls.KnobPointer(3, "2", "onRotateLeft", isCommon: true));
        Assert.Equal("/pages/3/knobs/2/onRotateLeft", ProfileControls.KnobPointer(3, "2", "onRotateLeft", isCommon: false));
        Assert.Equal("/strip/zones/1/onTap", ProfileControls.ZonePointer(0, "1", true));
        Assert.Equal("/pages/0/strip/onSwipeRight", ProfileControls.SwipePointer(0, left: false, isCommon: false));
        Assert.Equal("/strip/onSwipeLeft", ProfileControls.SwipePointer(0, left: true, isCommon: true));
    }

    // ---- format ----

    [Fact]
    public void A_profile_with_common_controls_round_trips_without_losing_them()
    {
        var json = TestSupport.ProfileJson("", Shared);
        var again = ProfileJson.Serialize(TestSupport.Parse(json));
        Assert.True(TestSupport.SameJson(json, again));
    }

    [Fact]
    public void A_profile_without_the_new_fields_serializes_as_before()
    {
        var json = TestSupport.ProfileJson(""" "knobs": { "1": { "title": "A" } } """);
        var text = ProfileJson.Serialize(TestSupport.Parse(json));
        Assert.True(TestSupport.SameJson(json, text));
        Assert.DoesNotContain("\"strip\"", text);
        var root = System.Text.Json.Nodes.JsonNode.Parse(text)!.AsObject();
        Assert.False(root.ContainsKey("knobs"));
    }

    [Fact]
    public void Page_actions_accept_wrap_and_omit_it_when_unset()
    {
        var profile = TestSupport.Parse(TestSupport.ProfileJson(
            """ "keys": { "1,1": { "onPress": { "type": "page.next", "wrap": false } }, "1,2": { "onPress": { "type": "page.previous" } } } """));
        Assert.False(((PageNextAction)profile.Pages[0].Keys!["1,1"].OnPress!).Wrap);
        Assert.Null(((PagePreviousAction)profile.Pages[0].Keys!["1,2"].OnPress!).Wrap);
        Assert.DoesNotContain("wrap\":null", ProfileJson.Serialize(profile).Replace(" ", ""));
        Assert.Empty(ProfileValidator.Validate(profile));
    }

    // ---- validation ----

    [Fact]
    public void A_valid_profile_with_common_controls_has_no_issues() =>
        Assert.Empty(ProfileValidator.Validate(Make()));

    [Fact]
    public void Common_knobs_out_of_range_are_reported_at_the_profile_path()
    {
        var issues = TestSupport.Validate(TestSupport.ProfileJson("", """, "knobs": { "7": { "title": "x" } } """));
        var issue = Assert.Single(issues, i => i.Code == IssueCodes.KnobOutOfRange);
        Assert.Equal("/knobs/7", issue.Path);
    }

    [Fact]
    public void Common_zones_out_of_range_are_reported_at_the_profile_path()
    {
        var issues = TestSupport.Validate(TestSupport.ProfileJson("", """, "strip": { "zones": { "5": { } } } """));
        Assert.Equal("/strip/zones/5", Assert.Single(issues, i => i.Code == IssueCodes.ZoneOutOfRange).Path);
    }

    [Fact]
    public void Actions_inside_common_controls_are_validated_with_their_path()
    {
        var issues = TestSupport.Validate(TestSupport.ProfileJson("",
            """, "knobs": { "1": { "onPress": { "type": "url.open" } } }, "strip": { "onSwipeLeft": { "type": "page.goto" } } """));
        Assert.Contains(issues, i => i.Path.StartsWith("/knobs/1/onPress", StringComparison.Ordinal));
        Assert.Contains(issues, i => i.Path.StartsWith("/strip/onSwipeLeft", StringComparison.Ordinal));
    }

    [Fact]
    public void A_common_knob_icon_must_stay_inside_the_profile()
    {
        var issues = TestSupport.Validate(TestSupport.ProfileJson("",
            """, "knobs": { "1": { "icon": { "file": "../fuera.png" } } } """));
        Assert.Equal("/knobs/1/icon/file", Assert.Single(issues, i => i.Code == IssueCodes.PathNotRelative).Path);
    }

    [Fact]
    public async Task A_missing_common_knob_icon_is_reported_when_loading()
    {
        Directory.CreateDirectory(Path.Combine(_folder.Path, "demo"));
        await File.WriteAllTextAsync(Path.Combine(_folder.Path, "demo", "profile.json"),
            TestSupport.ProfileJson("", """, "knobs": { "1": { "icon": { "file": "assets/no-esta.png" } } } """));

        var result = await new ProfileStore(new DiskProfileFileStore(_folder.Path)).LoadAsync("demo");

        Assert.Contains(result.Issues, i => i.Code == IssueCodes.AssetMissing && i.Path == "/knobs/1/icon/file");
    }
}
