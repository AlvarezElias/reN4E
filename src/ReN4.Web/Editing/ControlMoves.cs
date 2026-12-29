using ReN4.Core.Model;

namespace ReN4.Web.Editing;

public enum DropKind
{
    Move,
    Swap,
    Copy,
}

/// <summary>What letting go would do, and the words that say it before it happens.</summary>
public sealed record DropPlan
{
    public required Spot From { get; init; }
    public required Spot To { get; init; }
    public required string Verb { get; init; }

    /// <summary>Nothing happens: <see cref="Verb"/> says why.</summary>
    public bool Refused { get; init; }

    public DropKind Kind { get; init; }

    /// <summary>It changes the controls shared by every page, not this page's own.</summary>
    public bool Everywhere { get; init; }

    public ControlContent? Content { get; init; }

    /// <summary>What the destination holds now. Null when it is empty.</summary>
    public ControlContent? There { get; init; }
}

/// <summary>
/// Moving, swapping, copying, pasting and clearing keys and dials, also between pages and with the dials every page
/// shares. A dial is common when the page shows the profile's one as it is. Two common dials (or a common one and an
/// empty place) change for every page; anything mixed changes only the pages involved. What a page did with a common
/// dial (its own version of it, or an empty <c>{}</c>) travels with that dial.
/// </summary>
public static class ControlMoves
{
    private enum DialScope
    {
        /// <summary>Empty on every page.</summary>
        Free,

        /// <summary>The page shows the profile's dial as it is.</summary>
        Shared,

        /// <summary>The page has its own, or hides the common one.</summary>
        Local,
    }

    private static readonly ControlContent Nothing = new(null, null, null);

    public static ControlContent? Read(Profile profile, Spot at)
    {
        if (at.Page < 0 || at.Page >= profile.Pages.Count) return null;
        if (at.IsKey) return ProfileOps.GetKey(profile, at.Page, at.Control.Id) is { } key ? new ControlContent(key, null, null) : null;
        var page = profile.Pages[at.Page];
        var knob = ProfileControls.Knob(profile, page, at.Control.Id)?.Value;
        var zone = ProfileControls.Zone(profile, page, at.Control.Id)?.Value;
        if (knob is not null && ProfileOps.KnobIsEmpty(knob)) knob = null;
        if (zone is { OnTap: null }) zone = null;
        return knob is null && zone is null ? null : new ControlContent(null, knob, zone);
    }

    /// <summary>The dial on this page is the one every page shares.</summary>
    public static bool IsShared(Profile profile, Spot at) =>
        !at.IsKey && at.Page >= 0 && at.Page < profile.Pages.Count && Scope(profile, at) == DialScope.Shared;

    public static bool CanPaste(Spot at, ControlContent? clip) =>
        clip is not null && at.Control.Kind is ControlKind.Key or ControlKind.Knob && clip.IsKey == at.IsKey;

    /// <summary>The same place on that page when it is empty, or else the first empty one. Null when the page is full.</summary>
    public static Spot? FreeSlot(Profile profile, int page, ControlRef control)
    {
        var same = new Spot(page, control);
        var all = same.IsKey ? ControlRef.AllKeys() : Enumerable.Range(1, DeckItems.Dials).Select(ControlRef.Knob);
        foreach (var spot in all.Select(c => new Spot(page, c)).Prepend(same))
        {
            if (Read(profile, spot) is null) return spot;
        }

        return null;
    }

    public static string PageName(Profile profile, int page) => profile.Pages[page].Name ?? profile.Pages[page].Id;

    // ---- drag and drop ----

    /// <summary>What dropping on a control would do. Null when it would do nothing and there is nothing to say.</summary>
    public static DropPlan? Plan(Profile profile, Spot from, Spot to, bool copy)
    {
        if (from.IsKey != to.IsKey || from == to || to.Page < 0 || to.Page >= profile.Pages.Count) return null;
        if (to.Control.Kind is not (ControlKind.Key or ControlKind.Knob)) return null;
        if (Read(profile, from) is not { } content) return null;

        var fromShared = IsShared(profile, from);
        var toScope = from.IsKey ? DialScope.Local : Scope(profile, to);
        var onlyHere = false;
        if (fromShared && from.Page != to.Page)
        {
            var here = @from with { Page = to.Page };
            if (from.Control == to.Control && toScope == DialScope.Shared)
                return new DropPlan { From = from, To = to, Refused = true, Verb = "Ya está en todas las páginas" };
            // The common dial is on the destination's page too: the drag is about that page.
            if (IsShared(profile, here)) from = here;
            // The page has its own in that place, or hides the common one. Moving the common one would take that along,
            // so something else would show up: the page can only receive a copy, and over nothing unless asked.
            else if (!copy)
            {
                if (Read(profile, to) is not null)
                {
                    var why = $"Acá la perilla {from.Control.Id} no es la común: apretá ⌥ para copiar";
                    return new DropPlan { From = from, To = to, Refused = true, Verb = why };
                }

                copy = onlyHere = true;
            }

            if (from == to) return null;
        }

        var everywhere = fromShared && toScope != DialScope.Local && !onlyHere;
        var there = Read(profile, to);
        var kind = copy ? DropKind.Copy : there is null ? DropKind.Move : DropKind.Swap;
        var verb = kind switch
        {
            DropKind.Copy => there is null ? "Copiar acá" : "Copiar y reemplazar",
            DropKind.Move => "Mover acá",
            _ => $"Intercambiar con «{there!.Name}»",
        };
        if (everywhere) verb += " en todas las páginas";
        else if (!from.IsKey && (toScope == DialScope.Shared || HasInherited(profile, from)))
            verb += from.Page == to.Page ? " solo en esta página" : ", sin cambiar la común";

        return new DropPlan { From = from, To = to, Kind = kind, Everywhere = everywhere, Content = content, There = there, Verb = verb };
    }

    /// <summary>Dropping on a page's tab: the same place there or the first free one.</summary>
    public static DropPlan? PlanOnPage(Profile profile, Spot from, int page, bool copy)
    {
        if (page == from.Page || page < 0 || page >= profile.Pages.Count || Read(profile, from) is null) return null;
        var name = PageName(profile, page);
        if (IsShared(profile, from))
        {
            var here = @from with { Page = page };
            var why = IsShared(profile, here)
                ? "Ya está en todas las páginas"
                : $"En {name} la perilla {from.Control.Id} no es la común: esperá para abrirla";
            return new DropPlan { From = from, To = here, Refused = true, Verb = why };
        }
        if (FreeSlot(profile, page, from.Control) is not { } free)
            return new DropPlan { From = from, To = @from with { Page = page }, Refused = true, Verb = $"{name} está llena: esperá para abrirla" };
        return Plan(profile, from, free, copy) is { } plan
            ? plan with { Verb = $"{(copy ? "Copiar" : "Mover")} a {name}, {free.ShortWhere}" }
            : null;
    }

    public static Profile Apply(Profile profile, DropPlan plan)
    {
        if (plan.Refused || plan.Content is not { } content) return profile;
        var (from, to) = (plan.From, plan.To);
        if (plan.Everywhere)
        {
            return plan.Kind switch
            {
                DropKind.Copy => SetCommon(profile, to.Control.Id, content),
                DropKind.Swap => SwapCommon(profile, from.Control.Id, to.Control.Id),
                _ => MoveCommon(profile, from.Control.Id, to.Control.Id),
            };
        }

        var result = Write(profile, to, content);
        return plan.Kind switch
        {
            DropKind.Copy => result,
            DropKind.Swap => Write(result, from, plan.There!),
            _ => Vacate(result, from, HasInherited(profile, from)),
        };
    }

    /// <summary>Pages whose own control at that place keeps them from seeing what every page got there.</summary>
    public static IReadOnlyList<int> PagesKeepingOwn(Profile before, DropPlan plan) =>
        plan is { Everywhere: true, Kind: not DropKind.Swap }
            ? [.. Enumerable.Range(0, before.Pages.Count).Where(i => Touches(before, i, plan.To.Control.Id))]
            : [];

    // ---- paste, duplicate and clear ----

    public static Profile Paste(Profile profile, Spot at, ControlContent clip) =>
        !CanPaste(at, clip) ? profile
        : IsShared(profile, at) ? SetCommon(profile, at.Control.Id, clip)
        : Write(profile, at, clip);

    /// <summary>A copy of what is at <paramref name="from"/>, only for this page.</summary>
    public static Profile Duplicate(Profile profile, Spot from, Spot free) =>
        Read(profile, from) is { } content && Read(profile, free) is null ? Write(profile, free, content) : profile;

    public static Profile Clear(Profile profile, Spot at)
    {
        if (Read(profile, at) is null) return profile;
        if (at.IsKey) return SetKey(profile, at, null);
        var id = at.Control.Id;
        if (IsShared(profile, at)) return SetCommon(profile, id, Nothing);
        var page = profile.Pages[at.Page];
        var own = page.Knobs?.GetValueOrDefault(id) is { } knob && !ProfileOps.KnobIsEmpty(knob)
            || page.Strip?.Zones?.GetValueOrDefault(id) is { OnTap: not null };
        // Its own goes away and the common one shows again. With nothing of its own, the common one is hidden here.
        return own ? SetZone(SetKnob(profile, at.Page, id, null), at.Page, id, null) : Write(profile, at, Nothing);
    }

    // ---- the two levels ----

    private static KnobSpec? CommonKnob(Profile profile, string id) =>
        profile.Knobs?.GetValueOrDefault(id) is { } knob && !ProfileOps.KnobIsEmpty(knob) ? knob : null;

    private static ZoneSpec? CommonZone(Profile profile, string id) =>
        profile.Strip?.Zones?.GetValueOrDefault(id) is { OnTap: not null } zone ? zone : null;

    /// <summary>The page says something of its own about that dial. A <c>{}</c> with nothing to hide says nothing.</summary>
    private static bool Touches(Profile profile, int pageIndex, string id)
    {
        var page = profile.Pages[pageIndex];
        return page.Knobs?.GetValueOrDefault(id) is { } knob && (!ProfileOps.KnobIsEmpty(knob) || CommonKnob(profile, id) is not null)
            || page.Strip?.Zones?.GetValueOrDefault(id) is { } zone && (zone.OnTap is not null || CommonZone(profile, id) is not null);
    }

    private static DialScope Scope(Profile profile, Spot at) =>
        Touches(profile, at.Page, at.Control.Id) ? DialScope.Local
        : CommonKnob(profile, at.Control.Id) is not null || CommonZone(profile, at.Control.Id) is not null ? DialScope.Shared
        : DialScope.Free;

    /// <summary>Part of what the dial shows on this page comes from the profile.</summary>
    private static bool HasInherited(Profile profile, Spot at)
    {
        if (at.IsKey) return false;
        var page = profile.Pages[at.Page];
        var id = at.Control.Id;
        return page.Knobs?.ContainsKey(id) != true && CommonKnob(profile, id) is not null
            || page.Strip?.Zones?.ContainsKey(id) != true && CommonZone(profile, id) is not null;
    }

    // ---- page writes ----

    /// <summary>Makes the page show that content there, as its own.</summary>
    private static Profile Write(Profile profile, Spot at, ControlContent content)
    {
        if (at.IsKey) return SetKey(profile, at, content.Key);
        var id = at.Control.Id;
        var commonKnob = CommonKnob(profile, id);
        var commonZone = CommonZone(profile, id);
        // Nothing to hold when the common one already is it, and {} to hide a common one.
        var knob = content.Knob is null ? commonKnob is null ? null : new KnobSpec()
            : ReferenceEquals(content.Knob, commonKnob) ? null : content.Knob;
        var zone = content.Zone is null ? commonZone is null ? null : new ZoneSpec()
            : ReferenceEquals(content.Zone, commonZone) ? null : content.Zone;
        return SetZone(SetKnob(profile, at.Page, id, knob), at.Page, id, zone);
    }

    private static Profile Vacate(Profile profile, Spot at, bool inherited)
    {
        if (at.IsKey) return SetKey(profile, at, null);
        // A page that takes over a shared dial leaves it blank there, not shared again.
        if (inherited) return Write(profile, at, Nothing);
        return SetZone(SetKnob(profile, at.Page, at.Control.Id, null), at.Page, at.Control.Id, null);
    }

    private static Profile SetKey(Profile profile, Spot at, KeySpec? key) =>
        ProfileOps.SetKey(profile, at.Page, at.Control.Id, key);

    // ---- common writes ----

    private static Profile SetCommon(Profile profile, string id, ControlContent content)
    {
        // A {} only means something while the common part it hides exists, before and after.
        var keepKnobBlanks = CommonKnob(profile, id) is not null && content.Knob is not null;
        var keepZoneBlanks = CommonZone(profile, id) is not null && content.Zone is not null;
        profile = SetZone(SetKnob(profile, ActionPointer.CommonIndex, id, content.Knob), ActionPointer.CommonIndex, id, content.Zone);
        for (var i = 0; i < profile.Pages.Count; i++)
        {
            if (!keepKnobBlanks) profile = RemoveBlankKnob(profile, i, id);
            if (!keepZoneBlanks) profile = RemoveBlankZone(profile, i, id);
        }

        return profile;
    }

    private static Profile SwapCommon(Profile profile, string a, string b)
    {
        // The pages' versions of both dials trade places with them.
        foreach (var i in Enumerable.Range(0, profile.Pages.Count).Prepend(ActionPointer.CommonIndex))
        {
            var (knobA, zoneA) = Entries(profile, i, a);
            var (knobB, zoneB) = Entries(profile, i, b);
            profile = SetZone(SetKnob(profile, i, a, knobB), i, a, zoneB);
            profile = SetZone(SetKnob(profile, i, b, knobA), i, b, zoneA);
        }

        return profile;
    }

    private static Profile MoveCommon(Profile profile, string from, string to)
    {
        var (knob, zone) = (CommonKnob(profile, from), CommonZone(profile, from));
        for (var i = 0; i < profile.Pages.Count; i++)
        {
            profile = RemoveBlankZone(RemoveBlankKnob(profile, i, to), i, to);
            var (ownKnob, ownZone) = Entries(profile, i, to);
            if (ownKnob is null && ownZone is null)
            {
                // The page's version of the dial follows it.
                var (movedKnob, movedZone) = Entries(profile, i, from);
                profile = SetZone(SetKnob(profile, i, to, movedKnob), i, to, movedZone);
                profile = SetZone(SetKnob(profile, i, from, null), i, from, null);
            }
            else
            {
                profile = RemoveBlankZone(RemoveBlankKnob(profile, i, from), i, from);
            }
        }

        profile = SetZone(SetKnob(profile, ActionPointer.CommonIndex, from, null), ActionPointer.CommonIndex, from, null);
        return SetZone(SetKnob(profile, ActionPointer.CommonIndex, to, knob), ActionPointer.CommonIndex, to, zone);
    }

    private static (KnobSpec? Knob, ZoneSpec? Zone) Entries(Profile profile, int owner, string id)
    {
        var knobs = owner == ActionPointer.CommonIndex ? profile.Knobs : profile.Pages[owner].Knobs;
        var strip = owner == ActionPointer.CommonIndex ? profile.Strip : profile.Pages[owner].Strip;
        return (knobs?.GetValueOrDefault(id), strip?.Zones?.GetValueOrDefault(id));
    }

    private static Profile RemoveBlankKnob(Profile profile, int page, string id) =>
        Entries(profile, page, id).Knob is { } knob && ProfileOps.KnobIsEmpty(knob) ? SetKnob(profile, page, id, null) : profile;

    private static Profile RemoveBlankZone(Profile profile, int page, string id) =>
        Entries(profile, page, id).Zone is { OnTap: null } ? SetZone(profile, page, id, null) : profile;

    /// <summary>Sets or removes one knob of a page, or of the profile with <see cref="ActionPointer.CommonIndex"/>.</summary>
    private static Profile SetKnob(Profile profile, int owner, string id, KnobSpec? knob) =>
        Equals(Entries(profile, owner, id).Knob, knob)
            ? profile
            : ProfileOps.UpdatePage(profile, owner, page => page with { Knobs = With(page.Knobs, id, knob) });

    private static Profile SetZone(Profile profile, int owner, string id, ZoneSpec? zone) =>
        Equals(Entries(profile, owner, id).Zone, zone)
            ? profile
            : ProfileOps.UpdatePage(profile, owner, page => ProfileOps.UpdateStrip(page, s => s with { Zones = With(s.Zones, id, zone) }));

    private static Dictionary<string, T>? With<T>(IReadOnlyDictionary<string, T>? map, string id, T? value)
        where T : class
    {
        var copy = map is null ? [] : new Dictionary<string, T>(map);
        if (value is null) copy.Remove(id);
        else copy[id] = value;
        return copy.Count == 0 ? null : copy;
    }
}
