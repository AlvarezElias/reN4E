using ReN4.Core.Model;

namespace ReN4.Web.Editing;

/// <summary>
/// Whether an edit put something else in a place: keys or knobs that moved or swapped, or looks that were added, removed or
/// reordered. Editing what a control shows or does is not that. Edits keep the instances of what they do not touch, so a
/// control that moved is found again, as the same instance, somewhere it was not.
/// </summary>
public static class ProfileLayout
{
    private readonly record struct Place(string? Page, ControlKind Kind, string Id);

    private readonly record struct Held(object Spec, IReadOnlyList<ControlState>? States);

    public static bool Changed(Profile before, Profile after)
    {
        var pages = before.Pages.Select(p => p.Id).Intersect(after.Pages.Select(p => p.Id)).ToHashSet();
        var old = Places(before, pages);
        var now = Places(after, pages);
        foreach (var place in old.Keys.Union(now.Keys))
        {
            Held? a = old.TryGetValue(place, out var first) ? first : null;
            Held? b = now.TryGetValue(place, out var second) ? second : null;
            if (ReferenceEquals(a?.Spec, b?.Spec)) continue;
            if ((a?.States?.Count ?? 0) != (b?.States?.Count ?? 0) || Reordered(a?.States, b?.States)) return true;
            if (a is { } moved && now.Any(n => ReferenceEquals(n.Value.Spec, moved.Spec)
                && !(old.TryGetValue(n.Key, out var there) && ReferenceEquals(there.Spec, moved.Spec)))) return true;
        }

        return false;
    }

    /// <summary>An edit changes one look; moving one changes the two that trade places.</summary>
    private static bool Reordered(IReadOnlyList<ControlState>? before, IReadOnlyList<ControlState>? after) =>
        before is not null && after is not null && before.Zip(after).Count(pair => !pair.First.Equals(pair.Second)) > 1;

    private static Dictionary<Place, Held> Places(Profile profile, HashSet<string> pages)
    {
        var places = new Dictionary<Place, Held>();
        AddKnobs(null, profile.Knobs);
        foreach (var page in profile.Pages.Where(p => pages.Contains(p.Id)))
        {
            foreach (var (id, key) in page.Keys ?? new Dictionary<string, KeySpec>())
            {
                places[new Place(page.Id, ControlKind.Key, id)] = new Held(key, key.States);
            }

            AddKnobs(page.Id, page.Knobs);
        }

        return places;

        void AddKnobs(string? page, IReadOnlyDictionary<string, KnobSpec>? knobs)
        {
            foreach (var (id, knob) in knobs ?? new Dictionary<string, KnobSpec>())
            {
                places[new Place(page, ControlKind.Knob, id)] = new Held(knob, knob.States);
            }
        }
    }
}
