using ReN4.Core.Model;
using ReN4.Core.Validation;

namespace ReN4.Web.Editing;

/// <summary>What the flat and the 3D view need to know about one control of the page being shown.</summary>
public sealed record DeckItem(ControlRef Control, string Label)
{
    /// <summary>Null for knobs and swipes, which have no screen of their own.</summary>
    public KeyPreview? Screen { get; init; }

    public bool IsEmpty { get; init; }

    /// <summary>It has something to drag: a key, or a knob with its screen and its touch.</summary>
    public bool Draggable { get; init; }

    /// <summary>Comes from the profile and is shared by every page.</summary>
    public bool IsCommon { get; init; }

    public bool Errors { get; init; }

    public bool Warnings { get; init; }

    public bool Pending { get; init; }
}

public static class DeckItems
{
    public const int Dials = 4;

    public static IReadOnlyList<DeckItem> For(EditorState state, Func<ControlRef, bool> isPending) =>
    [
        .. ControlRef.AllKeys().Select(control => Key(state, control, isPending(control))),
        .. Enumerable.Range(1, Dials).Select(n => Zone(state, n, isPending(ControlRef.Zone(n)))),
        .. Enumerable.Range(1, Dials).Select(n => Knob(state, n, isPending(ControlRef.Knob(n)))),
        Strip(state, isPending(ControlRef.Strip)),
    ];

    /// <summary>The icon as a path inside the profile, or null when there is none or it could leave the profile folder.</summary>
    public static string? SafeIcon(Profile profile, KeyPreview? screen) =>
        screen?.IconFile is { Length: > 0 } file && ProfileValidator.IsSafeRelativePath(file) && ProfileValidator.IsValidId(profile.Id)
            ? file
            : null;

    private static DeckItem Key(EditorState state, ControlRef control, bool pending)
    {
        var spec = state.CurrentPage?.Keys?.GetValueOrDefault(control.Id);
        if (spec?.States is { } states) spec = state.Preview(control, states).Apply(spec);
        var path = IssueIndex.ControlPointer(state.PageIndex, control);
        var errors = state.Issues.HasErrorsWithin(path);

        var label = $"Tecla {control.Id}";
        label += spec?.Title is { Length: > 0 } title ? $", {title}" : spec is null ? ", vacía" : "";
        if (spec?.OnPress is { } press) label += $". Al presionar: {ActionKinds.LabelOf(press)}";

        return new DeckItem(control, label + Notes(false, errors, pending))
        {
            Screen = KeyPreview.ForKey(spec),
            IsEmpty = spec is null,
            Draggable = spec is not null,
            Errors = errors,
            Warnings = !errors && state.Issues.HasWarningsWithin(path),
            Pending = pending,
        };
    }

    private static DeckItem Zone(EditorState state, int number, bool pending)
    {
        var control = ControlRef.Zone(number);
        var dial = ControlRef.Knob(number);
        var knob = EffectiveControls.Knob(state.Profile, state.PageIndex, dial.Id);
        var shown = state.Preview(dial, knob?.States);
        if (knob?.States is not null) knob = shown.Apply(knob);
        var screen = KeyPreview.ForZone(knob, shown.Style);
        var common = IsCommon(state, control) || IsCommon(state, dial);
        var errors = HasErrors(state, control);

        var label = $"Zona {number} de la franja táctil";
        if ((knob?.Title ?? screen.Symbol?.Name) is { } title) label += $", muestra {title}";
        return new DeckItem(control, label + Notes(common, errors, pending))
        {
            Screen = screen,
            Draggable = HasContent(state, dial),
            IsCommon = common,
            Errors = errors,
            Pending = pending,
        };
    }

    private static DeckItem Knob(EditorState state, int number, bool pending)
    {
        var control = ControlRef.Knob(number);
        var knob = EffectiveControls.Knob(state.Profile, state.PageIndex, control.Id);
        var common = IsCommon(state, control);
        var errors = HasErrors(state, control);
        var label = $"Perilla {number}" + (knob?.Title is { } title ? $", {title}" : "");
        return new DeckItem(control, label + Notes(common, errors, pending))
        {
            IsEmpty = knob is null || ProfileOps.KnobIsEmpty(knob),
            Draggable = HasContent(state, control),
            IsCommon = common,
            Errors = errors,
            Pending = pending,
        };
    }

    private static DeckItem Strip(EditorState state, bool pending)
    {
        var common = IsCommon(state, ControlRef.Strip);
        return new DeckItem(ControlRef.Strip, "Configurar deslizamientos" + (common ? " (en todas las páginas)" : ""))
        {
            IsCommon = common,
            Errors = HasErrors(state, ControlRef.Strip),
            Pending = pending,
        };
    }

    private static bool HasContent(EditorState state, ControlRef dial) =>
        ControlMoves.Read(state.Profile, new Spot(state.PageIndex, dial)) is not null;

    private static string Notes(bool common, bool errors, bool pending) =>
        (common ? ". Común a todas las páginas" : "") + (errors ? ". Tiene errores" : "") + (pending ? ". Requiere aprobación" : "");

    private static bool IsCommon(EditorState state, ControlRef control) =>
        EffectiveControls.IsCommon(state.Profile, state.PageIndex, control);

    // A control the page does not define comes from the profile, and so do its issues.
    private static bool HasErrors(EditorState state, ControlRef control) =>
        state.Issues.HasErrorsWithin(IssueIndex.ControlPointer(state.PageIndex, control))
        || IsCommon(state, control) && state.Issues.HasErrorsWithin(IssueIndex.ControlPointer(ActionPointer.CommonIndex, control));
}
