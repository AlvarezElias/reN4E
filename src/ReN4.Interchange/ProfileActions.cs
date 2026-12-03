using ReN4.Core.Actions;
using ReN4.Core.Model;
using ReN4.Core.Validation;

namespace ReN4.Interchange;

/// <summary>Walks and rewrites every action slot of a profile.</summary>
public static class ProfileActions
{
    /// <summary>All top-level actions with their JSON Pointer (nested steps of a sequence are not listed).</summary>
    public static IReadOnlyList<(string Path, ProfileAction Action)> Enumerate(Profile profile)
    {
        var found = new List<(string, ProfileAction)>();
        Rewrite(profile, (path, action) =>
        {
            found.Add((path, action));
            return action;
        });
        return found;
    }

    public static int CountSensitive(Profile profile) =>
        Enumerate(profile).Count(e => e.Action.IsSensitive);

    public static Profile Rewrite(Profile profile, Func<string, ProfileAction, ProfileAction> map)
    {
        var pages = new List<Page>();
        for (var i = 0; i < profile.Pages.Count; i++)
        {
            var page = profile.Pages[i];
            var pagePath = JsonPointer.Append("/pages", i);
            pages.Add(page with
            {
                Keys = page.Keys?.ToDictionary(k => k.Key, k =>
                {
                    var p = JsonPointer.Append(pagePath + "/keys", k.Key);
                    return k.Value with
                    {
                        OnPress = Slot(k.Value.OnPress, p + "/onPress", map),
                        OnRelease = Slot(k.Value.OnRelease, p + "/onRelease", map),
                        OnLongPress = Slot(k.Value.OnLongPress, p + "/onLongPress", map),
                    };
                }),
                Knobs = page.Knobs?.ToDictionary(k => k.Key, k =>
                {
                    var p = JsonPointer.Append(pagePath + "/knobs", k.Key);
                    return k.Value with
                    {
                        OnRotateLeft = Slot(k.Value.OnRotateLeft, p + "/onRotateLeft", map),
                        OnRotateRight = Slot(k.Value.OnRotateRight, p + "/onRotateRight", map),
                        OnPress = Slot(k.Value.OnPress, p + "/onPress", map),
                    };
                }),
                Strip = page.Strip is { } strip
                    ? strip with
                    {
                        Zones = strip.Zones?.ToDictionary(z => z.Key, z =>
                            z.Value with
                            {
                                OnTap = Slot(z.Value.OnTap, JsonPointer.Append(pagePath + "/strip/zones", z.Key) + "/onTap", map),
                            }),
                        OnSwipeLeft = Slot(strip.OnSwipeLeft, pagePath + "/strip/onSwipeLeft", map),
                        OnSwipeRight = Slot(strip.OnSwipeRight, pagePath + "/strip/onSwipeRight", map),
                    }
                    : null,
            });
        }

        return profile with { Pages = pages };
    }

    private static ProfileAction? Slot(ProfileAction? action, string path, Func<string, ProfileAction, ProfileAction> map) =>
        action is null ? null : map(path, action);

    /// <summary>Relative asset paths referenced by icons.</summary>
    public static IReadOnlyList<string> IconFiles(Profile profile)
    {
        var files = new List<string>();
        foreach (var page in profile.Pages)
        {
            foreach (var key in page.Keys?.Values ?? [])
            {
                if (key.Icon?.File is { } f) files.Add(f);
            }

            foreach (var knob in page.Knobs?.Values ?? [])
            {
                if (knob.Icon?.File is { } f) files.Add(f);
            }
        }

        return files.Distinct(StringComparer.Ordinal).ToList();
    }
}
