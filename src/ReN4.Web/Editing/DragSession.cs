namespace ReN4.Web.Editing;

/// <summary>What follows the pointer while dragging.</summary>
public sealed record DragGhost(string Name, string? Image);

/// <summary>What the pointer says and what gets marked. Controls are named by their <see cref="ControlRef.Path"/>.</summary>
public sealed record DragHint(string Verb)
{
    public bool Refused { get; init; }

    public IReadOnlyList<string> Source { get; init; } = [];

    public IReadOnlyList<string> Target { get; init; } = [];

    /// <summary>Where what is at the target would go.</summary>
    public IReadOnlyList<string> SwapBack { get; init; } = [];

    /// <summary>The page tab that would receive it.</summary>
    public int? Tab { get; init; }
}

/// <summary>
/// One drag, of a key, a dial or a page tab. The browser only says what is under the pointer and whether ⌥ is down.
/// </summary>
public sealed class DragSession
{
    private DragSession(Spot? control, int? page) => (Control, Page) = (control, page);

    /// <summary>The key or dial being dragged. Null when it is a page tab.</summary>
    public Spot? Control { get; }

    /// <summary>The page tab being dragged.</summary>
    public int? Page { get; }

    /// <summary>The page to go back to when nothing was done.</summary>
    public int Home => Control?.Page ?? Page!.Value;

    public static DragSession? Start(EditorState state, string? control, int? tab)
    {
        if (tab is { } page) return page >= 0 && page < state.Profile.Pages.Count ? new DragSession(null, page) : null;
        if (Parse(control) is not { } dragged) return null;
        var at = new Spot(state.PageIndex, dragged);
        return ControlMoves.Read(state.Profile, at) is null ? null : new DragSession(at, null);
    }

    public string Name(EditorState state) =>
        Control is { } at ? ControlMoves.Read(state.Profile, at)?.Name ?? ""
        : ControlMoves.PageName(state.Profile, Page!.Value);

    /// <summary>The screen of the control, to draw it under the pointer: the key's, or the one above the knob.</summary>
    public KeyPreview? Screen(EditorState state)
    {
        if (Control is not { } at || at.Page != state.PageIndex) return null;
        var shown = at.IsKey ? at.Control : new ControlRef(ControlKind.Zone, at.Control.Id);
        return DeckItems.For(state, _ => false).FirstOrDefault(i => i.Control == shown)?.Screen;
    }

    public DragHint Over(EditorState state, string? control, int? tab, bool copy)
    {
        if (Page is { } source)
        {
            return tab is { } target && target != source
                ? new DragHint("Mover la página acá") { Tab = target }
                : new DragHint("Soltá sobre otra pestaña");
        }

        var from = Control!.Value;
        var nothing = new DragHint(from.IsKey ? "Soltá sobre una tecla o una pestaña" : "Soltá sobre una perilla o una pestaña")
        {
            Source = from.Page == state.PageIndex ? Paths(from) : [],
        };

        if (Parse(control) is { } over)
        {
            if (ControlMoves.Plan(state.Profile, from, new Spot(state.PageIndex, over), copy) is not { } plan) return nothing;
            return plan.Refused ? nothing with { Verb = plan.Verb, Refused = true }
                : nothing with
                {
                    Verb = plan.Verb,
                    Target = Paths(plan.To),
                    SwapBack = plan.Kind == DropKind.Swap && plan.From.Page == state.PageIndex ? Paths(plan.From) : [],
                };
        }

        if (tab is not { } page || ControlMoves.PlanOnPage(state.Profile, from, page, copy) is not { } onPage) return nothing;
        return onPage.Refused ? nothing with { Verb = onPage.Verb, Refused = true } : nothing with { Verb = onPage.Verb, Tab = page };
    }

    /// <summary>Returns false when letting go there does nothing.</summary>
    public bool Drop(ControlCommands commands, EditorState state, string? control, int? tab, bool copy)
    {
        if (Page is { } source)
        {
            if (tab is not { } target || target == source) return false;
            commands.MovePage(source, target - source);
            return true;
        }

        var from = Control!.Value;
        if (Parse(control) is { } over) return commands.Drop(from, new Spot(state.PageIndex, over), copy);
        return tab is { } page && commands.DropOnPage(from, page, copy);
    }

    private static ControlRef? Parse(string? path) =>
        ControlRef.TryParse(path, out var control) && control.Kind != ControlKind.Strip ? control : null;

    private static IReadOnlyList<string> Paths(Spot at) =>
        at.IsKey ? [at.Control.Path] : [at.Control.Path, new ControlRef(ControlKind.Zone, at.Control.Id).Path];
}
