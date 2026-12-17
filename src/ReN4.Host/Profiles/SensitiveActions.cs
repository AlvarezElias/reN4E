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
        // Controls shared by every page come first, as in the file. Their PageId is empty.
        AddControls(found, profile, "", profile.Knobs, profile.Strip, "");
        for (var i = 0; i < profile.Pages.Count; i++)
        {
            var page = profile.Pages[i];
            var pagePath = JsonPointer.Append("/pages", i);

            foreach (var (coord, key) in Sorted(page.Keys))
            {
                var basePath = JsonPointer.Append(JsonPointer.Append(pagePath, "keys"), coord);
                var control = $"keys/{coord}";
                Add(found, profile, page.Id, control, basePath, "onPress", key.OnPress);
                for (var position = 0; position < key.States?.Count; position++)
                {
                    Add(found, profile, page.Id, control, $"{basePath}/states/{position}", "onPress", key.States[position].OnPress);
                }
                Add(found, profile, page.Id, control, basePath, "onRelease", key.OnRelease);
                Add(found, profile, page.Id, control, basePath, "onLongPress", key.OnLongPress);
            }

            AddControls(found, profile, page.Id, page.Knobs, page.Strip, pagePath);
        }

        return found;
    }

    private static void AddControls(
        List<SensitiveAction> found, Profile profile, string pageId,
        IReadOnlyDictionary<string, KnobSpec>? knobs, StripSpec? strip, string ownerPath)
    {
        foreach (var (number, knob) in Sorted(knobs))
        {
            var basePath = JsonPointer.Append(JsonPointer.Append(ownerPath, "knobs"), number);
            var control = $"knobs/{number}";
            Add(found, profile, pageId, control, basePath, "onRotateLeft", knob.OnRotateLeft);
            Add(found, profile, pageId, control, basePath, "onRotateRight", knob.OnRotateRight);
            Add(found, profile, pageId, control, basePath, "onPress", knob.OnPress);
            for (var i = 0; i < knob.States?.Count; i++)
            {
                Add(found, profile, pageId, control, $"{basePath}/states/{i}", "onPress", knob.States[i].OnPress);
            }
        }

        if (strip is null)
        {
            return;
        }

        var stripPath = JsonPointer.Append(ownerPath, "strip");
        foreach (var (number, zone) in Sorted(strip.Zones))
        {
            var zonePath = JsonPointer.Append(JsonPointer.Append(stripPath, "zones"), number);
            Add(found, profile, pageId, $"strip/zones/{number}", zonePath, "onTap", zone.OnTap);
        }

        Add(found, profile, pageId, "strip", stripPath, "onSwipeLeft", strip.OnSwipeLeft);
        Add(found, profile, pageId, "strip", stripPath, "onSwipeRight", strip.OnSwipeRight);
    }

    private static void Add(
        List<SensitiveAction> found, Profile profile, string pageId, string control, string basePath, string slot, ProfileAction? action)
    {
        if (action is null || !action.IsSensitive)
        {
            return;
        }

        found.Add(new SensitiveAction(
            JsonPointer.Append(basePath, slot), pageId, control, slot, action,
            ActionSummary.Describe(action), ApprovalKey.Compute(action, profile.Variables)));
    }

    private static IEnumerable<KeyValuePair<string, T>> Sorted<T>(IReadOnlyDictionary<string, T>? source) =>
        source is null ? [] : source.OrderBy(kv => kv.Key, StringComparer.Ordinal);
}
