using ReN4.Core.Actions;
using ReN4.Core.Model;
using ReN4.Core.Runtime;
using ReN4.Core.Validation;

namespace ReN4.Host.Profiles;

/// <summary>A sensitive action found in a profile, at the slot that triggers it.</summary>
public sealed record SensitiveAction(
    string Path,
    string PageId,
    string Control,
    string Slot,
    ProfileAction Action,
    string Summary,
    string Key)
{
    /// <summary>Actions of an unknown type never run, so approving them makes no sense.</summary>
    public bool Approvable => Action is not UnknownAction;
}

public static class SensitiveActions
{
    /// <summary>
    /// Sensitive actions in the order they appear in the file. Approval is per triggered action
    /// (the whole sequence counts as one), which is what the engine checks before running it.
    /// </summary>
    public static IReadOnlyList<SensitiveAction> Collect(Profile profile)
    {
        var found = new List<SensitiveAction>();
        for (var i = 0; i < profile.Pages.Count; i++)
        {
            var page = profile.Pages[i];
            var pagePath = JsonPointer.Append("/pages", i);

            foreach (var (coord, key) in Sorted(page.Keys))
            {
                var basePath = JsonPointer.Append(JsonPointer.Append(pagePath, "keys"), coord);
                var control = $"keys/{coord}";
                Add(found, profile, page, control, basePath, "onPress", key.OnPress);
                Add(found, profile, page, control, basePath, "onRelease", key.OnRelease);
                Add(found, profile, page, control, basePath, "onLongPress", key.OnLongPress);
            }

            foreach (var (number, knob) in Sorted(page.Knobs))
            {
                var basePath = JsonPointer.Append(JsonPointer.Append(pagePath, "knobs"), number);
                var control = $"knobs/{number}";
                Add(found, profile, page, control, basePath, "onRotateLeft", knob.OnRotateLeft);
                Add(found, profile, page, control, basePath, "onRotateRight", knob.OnRotateRight);
                Add(found, profile, page, control, basePath, "onPress", knob.OnPress);
            }

            if (page.Strip is { } strip)
            {
                var stripPath = JsonPointer.Append(pagePath, "strip");
                foreach (var (number, zone) in Sorted(strip.Zones))
                {
                    var zonePath = JsonPointer.Append(JsonPointer.Append(stripPath, "zones"), number);
                    Add(found, profile, page, $"strip/zones/{number}", zonePath, "onTap", zone.OnTap);
                }

                Add(found, profile, page, "strip", stripPath, "onSwipeLeft", strip.OnSwipeLeft);
                Add(found, profile, page, "strip", stripPath, "onSwipeRight", strip.OnSwipeRight);
            }
        }

        return found;
    }

    private static void Add(
        List<SensitiveAction> found, Profile profile, Page page, string control, string basePath, string slot, ProfileAction? action)
    {
        if (action is null || !action.IsSensitive)
        {
            return;
        }

        found.Add(new SensitiveAction(
            JsonPointer.Append(basePath, slot), page.Id, control, slot, action,
            ActionSummary.Describe(action), ApprovalKey.Compute(action, profile.Variables)));
    }

    private static IEnumerable<KeyValuePair<string, T>> Sorted<T>(IReadOnlyDictionary<string, T>? source) =>
        source is null ? [] : source.OrderBy(kv => kv.Key, StringComparer.Ordinal);
}
