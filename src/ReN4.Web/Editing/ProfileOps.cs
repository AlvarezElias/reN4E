using ReN4.Core.Actions;
using ReN4.Core.Model;

namespace ReN4.Web.Editing;

/// <summary>
/// Pure edits over the immutable <see cref="Profile"/>. Each one returns the same instance when nothing changes
/// and tidies up behind itself: an emptied key, knob or style disappears from the JSON instead of staying as <c>{}</c>.
/// </summary>
public static class ProfileOps
{
    // ---- actions ----

    public static ProfileAction? GetAction(Profile profile, ActionPointer pointer)
    {
        if (Owner(profile, pointer.PageIndex) is not { } owner) return null;
        var action = ReadSlot(owner, pointer);
        foreach (var step in pointer.Steps)
        {
            if (action is not SequenceAction { Steps: { } steps } || step < 0 || step >= steps.Count) return null;
            action = steps[step];
        }

        return action;
    }

    /// <summary>Replaces (or, with null, clears) the action at <paramref name="pointer"/>. A missing target leaves the profile as is.</summary>
    public static Profile SetAction(Profile profile, ActionPointer pointer, ProfileAction? action)
    {
        if (Owner(profile, pointer.PageIndex) is not { } page) return profile;
        var root = ReadSlot(page, pointer);
        var replaced = pointer.IsRoot ? action : ReplaceStep(root, pointer.Steps, 0, action);
        if (ReferenceEquals(replaced, root)) return profile;
        if (pointer.StateIndex is { } index)
        {
            var states = States(page, pointer.Control);
            if (states is null || index < 0 || index >= states.Count) return profile;
            var copy = states.ToArray();
            copy[index] = copy[index] with { OnPress = replaced };
            return SetStates(profile, pointer.PageIndex, pointer.Control, copy);
        }
        var updated = UpdatePage(profile, pointer.PageIndex, p => WriteSlot(p, pointer.Control, pointer.Slot, replaced));
        return pointer.Control.Kind switch
        {
            ControlKind.Knob => KeepBlankKnob(profile, updated, pointer.PageIndex, pointer.Control.Id),
            ControlKind.Zone => KeepBlankZone(profile, updated, pointer.PageIndex, pointer.Control.Id),
            _ => updated,
        };
    }

    private static ProfileAction? ReplaceStep(ProfileAction? current, IReadOnlyList<int> path, int depth, ProfileAction? replacement)
    {
        if (current is not SequenceAction { Steps: { } steps } sequence || path[depth] < 0 || path[depth] >= steps.Count) return current;
        var index = path[depth];
        var list = steps.ToList();
        if (depth == path.Count - 1)
        {
            if (replacement is null) list.RemoveAt(index);
            else list[index] = replacement;
        }
        else
        {
            var inner = ReplaceStep(list[index], path, depth + 1, replacement);
            if (ReferenceEquals(inner, list[index])) return current;
            list[index] = inner!;
        }

        return sequence with { Steps = list };
    }

    /// <summary>Appends a step to the sequence at <paramref name="pointer"/>.</summary>
    public static Profile AddStep(Profile profile, ActionPointer pointer, ProfileAction step, int? at = null) =>
        EditSequence(profile, pointer, steps =>
        {
            var index = Math.Clamp(at ?? steps.Count, 0, steps.Count);
            steps.Insert(index, step);
        });

    public static Profile RemoveStep(Profile profile, ActionPointer pointer, int index) =>
        EditSequence(profile, pointer, steps =>
        {
            if (index >= 0 && index < steps.Count) steps.RemoveAt(index);
        });

    public static Profile MoveStep(Profile profile, ActionPointer pointer, int index, int delta) =>
        EditSequence(profile, pointer, steps =>
        {
            var target = index + delta;
            if (index < 0 || index >= steps.Count || target < 0 || target >= steps.Count) return;
            (steps[index], steps[target]) = (steps[target], steps[index]);
        });

    private static Profile EditSequence(Profile profile, ActionPointer pointer, Action<List<ProfileAction>> edit)
    {
        if (GetAction(profile, pointer) is not SequenceAction sequence) return profile;
        var before = sequence.Steps ?? [];
        var steps = before.ToList();
        edit(steps);
        if (steps.Count == before.Count && steps.Zip(before).All(pair => ReferenceEquals(pair.First, pair.Second))) return profile;
        return SetAction(profile, pointer, sequence with { Steps = steps });
    }

    private static IReadOnlyList<ControlState>? States(Page page, ControlRef control) => control.Kind switch
    {
        ControlKind.Key => page.Keys?.GetValueOrDefault(control.Id)?.States,
        ControlKind.Knob => page.Knobs?.GetValueOrDefault(control.Id)?.States,
        _ => null,
    };

    public static Profile SetStates(Profile profile, int owner, ControlRef control, IReadOnlyList<ControlState>? states) =>
        control.Kind switch
        {
            ControlKind.Key => UpdateKey(profile, owner, control.Id, k => k with { States = states, StateSource = states is null ? null : k.StateSource }),
            ControlKind.Knob => UpdateKnob(profile, owner, control.Id, k => k with { States = states, StateSource = states is null ? null : k.StateSource }),
            _ => profile,
        };

    public static Profile SetStateSource(Profile profile, int owner, ControlRef control, StateSource? source)
    {
        var states = Owner(profile, owner) is { } page ? States(page, control) : null;
        if (source is not null && states is { Count: > 2 }) return profile;
        if (source is not null && states is not { Count: 2 })
            profile = SetStates(profile, owner, control, [states?.FirstOrDefault() ?? new(), new()]);
        return control.Kind switch
        {
            ControlKind.Key => UpdateKey(profile, owner, control.Id, k => k with { StateSource = source }),
            ControlKind.Knob => UpdateKnob(profile, owner, control.Id, k => k with { StateSource = source }),
            _ => profile,
        };
    }

    private static ProfileAction? ReadSlot(Page page, ActionPointer pointer) =>
        pointer.StateIndex is { } index ? States(page, pointer.Control)?.ElementAtOrDefault(index).OnPress
            : ReadSlot(page, pointer.Control, pointer.Slot);

    private static ProfileAction? ReadSlot(Page page, ControlRef control, string slot) => control.Kind switch
    {
        ControlKind.Key => page.Keys?.GetValueOrDefault(control.Id) is { } key
            ? slot switch { "onPress" => key.OnPress, "onLongPress" => key.OnLongPress, "onRelease" => key.OnRelease, _ => null }
            : null,
        ControlKind.Knob => page.Knobs?.GetValueOrDefault(control.Id) is { } knob
            ? slot switch { "onRotateLeft" => knob.OnRotateLeft, "onRotateRight" => knob.OnRotateRight, "onPress" => knob.OnPress, _ => null }
            : null,
        ControlKind.Zone => page.Strip?.Zones?.GetValueOrDefault(control.Id)?.OnTap,
        _ => slot switch { "onSwipeLeft" => page.Strip?.OnSwipeLeft, "onSwipeRight" => page.Strip?.OnSwipeRight, _ => null },
    };

    private static Page WriteSlot(Page page, ControlRef control, string slot, ProfileAction? action) => control.Kind switch
    {
        ControlKind.Key => UpdateKey(page, control.Id, k => slot switch
        {
            "onPress" => k with { OnPress = action },
            "onLongPress" => k with { OnLongPress = action },
            "onRelease" => k with { OnRelease = action },
            _ => k,
        }),
        ControlKind.Knob => UpdateKnob(page, control.Id, k => slot switch
        {
            "onRotateLeft" => k with { OnRotateLeft = action },
            "onRotateRight" => k with { OnRotateRight = action },
            "onPress" => k with { OnPress = action },
            _ => k,
        }),
        ControlKind.Zone => UpdateZone(page, control.Id, _ => new ZoneSpec { OnTap = action }),
        _ => UpdateStrip(page, s => slot switch
        {
            "onSwipeLeft" => s with { OnSwipeLeft = action },
            "onSwipeRight" => s with { OnSwipeRight = action },
            _ => s,
        }),
    };

    // ---- controls ----

    /// <summary>
    /// The page at <paramref name="index"/> or, for <see cref="ActionPointer.CommonIndex"/>, a stand-in holding the
    /// knobs and strip shared by every page, so the same edits work on both.
    /// </summary>
    private static Page? Owner(Profile profile, int index) =>
        index == ActionPointer.CommonIndex ? new Page { Id = "", Knobs = profile.Knobs, Strip = profile.Strip }
        : index >= 0 && index < profile.Pages.Count ? profile.Pages[index]
        : null;

    public static Profile UpdatePage(Profile profile, int index, Func<Page, Page> edit)
    {
        if (Owner(profile, index) is not { } current) return profile;
        var page = edit(current);
        if (ReferenceEquals(page, current)) return profile;
        if (index == ActionPointer.CommonIndex) return profile with { Knobs = page.Knobs, Strip = page.Strip };
        var pages = profile.Pages.ToList();
        pages[index] = page;
        return profile with { Pages = pages };
    }

    public static Profile UpdateKey(Profile profile, int pageIndex, string coordinate, Func<KeySpec, KeySpec> edit) =>
        UpdatePage(profile, pageIndex, p => UpdateKey(p, coordinate, edit));

    /// <summary>
    /// Edits a knob of a page, or of the profile with <see cref="ActionPointer.CommonIndex"/>. A page knob that ends up
    /// empty stays as <c>{}</c> when the profile has one with that number: it means "blank here", not "use the common one".
    /// </summary>
    public static Profile UpdateKnob(Profile profile, int pageIndex, string id, Func<KnobSpec, KnobSpec> edit) =>
        KeepBlankKnob(profile, UpdatePage(profile, pageIndex, p => UpdateKnob(p, id, edit)), pageIndex, id);

    public static Profile UpdateZone(Profile profile, int pageIndex, string id, Func<ZoneSpec, ZoneSpec> edit) =>
        KeepBlankZone(profile, UpdatePage(profile, pageIndex, p => UpdateZone(p, id, edit)), pageIndex, id);

    private static Profile KeepBlankKnob(Profile before, Profile after, int pageIndex, string id) =>
        KeepBlankOverride(before, after, pageIndex, p => p.Knobs?.ContainsKey(id) == true, before.Knobs?.ContainsKey(id) == true,
            p => p with { Knobs = new Dictionary<string, KnobSpec>(p.Knobs ?? new Dictionary<string, KnobSpec>()) { [id] = new KnobSpec() } });

    private static Profile KeepBlankZone(Profile before, Profile after, int pageIndex, string id) =>
        KeepBlankOverride(before, after, pageIndex, p => p.Strip?.Zones?.ContainsKey(id) == true, before.Strip?.Zones?.ContainsKey(id) == true,
            p => UpdateStripKeepingEmpty(p, id));

    private static Page UpdateStripKeepingEmpty(Page page, string id)
    {
        var zones = new Dictionary<string, ZoneSpec>(page.Strip?.Zones ?? new Dictionary<string, ZoneSpec>()) { [id] = new ZoneSpec() };
        return page with { Strip = (page.Strip ?? new StripSpec()) with { Zones = zones } };
    }

    private static Profile KeepBlankOverride(
        Profile before, Profile after, int pageIndex, Func<Page, bool> has, bool commonHas, Func<Page, Page> restore)
    {
        if (pageIndex == ActionPointer.CommonIndex || !commonHas || pageIndex >= after.Pages.Count) return after;
        if (!has(before.Pages[pageIndex]) || has(after.Pages[pageIndex])) return after;
        return UpdatePage(after, pageIndex, restore);
    }

    // ---- common controls ----

    /// <summary>
    /// Moves a knob or zone of the page to the profile so every page uses it. Pages that define their own keep it.
    /// For the strip it moves both swipes.
    /// </summary>
    public static Profile MakeCommon(Profile profile, int pageIndex, ControlRef control)
    {
        if (pageIndex < 0 || pageIndex >= profile.Pages.Count) return profile;
        var page = profile.Pages[pageIndex];
        switch (control.Kind)
        {
            case ControlKind.Knob when page.Knobs?.GetValueOrDefault(control.Id) is { } knob:
            {
                var common = new Dictionary<string, KnobSpec>(profile.Knobs ?? new Dictionary<string, KnobSpec>()) { [control.Id] = knob };
                var without = UpdatePage(profile, pageIndex, p => p with { Knobs = Without(p.Knobs, control.Id) });
                return without with { Knobs = common };
            }
            case ControlKind.Zone when page.Strip?.Zones?.GetValueOrDefault(control.Id) is { } zone:
            {
                var commonStrip = profile.Strip ?? new StripSpec();
                var zones = new Dictionary<string, ZoneSpec>(commonStrip.Zones ?? new Dictionary<string, ZoneSpec>()) { [control.Id] = zone };
                var without = UpdatePage(profile, pageIndex, p => UpdateStrip(p, s => s with { Zones = Without(s.Zones, control.Id) }));
                return without with { Strip = commonStrip with { Zones = zones } };
            }
            case ControlKind.Strip when page.Strip is { } strip && (strip.OnSwipeLeft is not null || strip.OnSwipeRight is not null):
            {
                var commonStrip = profile.Strip ?? new StripSpec();
                commonStrip = commonStrip with
                {
                    OnSwipeLeft = strip.OnSwipeLeft ?? commonStrip.OnSwipeLeft,
                    OnSwipeRight = strip.OnSwipeRight ?? commonStrip.OnSwipeRight,
                };
                var without = UpdatePage(profile, pageIndex, p => UpdateStrip(p, s => s with { OnSwipeLeft = null, OnSwipeRight = null }));
                return without with { Strip = commonStrip };
            }
            default:
                return profile;
        }
    }

    /// <summary>"Use the common one": drops the page's own version of the control, including a blank <c>{}</c>.</summary>
    public static Profile UseCommon(Profile profile, int pageIndex, ControlRef control)
    {
        if (!EffectiveControls.PageDefines(profile, pageIndex, control)) return profile;
        return control.Kind switch
        {
            ControlKind.Knob => UpdatePage(profile, pageIndex, p => p with { Knobs = Without(p.Knobs, control.Id) }),
            ControlKind.Zone => UpdatePage(profile, pageIndex, p => UpdateStrip(p, s => s with { Zones = Without(s.Zones, control.Id) })),
            ControlKind.Strip => UpdatePage(profile, pageIndex, p => UpdateStrip(p, s => s with { OnSwipeLeft = null, OnSwipeRight = null })),
            _ => profile,
        };
    }

    /// <summary>"Only on this page": gives the page its own copy of the common control, to edit apart from the rest.</summary>
    public static Profile MakeLocal(Profile profile, int pageIndex, ControlRef control)
    {
        if (pageIndex < 0 || pageIndex >= profile.Pages.Count) return profile;
        return control.Kind switch
        {
            ControlKind.Knob when profile.Knobs?.GetValueOrDefault(control.Id) is { } knob =>
                UpdatePage(profile, pageIndex, p => p.Knobs?.ContainsKey(control.Id) == true
                    ? p
                    : p with { Knobs = new Dictionary<string, KnobSpec>(p.Knobs ?? new Dictionary<string, KnobSpec>()) { [control.Id] = knob } }),
            ControlKind.Zone when profile.Strip?.Zones?.GetValueOrDefault(control.Id) is { } zone =>
                UpdatePage(profile, pageIndex, p => p.Strip?.Zones?.ContainsKey(control.Id) == true
                    ? p
                    : p with
                    {
                        Strip = (p.Strip ?? new StripSpec()) with
                        {
                            Zones = new Dictionary<string, ZoneSpec>(p.Strip?.Zones ?? new Dictionary<string, ZoneSpec>()) { [control.Id] = zone },
                        },
                    }),
            ControlKind.Strip when profile.Strip is { } common =>
                UpdatePage(profile, pageIndex, p => UpdateStrip(p, s => s with
                {
                    OnSwipeLeft = s.OnSwipeLeft ?? common.OnSwipeLeft,
                    OnSwipeRight = s.OnSwipeRight ?? common.OnSwipeRight,
                })),
            _ => profile,
        };
    }

    /// <summary>Leaves the common knob or zone empty on this page by defining it as <c>{}</c>.</summary>
    public static Profile BlankHere(Profile profile, int pageIndex, ControlRef control)
    {
        if (pageIndex < 0 || pageIndex >= profile.Pages.Count) return profile;
        return control.Kind switch
        {
            ControlKind.Knob when profile.Knobs?.ContainsKey(control.Id) == true =>
                UpdatePage(profile, pageIndex, p => p with
                {
                    Knobs = new Dictionary<string, KnobSpec>(p.Knobs ?? new Dictionary<string, KnobSpec>()) { [control.Id] = new KnobSpec() },
                }),
            ControlKind.Zone when profile.Strip?.Zones?.ContainsKey(control.Id) == true =>
                UpdatePage(profile, pageIndex, p => UpdateStripKeepingEmpty(p, control.Id)),
            _ => profile,
        };
    }

    private static Dictionary<string, T>? Without<T>(IReadOnlyDictionary<string, T>? map, string key)
    {
        if (map is null) return null;
        var copy = new Dictionary<string, T>(map);
        copy.Remove(key);
        return copy.Count == 0 ? null : copy;
    }

    public static Page UpdateKey(Page page, string coordinate, Func<KeySpec, KeySpec> edit) =>
        UpdateMap(page, page.Keys, coordinate, edit, KeyIsEmpty, (p, map) => p with { Keys = map });

    public static Page UpdateKnob(Page page, string id, Func<KnobSpec, KnobSpec> edit) =>
        UpdateMap(page, page.Knobs, id, edit, KnobIsEmpty, (p, map) => p with { Knobs = map });

    public static Page UpdateZone(Page page, string id, Func<ZoneSpec, ZoneSpec> edit) =>
        UpdateStrip(page, strip => UpdateMap(strip, strip.Zones, id, edit, z => z.OnTap is null, (s, map) => s with { Zones = map }));

    public static Page UpdateStrip(Page page, Func<StripSpec, StripSpec> edit)
    {
        var current = page.Strip ?? new StripSpec();
        var updated = edit(current);
        if (ReferenceEquals(updated, current)) return page;
        return page with { Strip = StripIsEmpty(updated) ? null : updated };
    }

    private static TOwner UpdateMap<TOwner, TValue>(
        TOwner owner,
        IReadOnlyDictionary<string, TValue>? map,
        string key,
        Func<TValue, TValue> edit,
        Func<TValue, bool> isEmpty,
        Func<TOwner, IReadOnlyDictionary<string, TValue>?, TOwner> assign)
        where TValue : class, new()
    {
        var existing = map?.GetValueOrDefault(key);
        var updated = edit(existing ?? new TValue());
        if (existing is not null && (ReferenceEquals(updated, existing) || updated.Equals(existing))) return owner;
        var copy = map is null ? new Dictionary<string, TValue>() : new Dictionary<string, TValue>(map);
        if (isEmpty(updated))
        {
            if (!copy.Remove(key)) return owner;
        }
        else
        {
            copy[key] = updated;
        }

        return assign(owner, copy.Count == 0 ? null : copy);
    }

    public static bool KeyIsEmpty(KeySpec k) =>
        k.StateSource is null && k.States is null && k.Title is null && k.Icon is null && k.Style is null && k.OnPress is null && k.OnRelease is null && k.OnLongPress is null;

    public static bool KnobIsEmpty(KnobSpec k) =>
        k.StateSource is null && k.States is null && k.Title is null && k.Icon is null && k.OnPress is null && k.OnRotateLeft is null && k.OnRotateRight is null;

    private static bool StripIsEmpty(StripSpec s) =>
        s.Zones is null && s.OnSwipeLeft is null && s.OnSwipeRight is null;

    public static bool StyleIsEmpty(KeyStyle s) =>
        s.Background is null && s.TitleColor is null && s.TitleSize is null && s.TitlePosition is null && s.ShowTitle is null;

    public static bool IconIsEmpty(IconSpec i) => i.File is null && i.GiphyId is null && i.Fit is null && i.MaxFps is null;

    /// <summary>Text fields send an empty string when cleared; the JSON should simply not have the property.</summary>
    public static string? NullIfEmpty(string? text) => string.IsNullOrEmpty(text) ? null : text;

    public static KeyStyle? TidyStyle(KeyStyle? style) => style is null || StyleIsEmpty(style) ? null : style;

    public static IconSpec? TidyIcon(IconSpec? icon) => icon is null || IconIsEmpty(icon) ? null : icon;

    // ---- keys across the panel ----

    /// <summary>Swaps two keys (or moves one onto an empty spot).</summary>
    public static Profile SwapKeys(Profile profile, int pageIndex, string from, string to)
    {
        if (from == to || pageIndex < 0 || pageIndex >= profile.Pages.Count) return profile;
        var keys = profile.Pages[pageIndex].Keys;
        var a = keys?.GetValueOrDefault(from);
        var b = keys?.GetValueOrDefault(to);
        if (a is null && b is null) return profile;
        return UpdatePage(profile, pageIndex, page =>
        {
            var copy = new Dictionary<string, KeySpec>(page.Keys ?? new Dictionary<string, KeySpec>());
            Place(copy, to, a);
            Place(copy, from, b);
            return page with { Keys = copy.Count == 0 ? null : copy };
        });

        static void Place(Dictionary<string, KeySpec> map, string key, KeySpec? value)
        {
            if (value is null) map.Remove(key);
            else map[key] = value;
        }
    }

    public static KeySpec? GetKey(Profile profile, int pageIndex, string coordinate) =>
        pageIndex >= 0 && pageIndex < profile.Pages.Count ? profile.Pages[pageIndex].Keys?.GetValueOrDefault(coordinate) : null;

    public static Profile SetKey(Profile profile, int pageIndex, string coordinate, KeySpec? spec) =>
        UpdateKey(profile, pageIndex, coordinate, _ => spec ?? new KeySpec());

    // ---- pages ----

    public static Profile AddPage(Profile profile, string name)
    {
        var id = IdGenerator.Unique(IdGenerator.Slug(name, "pagina"), profile.Pages.Select(p => p.Id));
        return profile with { Pages = [.. profile.Pages, new Page { Id = id, Name = name }] };
    }

    public static Profile DuplicatePage(Profile profile, int index)
    {
        if (index < 0 || index >= profile.Pages.Count) return profile;
        var source = profile.Pages[index];
        var name = (source.Name ?? source.Id) + " (copia)";
        var id = IdGenerator.Unique(IdGenerator.Slug(name, "pagina"), profile.Pages.Select(p => p.Id));
        var pages = profile.Pages.ToList();
        pages.Insert(index + 1, source with { Id = id, Name = name });
        return profile with { Pages = pages };
    }

    public static Profile RenamePage(Profile profile, int index, string name) =>
        UpdatePage(profile, index, p => (p.Name ?? "") == name ? p : p with { Name = NullIfEmpty(name) });

    public static Profile MovePage(Profile profile, int index, int delta)
    {
        var target = index + delta;
        if (index < 0 || index >= profile.Pages.Count || target < 0 || target >= profile.Pages.Count) return profile;
        var pages = profile.Pages.ToList();
        var page = pages[index];
        pages.RemoveAt(index);
        pages.Insert(target, page);
        return profile with { Pages = pages };
    }

    public static Profile RemovePage(Profile profile, int index)
    {
        if (index < 0 || index >= profile.Pages.Count || profile.Pages.Count <= 1) return profile;
        var pages = profile.Pages.ToList();
        pages.RemoveAt(index);
        return profile with { Pages = pages };
    }

    // ---- profile ----

    public static Profile SetName(Profile profile, string name) => profile.Name == name ? profile : profile with { Name = name };

    public static Profile SetActivateApps(Profile profile, IReadOnlyList<string> apps) =>
        profile with { ActivateWhen = apps.Count == 0 ? null : new ActivateWhen { Apps = apps } };

    public static Profile SetVariables(Profile profile, IEnumerable<KeyValuePair<string, string>> variables)
    {
        var map = new Dictionary<string, string>();
        foreach (var (name, value) in variables) map[name] = value;
        return profile with { Variables = map.Count == 0 ? null : map };
    }
}

/// <summary>Ids for pages and profiles: lowercase, digits, dash and underscore, like the validator wants.</summary>
public static class IdGenerator
{
    public static string Slug(string? text, string fallback)
    {
        var builder = new System.Text.StringBuilder();
        foreach (var c in (text ?? "").Select(Unaccent))
        {
            if (char.IsAsciiLetter(c)) builder.Append(char.ToLowerInvariant(c));
            else if (char.IsAsciiDigit(c)) builder.Append(c);
            else if (c is ' ' or '-' or '_' && builder.Length > 0 && builder[^1] != '-') builder.Append('-');
        }

        var slug = builder.ToString().Trim('-');
        if (slug.Length > 48) slug = slug[..48].Trim('-');
        return slug.Length == 0 ? fallback : slug;
    }

    // Done by hand: normalization is not available with invariant globalization.
    internal static char Unaccent(char c) => char.ToLowerInvariant(c) switch
    {
        'á' or 'à' or 'ä' or 'â' => 'a',
        'é' or 'è' or 'ë' or 'ê' => 'e',
        'í' or 'ì' or 'ï' or 'î' => 'i',
        'ó' or 'ò' or 'ö' or 'ô' => 'o',
        'ú' or 'ù' or 'ü' or 'û' => 'u',
        'ñ' => 'n',
        'ç' => 'c',
        _ => c,
    };

    public static string Unique(string desired, IEnumerable<string> taken)
    {
        var used = new HashSet<string>(taken, StringComparer.Ordinal);
        if (!used.Contains(desired)) return desired;
        for (var n = 2; ; n++)
        {
            var candidate = $"{desired}-{n}";
            if (!used.Contains(candidate)) return candidate;
        }
    }
}
