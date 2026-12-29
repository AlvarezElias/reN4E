namespace ReN4.Web.Editing;

/// <summary>What the browser knows when a key of the replica is pressed.</summary>
/// <param name="Key"><c>copy</c>, <c>paste</c>, <c>duplicate</c>, <c>delete</c> or <c>menu</c>.</param>
public sealed record KeyPress(string Key)
{
    /// <summary>The <see cref="ControlRef.Path"/> of the control with the focus.</summary>
    public string? Focused { get; init; }

    /// <summary>The focus got there with the keyboard, so its ring shows.</summary>
    public bool FocusByKeyboard { get; init; }

    /// <summary>A shortcut is being recorded: every key belongs to it.</summary>
    public bool Recording { get; init; }
}

/// <summary>Which control a key of the replica is about.</summary>
public static class ControlKeys
{
    /// <param name="controlTab">The panel shows the selected control, with its open part if it has one.</param>
    /// <returns>Null when the key is not for the replica: the editor leaves it alone.</returns>
    public static ControlRef? Target(KeyPress press, EditorState state, bool controlTab)
    {
        if (press.Recording) return null;
        // The image picker pastes pictures, wherever the focus is.
        if (press.Key == "paste" && controlTab && state.Part is { } part && ControlParts.Leaf(part) == ControlParts.Image) return null;

        // Buttons are reused from page to page: one that kept the focus may now be a control nobody chose.
        if (ControlRef.TryParse(press.Focused, out var focused) && focused.Kind != ControlKind.Strip
            && (press.FocusByKeyboard || state.IsSelected(focused)))
        {
            return focused;
        }

        // Without a focused control the selected one stands, unless the panel is inside one of its parts.
        return controlTab && state.Part is null && state.Selected is { } selected && selected.Kind != ControlKind.Strip
            ? selected
            : null;
    }
}
