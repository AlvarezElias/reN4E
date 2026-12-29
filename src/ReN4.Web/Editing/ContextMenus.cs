using ReN4.Core.Model;

namespace ReN4.Web.Editing;

public enum MenuCommand
{
    Copy,
    Paste,
    Duplicate,
    MoveTo,
    CopyTo,
    ChangeImage,
    ChangeText,
    Test,
    Clear,
    RenamePage,
    DuplicatePage,
    MovePageLeft,
    MovePageRight,
    DeletePage,
}

/// <summary>One line of a menu. Without a command it opens its children, or is a separator.</summary>
public sealed record MenuEntry(string Label)
{
    public static MenuEntry Separator { get; } = new("");

    public MenuCommand? Command { get; init; }

    /// <summary>The destination page of <see cref="MenuCommand.MoveTo"/> and <see cref="MenuCommand.CopyTo"/>.</summary>
    public int Page { get; init; }

    public string? Shortcut { get; init; }

    public bool Disabled { get; init; }

    public bool Danger { get; init; }

    public IReadOnlyList<MenuEntry> Children { get; init; } = [];
}

/// <summary>The menus of a control and of a page: one definition for right click, keyboard and «⋯».</summary>
public static class ContextMenus
{
    public static IReadOnlyList<MenuEntry> ForControl(EditorState state, ControlRef control)
    {
        var profile = state.Profile;
        var at = new Spot(state.PageIndex, control);
        var content = ControlMoves.Read(profile, at);
        var full = content is not null;
        var shared = ControlMoves.IsShared(profile, at);
        var clip = state.Clipboard;
        var paste = ControlMoves.CanPaste(at, clip);

        return
        [
            new("Copiar") { Command = MenuCommand.Copy, Shortcut = "⌘C", Disabled = !full },
            new(paste ? $"Pegar «{clip!.Name}»{(shared ? " en todas las páginas" : "")}" : "Pegar") { Command = MenuCommand.Paste, Shortcut = "⌘V", Disabled = !paste },
            new("Duplicar") { Command = MenuCommand.Duplicate, Shortcut = "⌘D", Disabled = !full },
            ToPage(MenuCommand.MoveTo, shared ? "Mover a otra página (está en todas)" : "Mover a la página"),
            ToPage(MenuCommand.CopyTo, shared ? "Copiar a otra página (está en todas)" : "Copiar a la página"),
            MenuEntry.Separator,
            new("Cambiar la imagen…") { Command = MenuCommand.ChangeImage },
            new("Cambiar el texto…") { Command = MenuCommand.ChangeText },
            new("Probar ahora") { Command = MenuCommand.Test, Disabled = TestPointer(state, control) is null },
            MenuEntry.Separator,
            new(shared ? "Borrar en todas las páginas" : "Borrar") { Command = MenuCommand.Clear, Shortcut = "⌫", Danger = true, Disabled = !full },
        ];

        MenuEntry ToPage(MenuCommand command, string label)
        {
            var pages = Enumerable.Range(0, profile.Pages.Count).Where(i => i != at.Page).Select(i =>
            {
                var room = ControlMoves.FreeSlot(profile, i, at.Control) is not null;
                return new MenuEntry(ControlMoves.PageName(profile, i) + (room ? "" : " (llena)"))
                {
                    Command = command, Page = i, Disabled = !room,
                };
            }).ToList();
            return new MenuEntry(label) { Children = pages, Disabled = !full || shared || pages.Count == 0 };
        }
    }

    public static IReadOnlyList<MenuEntry> ForPage(Profile profile, int index) =>
    [
        new("Cambiar el nombre") { Command = MenuCommand.RenamePage, Shortcut = "F2", Page = index },
        new("Duplicar la página") { Command = MenuCommand.DuplicatePage, Page = index },
        new("Mover a la izquierda") { Command = MenuCommand.MovePageLeft, Page = index, Disabled = index == 0 },
        new("Mover a la derecha") { Command = MenuCommand.MovePageRight, Page = index, Disabled = index == profile.Pages.Count - 1 },
        MenuEntry.Separator,
        new("Borrar…") { Command = MenuCommand.DeletePage, Page = index, Danger = true, Disabled = profile.Pages.Count == 1 },
    ];

    /// <summary>The action «Probar ahora» runs: what pressing the control does. Null when pressing it does nothing.</summary>
    public static ActionPointer? TestPointer(EditorState state, ControlRef control)
    {
        var profile = state.Profile;
        var page = state.PageIndex;
        var at = new Spot(page, control);
        if (ControlMoves.Read(profile, at) is not { } content) return null;

        var owner = EffectiveControls.OwnerIndex(profile, page, at.Control);
        var press = ActionPointer.Of(owner, at.Control, "onPress");
        var states = content.Key?.States ?? content.Knob?.States;
        if (states is { Count: > 0 } && states[0].OnPress is not null) return press with { StateIndex = 0 };
        if (ProfileOps.GetAction(profile, press) is not null) return press;
        if (at.IsKey) return null;

        var zone = new ControlRef(ControlKind.Zone, at.Control.Id);
        var tap = ActionPointer.Of(EffectiveControls.OwnerIndex(profile, page, zone), zone, "onTap");
        return ProfileOps.GetAction(profile, tap) is null ? null : tap;
    }
}
