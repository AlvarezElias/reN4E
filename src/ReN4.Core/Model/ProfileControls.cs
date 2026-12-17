using ReN4.Core.Actions;

namespace ReN4.Core.Model;

/// <summary>A knob, zone or swipe action in effect on a page, and whether it comes from the profile.</summary>
public readonly record struct Effective<T>(T Value, bool IsCommon) where T : class;

/// <summary>
/// Resolves the knobs and strip of a page. The profile defines controls shared by every page; a page replaces one
/// whole by defining the same number (an empty <c>{}</c> leaves it blank on purpose). Zones follow the same rule, and
/// each swipe is inherited on its own. The engine and the editor go through here; the validator walks both levels on its own.
/// </summary>
public static class ProfileControls
{
    /// <summary>All referenced assets, including states that are not initially visible.</summary>
    public static IEnumerable<string> IconFiles(Profile profile)
    {
        foreach (var knob in (profile.Knobs?.Values ?? []).Concat(profile.Pages.SelectMany(p => p.Knobs?.Values ?? [])))
        {
            if (knob.Icon?.File is { } file) yield return file;
            foreach (var state in knob.States ?? [])
                if (state.Icon?.File is { } path) yield return path;
        }

        foreach (var key in profile.Pages.SelectMany(p => p.Keys?.Values ?? []))
        {
            if (key.Icon?.File is { } file) yield return file;
            foreach (var state in key.States ?? [])
                if (state.Icon?.File is { } path) yield return path;
        }
    }

    public static Effective<KnobSpec>? Knob(Profile profile, Page page, string id)
    {
        if (page.Knobs?.GetValueOrDefault(id) is { } own) return new(own, false);
        return profile.Knobs?.GetValueOrDefault(id) is { } common ? new(common, true) : null;
    }

    public static Effective<ZoneSpec>? Zone(Profile profile, Page page, string id)
    {
        if (page.Strip?.Zones?.GetValueOrDefault(id) is { } own) return new(own, false);
        return profile.Strip?.Zones?.GetValueOrDefault(id) is { } common ? new(common, true) : null;
    }

    public static Effective<ProfileAction>? Swipe(Profile profile, Page page, bool left)
    {
        if (Pick(page.Strip, left) is { } own) return new(own, false);
        return Pick(profile.Strip, left) is { } common ? new(common, true) : null;
    }

    private static ProfileAction? Pick(StripSpec? strip, bool left) => left ? strip?.OnSwipeLeft : strip?.OnSwipeRight;

    /// <summary>Pointer to a knob slot, in the profile when the knob is common and in the page otherwise.</summary>
    public static string KnobPointer(int pageIndex, string id, string slot, bool isCommon) =>
        isCommon ? $"/knobs/{id}/{slot}" : $"/pages/{pageIndex}/knobs/{id}/{slot}";

    public static string ZonePointer(int pageIndex, string id, bool isCommon) =>
        isCommon ? $"/strip/zones/{id}/onTap" : $"/pages/{pageIndex}/strip/zones/{id}/onTap";

    public static string SwipePointer(int pageIndex, bool left, bool isCommon)
    {
        var slot = left ? "onSwipeLeft" : "onSwipeRight";
        return isCommon ? $"/strip/{slot}" : $"/pages/{pageIndex}/strip/{slot}";
    }
}
