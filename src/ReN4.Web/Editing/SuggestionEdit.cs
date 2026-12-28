using ReN4.Core.Model;

namespace ReN4.Web.Editing;

/// <summary>Puts what was picked in the search on a control. It is one edit, so one step to undo.</summary>
public static class SuggestionEdit
{
    private const string Press = "onPress", Left = "onRotateLeft", Right = "onRotateRight";

    /// <param name="main">The key, or the knob also when its screen is the one selected.</param>
    /// <param name="pointer">The slot being filled; a choice for turning ignores it.</param>
    public static Profile SetActions(Profile profile, int page, ControlRef main, ActionPointer pointer, ActionSuggestion item)
    {
        if (item.Turn is not { } turn) return ProfileOps.SetAction(profile, pointer, item.Action);

        ActionPointer At(string slot) => ActionPointer.Of(EffectiveControls.OwnerIndex(profile, page, main, slot), main, slot);
        var result = ProfileOps.SetAction(profile, At(Left), turn.Left);
        result = ProfileOps.SetAction(result, At(Right), turn.Right);
        return item.Action is null ? result : ProfileOps.SetAction(result, At(Press), item.Action);
    }

    /// <summary>What the knob does now, so a combination can say what it would replace.</summary>
    public static KnobUse Use(Profile profile, int page, ControlRef knob)
    {
        Core.Actions.ProfileAction? At(string slot) =>
            ProfileOps.GetAction(profile, ActionPointer.Of(EffectiveControls.OwnerIndex(profile, page, knob, slot), knob, slot));
        var states = EffectiveControls.Knob(profile, page, knob.Id)?.States;
        return new(At(Left), At(Right), At(Press)) { StatesOwnPress = states?.Any(s => s.OnPress is not null) == true };
    }
}
