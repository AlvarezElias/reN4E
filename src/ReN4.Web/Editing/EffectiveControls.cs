using ReN4.Core.Model;

namespace ReN4.Web.Editing;

/// <summary>What the editor shows for a control of a page once the controls shared by every page are taken into account.</summary>
public static class EffectiveControls
{
    public static KnobSpec? Knob(Profile profile, int pageIndex, string id) =>
        pageIndex >= 0 && pageIndex < profile.Pages.Count ? ProfileControls.Knob(profile, profile.Pages[pageIndex], id)?.Value : null;

    /// <summary>True when the control, or the given slot of the strip, comes from the profile and not from the page.</summary>
    public static bool IsCommon(Profile profile, int pageIndex, ControlRef control, string? slot = null)
    {
        if (pageIndex < 0 || pageIndex >= profile.Pages.Count) return false;
        var page = profile.Pages[pageIndex];
        return control.Kind switch
        {
            ControlKind.Knob => ProfileControls.Knob(profile, page, control.Id) is { IsCommon: true },
            ControlKind.Zone => ProfileControls.Zone(profile, page, control.Id) is { IsCommon: true },
            ControlKind.Strip when slot is not null => ProfileControls.Swipe(profile, page, slot == "onSwipeLeft") is { IsCommon: true },
            ControlKind.Strip => ProfileControls.Swipe(profile, page, true) is { IsCommon: true }
                                 || ProfileControls.Swipe(profile, page, false) is { IsCommon: true },
            _ => false,
        };
    }

    /// <summary>The page index to edit the control with: the page's own, or <see cref="ActionPointer.CommonIndex"/>.</summary>
    public static int OwnerIndex(Profile profile, int pageIndex, ControlRef control, string? slot = null) =>
        IsCommon(profile, pageIndex, control, slot) ? ActionPointer.CommonIndex : pageIndex;

    /// <summary>True when the profile itself defines something for the control, whichever page is shown.</summary>
    public static bool ProfileDefines(Profile profile, ControlRef control) => control.Kind switch
    {
        ControlKind.Knob => profile.Knobs?.ContainsKey(control.Id) == true,
        ControlKind.Zone => profile.Strip?.Zones?.ContainsKey(control.Id) == true,
        ControlKind.Strip => profile.Strip is { OnSwipeLeft: not null } or { OnSwipeRight: not null },
        _ => false,
    };

    /// <summary>True when the page itself defines the control (a blank <c>{}</c> counts).</summary>
    public static bool PageDefines(Profile profile, int pageIndex, ControlRef control)
    {
        if (pageIndex < 0 || pageIndex >= profile.Pages.Count) return false;
        var page = profile.Pages[pageIndex];
        return control.Kind switch
        {
            ControlKind.Knob => page.Knobs?.ContainsKey(control.Id) == true,
            ControlKind.Zone => page.Strip?.Zones?.ContainsKey(control.Id) == true,
            ControlKind.Strip => page.Strip is { OnSwipeLeft: not null } or { OnSwipeRight: not null },
            _ => false,
        };
    }
}
