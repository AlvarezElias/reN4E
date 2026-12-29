using ReN4.Web.Live;

namespace ReN4.Web.Editing;

/// <summary>
/// What the drag, the menu, the panel and the keyboard do to keys, dials and pages. Each one is a single undo step and
/// says what happened, offering to undo it while it is still the last change.
/// </summary>
public sealed class ControlCommands(Func<EditorState?> current, LiveState live)
{
    private const string Everywhere = " en todas las páginas";

    /// <summary>Drops on a control of the page being seen.</summary>
    public bool Drop(Spot from, Spot to, bool copy)
    {
        if (current() is not { } state || ControlMoves.Plan(state.Profile, from, to, copy) is not { Refused: false } plan) return false;
        return Run(state, plan, () => Show(state, plan.To));
    }

    /// <summary>Drops on a page's tab, or «Mover/Copiar a la página». The editor stays where it was.</summary>
    public bool DropOnPage(Spot from, int page, bool copy)
    {
        if (current() is not { } state || ControlMoves.PlanOnPage(state.Profile, from, page, copy) is not { Refused: false } plan) return false;
        return Run(state, plan, () => state.Select(null));
    }

    public void Copy(ControlRef control)
    {
        if (current() is { } state && state.Copy(control)) live.Report($"Copiado «{state.Clipboard!.Name}».");
    }

    public void Paste(ControlRef control)
    {
        if (current() is not { } state || state.Clipboard is not { } clip) return;
        var at = new Spot(state.PageIndex, control);
        var shared = ControlMoves.IsShared(state.Profile, at);
        if (!state.Paste(control)) return;
        Show(state, at);
        Report(state, $"Pegado «{clip.Name}» en {at.Where}{(shared ? Everywhere : "")}.");
    }

    public void Duplicate(ControlRef control)
    {
        if (current() is not { } state) return;
        var from = new Spot(state.PageIndex, control);
        if (ControlMoves.Read(state.Profile, from) is null) return;
        if (ControlMoves.FreeSlot(state.Profile, from.Page, from.Control) is not { } free)
        {
            live.Report("No queda lugar libre en esta página.");
            return;
        }

        if (!state.Apply(p => ControlMoves.Duplicate(p, from, free), replaces: true)) return;
        Show(state, free);
        Report(state, $"Duplicada en {free.Where}.");
    }

    public void Clear(ControlRef control)
    {
        if (current() is not { } state) return;
        var at = new Spot(state.PageIndex, control);
        if (ControlMoves.Read(state.Profile, at) is not { } content) return;
        var shared = ControlMoves.IsShared(state.Profile, at);
        if (!state.Clear(control)) return;
        Show(state, at);
        var text = $"«{content.Name}» borrada{(shared ? " de todas las páginas" : "")}.";
        if (!at.IsKey && ControlMoves.Read(state.Profile, at) is { } back) text += $" Vuelve a verse «{back.Name}», la de todas las páginas.";
        Report(state, text);
    }

    // ---- pages ----

    public void MovePage(int index, int delta)
    {
        if (current() is { } state && state.MovePage(index, delta)) Report(state, "Página movida.");
    }

    public void DuplicatePage(int index)
    {
        if (current() is { } state && state.DuplicatePage(index)) Report(state, "Página duplicada.");
    }

    public void RemovePage(int index)
    {
        if (current() is { } state && state.RemovePage(index)) Report(state, "Página borrada.");
    }

    private bool Run(EditorState state, DropPlan plan, Action select)
    {
        var before = state.Profile;
        var viewing = state.PageIndex;
        if (!state.Apply(p => ControlMoves.Apply(p, plan), replaces: true)) return false;
        select();

        var (to, name) = (plan.To, plan.Content!.Name);
        var where = to.Where + (to.Page != viewing ? $" de {ControlMoves.PageName(state.Profile, to.Page)}" : "")
            + (plan.Everywhere ? Everywhere : "");
        var text = plan.Kind switch
        {
            DropKind.Copy => $"«{name}» copiada a {where}.",
            DropKind.Swap => $"«{name}» y «{plan.There!.Name}» intercambiadas: {where}.",
            _ => $"«{name}» movida a {where}.",
        };

        // A common dial carried to another page can end up there alone.
        if (plan is { Kind: DropKind.Copy, Everywhere: false } && plan.From.Page != plan.To.Page && ControlMoves.IsShared(before, plan.From))
            text += " La común no cambia.";

        var keeping = ControlMoves.PagesKeepingOwn(before, plan);
        if (keeping.Count == 1) text += $" En «{ControlMoves.PageName(before, keeping[0])}», {to.Where} no cambia.";
        else if (keeping.Count > 1) text += $" En {keeping.Count} páginas, {to.Where} no cambia.";

        if (plan is { Kind: DropKind.Move, Everywhere: false, From.IsKey: false } && ControlMoves.Read(state.Profile, plan.From) is { } back)
            text += $" En {plan.From.Where} vuelve a verse «{back.Name}», la de todas las páginas.";

        Report(state, text);
        return true;
    }

    // What just changed is what is selected, showing its summary.
    private static void Show(EditorState state, Spot at)
    {
        if (at.Page != state.PageIndex) return;
        if (!state.IsSelected(at.Control)) state.Select(at.Control);
        state.OpenPart(null);
    }

    private void Report(EditorState state, string text)
    {
        var version = state.Version;
        live.Report(text, new UndoOffer(() => current() == state && state.Version == version, () => state.Undo()));
    }
}
