using ReN4.Core.Actions;
using ReN4.Core.Model;
using ReN4.Core.Validation;

namespace ReN4.Web.Editing;

/// <summary>
/// A profile shown on the virtual N4E without being open in the editor: a template, or JSON about to be imported.
/// It never follows the real device.
/// </summary>
/// <param name="Pending">JSON Pointers of the actions that still need approval.</param>
public sealed record DeckPreview(EditorState State, Func<string, string> AssetUrl, IReadOnlyList<string> Pending)
{
    public bool IsPending(ControlRef control)
    {
        var common = EffectiveControls.IsCommon(State.Profile, State.PageIndex, control);
        var prefix = IssueIndex.ControlPointer(common ? ActionPointer.CommonIndex : State.PageIndex, control) + "/";
        return Pending.Any(path => path.StartsWith(prefix, StringComparison.Ordinal));
    }

    public string? ScreenImageUrl(KeyPreview? screen) =>
        screen?.IconFile is { Length: > 0 } file && ProfileValidator.IsSafeRelativePath(file) ? AssetUrl(file) : null;

    /// <summary>
    /// What the chosen control does on the current page, slot by slot: its own actions or the ones it takes from the
    /// profile. A zone without its own action does what pressing its knob does.
    /// </summary>
    public IReadOnlyList<ActionDetail> Describe(ControlRef control)
    {
        if (State.CurrentPage is not { } page) return [];
        var actions = control.Kind switch
        {
            ControlKind.Key when page.Keys?.GetValueOrDefault(control.Id) is { } key =>
                [("onPress", key.OnPress ?? FirstPress(key.States)), ("onLongPress", key.OnLongPress), ("onRelease", key.OnRelease)],
            ControlKind.Knob when EffectiveControls.Knob(State.Profile, State.PageIndex, control.Id) is { } knob =>
                [("onRotateLeft", knob.OnRotateLeft), ("onRotateRight", knob.OnRotateRight), ("onPress", knob.OnPress ?? FirstPress(knob.States))],
            ControlKind.Zone => [("onTap", ProfileControls.Zone(State.Profile, page, control.Id)?.Value.OnTap
                ?? ProfileControls.Knob(State.Profile, page, control.Id)?.Value.OnPress)],
            ControlKind.Strip =>
                [("onSwipeLeft", ProfileControls.Swipe(State.Profile, page, true)?.Value), ("onSwipeRight", ProfileControls.Swipe(State.Profile, page, false)?.Value)],
            _ => Array.Empty<(string Slot, ProfileAction? Action)>(),
        };
        return [.. actions.Where(a => a.Action is not null).Select(a => new ActionDetail(ControlRef.SlotLabel(a.Slot), ActionDescriber.Title(a.Action)))];
    }

    /// <summary>Where an action is, in words: <c>Inicio · Tecla 1,5 (Spotify)</c>.</summary>
    public string Locate(string pointer)
    {
        var at = PointerLocation.Parse(pointer);
        if (at.Control is not { } control) return State.Profile.Name;
        var page = at.PageIndex is { } index && index >= 0 && index < State.Profile.Pages.Count ? State.Profile.Pages[index] : null;
        var title = control.Kind switch
        {
            ControlKind.Key => page?.Keys?.GetValueOrDefault(control.Id)?.Title,
            ControlKind.Knob => (page?.Knobs ?? State.Profile.Knobs)?.GetValueOrDefault(control.Id)?.Title,
            _ => null,
        };
        return (page is null ? "Todas las páginas" : page.Name ?? page.Id) + " · " + control.Label
            + (string.IsNullOrWhiteSpace(title) ? "" : $" ({title.ReplaceLineEndings(" ")})");
    }

    private static ProfileAction? FirstPress(IReadOnlyList<ControlState>? states) => states is { Count: > 0 } ? states[0].OnPress : null;
}
