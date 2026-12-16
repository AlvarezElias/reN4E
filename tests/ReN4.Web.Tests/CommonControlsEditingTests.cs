using ReN4.Core.Actions;
using ReN4.Core.Json;
using ReN4.Core.Model;
using ReN4.Web.Editing;

namespace ReN4.Web.Tests;

public class CommonControlsEditingTests
{
    private static readonly ControlRef Knob1 = ControlRef.Knob(1);

    private static Profile TwoPages() => new()
    {
        Id = "demo",
        Name = "Demo",
        Pages =
        [
            new Page
            {
                Id = "a",
                Knobs = new Dictionary<string, KnobSpec>
                {
                    ["1"] = new() { Title = "Volumen", OnPress = new AudioMuteAction { Mode = "toggle" } },
                    ["2"] = new() { Title = "Solo aquí" },
                },
                Strip = new StripSpec
                {
                    Zones = new Dictionary<string, ZoneSpec> { ["1"] = new() { OnTap = new MediaAction { Command = "next" } } },
                    OnSwipeLeft = new PageNextAction(),
                },
            },
            new Page { Id = "b" },
        ],
    };

    // ---- pointers ----

    [Theory]
    [InlineData("/knobs/1/onPress")]
    [InlineData("/knobs/4/onRotateLeft/steps/1")]
    [InlineData("/strip/zones/2/onTap")]
    [InlineData("/strip/onSwipeRight")]
    public void A_profile_level_pointer_round_trips(string pointer)
    {
        Assert.True(ActionPointer.TryParse(pointer, out var parsed));
        Assert.True(parsed!.IsCommon);
        Assert.Equal(pointer, parsed.ToString());
    }

    [Theory]
    [InlineData("/knobs/1")]
    [InlineData("/knobs/1/onSwipeLeft")]
    [InlineData("/keys/1,1/onPress")]
    [InlineData("/strip")]
    public void Profile_level_pointers_that_name_no_action_are_rejected(string pointer) =>
        Assert.False(ActionPointer.TryParse(pointer, out _));

    [Fact]
    public void A_pointer_location_marks_common_controls()
    {
        var location = PointerLocation.Parse("/knobs/3/onRotateLeft/x");
        Assert.True(location.IsCommon);
        Assert.Null(location.PageIndex);
        Assert.Equal(ControlRef.Knob(3), location.Control);
        Assert.Equal("onRotateLeft", location.Slot);
        Assert.False(PointerLocation.Parse("/pages/0/knobs/3/onPress").IsCommon);
    }

    [Fact]
    public void Issues_in_common_controls_are_described_as_such()
    {
        var text = IssueIndex.Describe(TwoPages(), "/knobs/1/onPress");
        Assert.Equal("Común a todas las páginas · Perilla 1 · Al presionar", text);
        Assert.Equal("/knobs/1", IssueIndex.ControlPointer(ActionPointer.CommonIndex, Knob1));
    }

    // ---- effective view ----

    [Fact]
    public void The_editor_resolves_common_and_own_controls()
    {
        var profile = TwoPages() with { Knobs = new Dictionary<string, KnobSpec> { ["3"] = new() { Title = "Común" } } };

        Assert.True(EffectiveControls.IsCommon(profile, 1, ControlRef.Knob(3)));
        Assert.False(EffectiveControls.IsCommon(profile, 0, Knob1));
        Assert.Equal("Común", EffectiveControls.Knob(profile, 0, "3")!.Title);
        Assert.Equal(ActionPointer.CommonIndex, EffectiveControls.OwnerIndex(profile, 1, ControlRef.Knob(3)));
        Assert.Equal(0, EffectiveControls.OwnerIndex(profile, 0, Knob1));
    }

    // ---- editing ----

    [Fact]
    public void Use_in_all_pages_moves_the_knob_to_the_profile()
    {
        var moved = ProfileOps.MakeCommon(TwoPages(), 0, Knob1);

        Assert.Equal("Volumen", moved.Knobs!["1"].Title);
        Assert.Equal(["2"], moved.Pages[0].Knobs!.Keys);
        Assert.True(EffectiveControls.IsCommon(moved, 1, Knob1));
    }

    [Fact]
    public void Moving_the_last_page_knob_leaves_no_empty_dictionary()
    {
        var profile = ProfileOps.MakeCommon(TwoPages(), 0, ControlRef.Knob(2));
        profile = ProfileOps.MakeCommon(profile, 0, Knob1);
        Assert.Null(profile.Pages[0].Knobs);
        Assert.Equal(2, profile.Knobs!.Count);
    }

    [Fact]
    public void Use_in_all_pages_moves_a_zone_and_the_swipes()
    {
        var moved = ProfileOps.MakeCommon(TwoPages(), 0, ControlRef.Zone(1));
        Assert.IsType<MediaAction>(moved.Strip!.Zones!["1"].OnTap);
        Assert.Null(moved.Pages[0].Strip!.Zones);

        moved = ProfileOps.MakeCommon(moved, 0, ControlRef.Strip);
        Assert.IsType<PageNextAction>(moved.Strip!.OnSwipeLeft);
        Assert.Null(moved.Pages[0].Strip);
    }

    [Fact]
    public void Only_on_this_page_copies_the_common_knob_to_the_page()
    {
        var common = ProfileOps.MakeCommon(TwoPages(), 0, Knob1);

        var local = ProfileOps.MakeLocal(common, 1, Knob1);

        Assert.Equal("Volumen", local.Pages[1].Knobs!["1"].Title);
        Assert.False(EffectiveControls.IsCommon(local, 1, Knob1));
        Assert.True(common.Knobs!.ContainsKey("1"));
        Assert.Same(local, ProfileOps.MakeLocal(local, 1, Knob1));
    }

    [Fact]
    public void Editing_the_common_knob_from_any_page_edits_the_profile()
    {
        var common = ProfileOps.MakeCommon(TwoPages(), 0, Knob1);
        var owner = EffectiveControls.OwnerIndex(common, 1, Knob1);

        var edited = ProfileOps.UpdateKnob(common, owner, "1", k => k with { Title = "Sonido" });

        Assert.Equal("Sonido", edited.Knobs!["1"].Title);
        Assert.Null(edited.Pages[1].Knobs);
    }

    [Fact]
    public void Actions_of_a_common_control_are_read_and_written_in_the_profile()
    {
        var common = ProfileOps.MakeCommon(TwoPages(), 0, Knob1);
        var pointer = ActionPointer.Of(ActionPointer.CommonIndex, Knob1, "onRotateRight");

        var edited = ProfileOps.SetAction(common, pointer, new AudioVolumeAction { Step = 2 });

        Assert.IsType<AudioVolumeAction>(ProfileOps.GetAction(edited, pointer));
        Assert.IsType<AudioVolumeAction>(edited.Knobs!["1"].OnRotateRight);
        var cleared = ProfileOps.SetAction(edited, pointer, null);
        Assert.Null(cleared.Knobs!["1"].OnRotateRight);
    }

    [Fact]
    public void Editing_a_common_swipe_and_zone_goes_to_the_profile()
    {
        var common = ProfileOps.MakeCommon(ProfileOps.MakeCommon(TwoPages(), 0, ControlRef.Strip), 0, ControlRef.Zone(1));

        var swipe = ProfileOps.SetAction(common, ActionPointer.Of(-1, ControlRef.Strip, "onSwipeRight"), new PagePreviousAction());
        var zone = ProfileOps.SetAction(swipe, ActionPointer.Of(-1, ControlRef.Zone(1), "onTap"), new MediaAction { Command = "previous" });

        Assert.IsType<PagePreviousAction>(zone.Strip!.OnSwipeRight);
        Assert.Equal("previous", ((MediaAction)zone.Strip.Zones!["1"].OnTap!).Command);
    }

    [Fact]
    public void Leave_blank_here_defines_an_empty_knob_on_the_page()
    {
        var common = ProfileOps.MakeCommon(TwoPages(), 0, Knob1);

        var blank = ProfileOps.BlankHere(common, 1, Knob1);

        Assert.True(blank.Pages[1].Knobs!.ContainsKey("1"));
        Assert.True(ProfileOps.KnobIsEmpty(blank.Pages[1].Knobs!["1"]));
        Assert.Contains("\"1\":{}", ProfileJson.Serialize(blank).Replace(" ", "").Replace("\n", "").Replace("\r", ""));
    }

    [Fact]
    public void Emptying_a_page_knob_that_overrides_a_common_one_keeps_it_as_blank()
    {
        var common = ProfileOps.MakeCommon(TwoPages(), 0, Knob1);
        var local = ProfileOps.MakeLocal(common, 1, Knob1);

        var emptied = ProfileOps.UpdateKnob(local, 1, "1", _ => new KnobSpec());

        Assert.True(emptied.Pages[1].Knobs!.ContainsKey("1"));
        Assert.False(EffectiveControls.IsCommon(emptied, 1, Knob1));
    }

    [Fact]
    public void Emptying_a_knob_with_no_common_one_removes_it_as_before()
    {
        var emptied = ProfileOps.UpdateKnob(TwoPages(), 0, "2", k => k with { Title = null });
        Assert.False(emptied.Pages[0].Knobs!.ContainsKey("2"));
    }

    [Fact]
    public void Emptying_an_overriding_zone_keeps_it_blank()
    {
        var common = ProfileOps.MakeCommon(TwoPages(), 0, ControlRef.Zone(1));
        var local = ProfileOps.MakeLocal(common, 1, ControlRef.Zone(1));

        var emptied = ProfileOps.SetAction(local, ActionPointer.Of(1, ControlRef.Zone(1), "onTap"), null);

        Assert.True(emptied.Pages[1].Strip!.Zones!.ContainsKey("1"));
        Assert.Null(emptied.Pages[1].Strip!.Zones!["1"].OnTap);
    }

    [Fact]
    public void Editing_never_touches_keys_through_a_common_pointer()
    {
        var profile = TwoPages();
        var same = ProfileOps.SetAction(profile, ActionPointer.Of(-1, new ControlRef(ControlKind.Key, "1,1"), "onPress"), new PageNextAction());
        Assert.Equal(profile.Knobs, same.Knobs);
        Assert.Equal(profile.Pages.Count, same.Pages.Count);
        Assert.Null(same.Pages[0].Keys);
    }

    // ---- editor state ----

    [Fact]
    public void Revealing_a_common_issue_selects_the_control_on_the_current_page()
    {
        var state = new EditorState(TwoPages(), "rev1", new FakeClock());
        state.SelectPage(1);

        Assert.True(state.Reveal("/knobs/2/onPress"));

        Assert.Equal(1, state.PageIndex);
        Assert.Equal(ControlRef.Knob(2), state.Selected);
    }

    [Fact]
    public void Use_the_common_one_drops_the_page_version_including_a_blank()
    {
        var common = ProfileOps.MakeCommon(TwoPages(), 0, Knob1);
        var blank = ProfileOps.BlankHere(common, 1, Knob1);

        var back = ProfileOps.UseCommon(blank, 1, Knob1);

        Assert.Null(back.Pages[1].Knobs);
        Assert.True(EffectiveControls.IsCommon(back, 1, Knob1));
        Assert.Equal("Volumen", back.Knobs!["1"].Title);
    }

    [Fact]
    public void Use_the_common_one_works_for_zones_and_swipes()
    {
        var profile = ProfileOps.MakeCommon(ProfileOps.MakeCommon(TwoPages(), 0, ControlRef.Zone(1)), 0, ControlRef.Strip);
        profile = ProfileOps.MakeLocal(ProfileOps.MakeLocal(profile, 1, ControlRef.Zone(1)), 1, ControlRef.Strip);
        Assert.True(EffectiveControls.PageDefines(profile, 1, ControlRef.Zone(1)));
        Assert.True(EffectiveControls.PageDefines(profile, 1, ControlRef.Strip));

        profile = ProfileOps.UseCommon(ProfileOps.UseCommon(profile, 1, ControlRef.Zone(1)), 1, ControlRef.Strip);

        Assert.Null(profile.Pages[1].Strip);
        Assert.True(EffectiveControls.IsCommon(profile, 1, ControlRef.Zone(1)));
    }

    [Fact]
    public void Replace_the_common_one_with_the_page_version_and_the_page_defines_it_only_when_present()
    {
        var common = ProfileOps.MakeCommon(TwoPages(), 0, Knob1);
        var own = ProfileOps.UpdateKnob(ProfileOps.MakeLocal(common, 1, Knob1), 1, "1", k => k with { Title = "Nueva" });
        Assert.True(EffectiveControls.PageDefines(own, 1, Knob1));
        Assert.False(EffectiveControls.PageDefines(common, 1, Knob1));

        var replaced = ProfileOps.MakeCommon(own, 1, Knob1);

        Assert.Equal("Nueva", replaced.Knobs!["1"].Title);
        Assert.False(EffectiveControls.PageDefines(replaced, 1, Knob1));
    }

    [Fact]
    public void Use_the_common_one_without_a_page_version_changes_nothing()
    {
        var common = ProfileOps.MakeCommon(TwoPages(), 0, Knob1);
        Assert.Same(common, ProfileOps.UseCommon(common, 1, Knob1));
    }
}
