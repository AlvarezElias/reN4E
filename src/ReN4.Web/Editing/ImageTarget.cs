using ReN4.Core.Model;

namespace ReN4.Web.Editing;

/// <summary>
/// The place whose image is being chosen: a key or a knob of a page, as it looks or in one of its states. It is taken when
/// the user chooses, so a slow copy can never land anywhere else.
/// </summary>
public sealed record ImageTarget(string PageId, ControlRef Control, int? StateIndex)
{
    /// <summary>What the panel is editing now, or null when it has no image of its own.</summary>
    public static ImageTarget? Of(EditorState state)
    {
        if (state.Selected is not { } selected || selected.Kind == ControlKind.Strip || state.CurrentPage is not { } page) return null;
        var target = new ImageTarget(page.Id, Owning(selected), null);
        if (!ControlParts.InState(state.Part)) return target;
        return target.States(state.Profile) is { Count: > 0 } states
            ? target with { StateIndex = Math.Clamp(state.StateIndex, 0, states.Count - 1) }
            : null;
    }

    /// <summary>For «Imagen aplicada a …».</summary>
    public string Label => Control.Kind == ControlKind.Key ? $"la tecla {Control.Id}" : $"la perilla {Control.Id}";

    /// <summary>The user is still on this control, and on this state while editing states.</summary>
    public bool IsOpenIn(EditorState state) =>
        state.Selected is { } selected && selected.Kind != ControlKind.Strip && Owning(selected) == Control
        && state.CurrentPage?.Id == PageId
        && (StateIndex is null || !ControlParts.InState(state.Part) || Of(state)?.StateIndex == StateIndex);

    public bool Exists(Profile profile) =>
        PageIndex(profile) >= 0 && (StateIndex is not { } index || States(profile) is { } states && index < states.Count);

    public IconSpec? Read(Profile profile)
    {
        var page = PageIndex(profile);
        if (page < 0) return null;
        if (StateIndex is { } index) return States(profile)?.ElementAtOrDefault(index).Icon;
        return Control.Kind == ControlKind.Key
            ? ProfileOps.GetKey(profile, page, Control.Id)?.Icon
            : EffectiveControls.Knob(profile, page, Control.Id)?.Icon;
    }

    public Profile Write(Profile profile, IconSpec? icon)
    {
        var page = PageIndex(profile);
        if (page < 0) return profile;
        var owner = EffectiveControls.OwnerIndex(profile, page, Control);
        if (StateIndex is { } index)
        {
            if (States(profile) is not { } states || index >= states.Count) return profile;
            var copy = states.ToArray();
            copy[index] = copy[index] with { Icon = icon };
            return ProfileOps.SetStates(profile, owner, Control, copy);
        }

        return Control.Kind == ControlKind.Key
            ? ProfileOps.UpdateKey(profile, owner, Control.Id, k => k with { Icon = icon })
            : ProfileOps.UpdateKnob(profile, owner, Control.Id, k => k with { Icon = icon });
    }

    /// <summary>A knob and the screen above it share their image.</summary>
    private static ControlRef Owning(ControlRef control) =>
        control.Kind == ControlKind.Zone ? new ControlRef(ControlKind.Knob, control.Id) : control;

    private IReadOnlyList<ControlState>? States(Profile profile)
    {
        var page = PageIndex(profile);
        if (page < 0) return null;
        return Control.Kind == ControlKind.Key
            ? ProfileOps.GetKey(profile, page, Control.Id)?.States
            : EffectiveControls.Knob(profile, page, Control.Id)?.States;
    }

    private int PageIndex(Profile profile)
    {
        for (var i = 0; i < profile.Pages.Count; i++)
        {
            if (profile.Pages[i].Id == PageId) return i;
        }

        return -1;
    }
}
