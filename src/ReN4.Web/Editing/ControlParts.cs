namespace ReN4.Web.Editing;

/// <summary>
/// The parts of a control the panel opens one at a time. A part is a slot name (<c>onPress</c>) or one of these; the
/// parts of a state carry the <c>states/</c> prefix, so leaving one goes back to the list of states.
/// </summary>
public static class ControlParts
{
    public const string Text = "text";
    public const string Image = "image";
    public const string Background = "background";
    public const string Turn = "turn";
    public const string States = "states";
    public const string Scope = "scope";
    public const string More = "more";
    private const string StatePrefix = States + "/";

    public static bool InState(string? part) =>
        part is not null && (part == States || part.StartsWith(StatePrefix, StringComparison.Ordinal));

    public static string OfState(string part) => StatePrefix + part;

    /// <summary>The part without its state prefix.</summary>
    public static string Leaf(string part) => part.StartsWith(StatePrefix, StringComparison.Ordinal) ? part[StatePrefix.Length..] : part;

    public static string? Parent(string? part) =>
        part?.StartsWith(StatePrefix, StringComparison.Ordinal) == true ? States : null;

    /// <summary>Which part shows the field an issue or approval points at. Null when it is about the whole control.</summary>
    public static string? Of(PointerLocation location, string pointer)
    {
        if (location.Control is not { } control) return null;
        var part = location.Slot;
        if (part is null)
        {
            var parts = Pointers.Split(pointer);
            var next = (location.IsCommon ? 0 : 2) + control.Path.Split('/').Length + (location.StateIndex is null ? 0 : 2);
            part = parts.ElementAtOrDefault(next) switch
            {
                "title" => Text,
                "icon" => Image,
                "style" => parts.ElementAtOrDefault(next + 1) is null or "background" ? Background : Text,
                "stateSource" or "states" => States,
                _ => null,
            };
        }

        if (location.StateIndex is null) return part;
        return part is null or States ? States : OfState(part);
    }
}
