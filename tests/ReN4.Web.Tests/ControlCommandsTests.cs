using ReN4.Core.Actions;
using ReN4.Core.Model;
using ReN4.Web.Editing;
using ReN4.Web.Live;

namespace ReN4.Web.Tests;

/// <summary>What the drag, the menus, the panel and the keyboard share: one undo step each, and what gets said.</summary>
public class ControlCommandsTests
{
    private const int A = 0, B = 1, C = 2;

    private static (EditorState State, LiveState Live, ControlCommands Commands) New()
    {
        var clock = new FakeClock();
        var state = new EditorState(ControlMovesTests.Three(), "rev1", clock);
        var live = new LiveState(clock);
        return (state, live, new ControlCommands(() => state, live));
    }

    private static Spot Key(int page, int row, int column) => new(page, ControlRef.Key(row, column));

    private static Spot Dial(int page, int number) => new(page, ControlRef.Knob(number));

    [Theory]
    [InlineData("drop")]
    [InlineData("dropCommon")]
    [InlineData("toPage")]
    [InlineData("copyDialToPage")]
    [InlineData("paste")]
    [InlineData("duplicate")]
    [InlineData("clear")]
    [InlineData("clearCommon")]
    [InlineData("movePage")]
    [InlineData("duplicatePage")]
    [InlineData("removePage")]
    public void Cada_accion_es_un_solo_paso_que_su_aviso_deshace(string action)
    {
        var (state, live, commands) = New();
        commands.Copy(ControlRef.Key(1, 1));
        Assert.False(state.CanUndo);
        var before = state.Profile;

        switch (action)
        {
            case "drop": commands.Drop(Key(A, 1, 1), Key(A, 1, 2), copy: false); break;
            case "dropCommon": commands.Drop(Dial(A, 1), Dial(A, 4), copy: false); break;
            case "toPage": commands.DropOnPage(Key(A, 1, 1), B, copy: false); break;
            case "copyDialToPage": commands.DropOnPage(Dial(A, 3), C, copy: true); break;
            case "paste": commands.Paste(ControlRef.Key(2, 2)); break;
            case "duplicate": commands.Duplicate(ControlRef.Key(1, 1)); break;
            case "clear": commands.Clear(ControlRef.Key(1, 1)); break;
            case "clearCommon": commands.Clear(ControlRef.Knob(1)); break;
            case "movePage": commands.MovePage(A, 1); break;
            case "duplicatePage": commands.DuplicatePage(A); break;
            default: commands.RemovePage(A); break;
        }

        Assert.NotSame(before, state.Profile);
        var offer = live.Notices[^1].Undo!;
        Assert.True(offer.Available());
        offer.Run();
        Assert.Same(before, state.Profile);
        Assert.False(state.CanUndo);
    }

    [Theory]
    [InlineData("edit")]
    [InlineData("undo")]
    [InlineData("undoRedo")]
    [InlineData("reload")]
    public void Deshacer_del_aviso_solo_vale_mientras_sea_el_ultimo_cambio(string meanwhile)
    {
        var (state, live, commands) = New();
        commands.Drop(Key(A, 1, 1), Key(A, 2, 2), copy: false);
        var offer = live.Notices[^1].Undo!;

        if (meanwhile == "edit") state.Apply(p => ProfileOps.RenamePage(p, A, "Otra"));
        else if (meanwhile == "reload") state.Reset(state.Profile, "rev2");
        else state.Undo();
        if (meanwhile == "undoRedo") state.Redo();

        // Undoing and redoing comes back to the same change: the offer means the same again.
        Assert.Equal(meanwhile == "undoRedo", offer.Available());
        live.RetireOffers();
        Assert.Equal(meanwhile == "undoRedo" ? 1 : 0, live.Notices.Count);
    }

    [Fact]
    public void Solo_queda_el_aviso_de_lo_ultimo_que_se_hizo_y_vence_antes_que_los_demas()
    {
        var clock = new FakeClock();
        var live = new LiveState(clock);
        live.Notify(NoticeKind.Warning, "Otra cosa");
        live.Report("Uno", new UndoOffer(() => true, () => { }));
        live.Report("Dos", new UndoOffer(() => true, () => { }));

        Assert.Equal(["Otra cosa", "Dos"], live.Notices.Select(n => n.Text));
        Assert.Equal(LiveState.ShortLifetime, live.NextExpiration());
        clock.Advance(LiveState.ShortLifetime);
        Assert.True(live.Expire());
        Assert.Equal(["Otra cosa"], live.Notices.Select(n => n.Text));
        Assert.Equal(LiveState.NoticeLifetime - LiveState.ShortLifetime, live.NextExpiration());

        live.Report("Tres", new UndoOffer(() => true, () => { }));
        live.RetireOffers(all: true);
        Assert.Equal(["Otra cosa"], live.Notices.Select(n => n.Text));
    }

    [Theory]
    [InlineData("move", "«Uno» movida a la tecla 2,2.")]
    [InlineData("swap", "«Uno» y «Dos» intercambiadas: la tecla 1,2.")]
    [InlineData("copy", "«Uno» copiada a la tecla 2,2.")]
    [InlineData("toPage", "«Uno» movida a la tecla 1,1 de B.")]
    [InlineData("common", "«Volumen» movida a la perilla 4 en todas las páginas.")]
    [InlineData("commonOverOwn", "«Volumen» movida a la perilla 3 en todas las páginas. En «A», la perilla 3 no cambia.")]
    [InlineData("commonAlone", "«Volumen» copiada a la perilla 4 de B. La común no cambia.")]
    [InlineData("paste", "Pegado «Uno» en la tecla 2,2.")]
    [InlineData("pasteCommon", "Pegado «Zoom» en la perilla 1 en todas las páginas.")]
    [InlineData("duplicate", "Duplicada en la tecla 1,3.")]
    [InlineData("duplicateFull", "No queda lugar libre en esta página.")]
    [InlineData("clear", "«Uno» borrada.")]
    [InlineData("clearCommon", "«Volumen» borrada de todas las páginas.")]
    [InlineData("clearOwn", "«Luz de B» borrada. Vuelve a verse «Brillo», la de todas las páginas.")]
    [InlineData("copied", "Copiado «Zoom».")]
    public void Dice_lo_que_hizo(string action, string text)
    {
        var (state, live, commands) = New();
        switch (action)
        {
            case "move": commands.Drop(Key(A, 1, 1), Key(A, 2, 2), copy: false); break;
            case "swap": commands.Drop(Key(A, 1, 1), Key(A, 1, 2), copy: false); break;
            case "copy": commands.Drop(Key(A, 1, 1), Key(A, 2, 2), copy: true); break;
            case "toPage": commands.DropOnPage(Key(A, 1, 1), B, copy: false); break;
            case "common": commands.Drop(Dial(A, 1), Dial(A, 4), copy: false); break;
            case "commonOverOwn":
                state.SelectPage(C);
                commands.Drop(Dial(C, 1), Dial(C, 3), copy: false);
                break;
            case "commonAlone": commands.Drop(Dial(A, 1), Dial(B, 4), copy: false); break;
            case "paste":
                commands.Copy(ControlRef.Key(1, 1));
                commands.Paste(ControlRef.Key(2, 2));
                break;
            case "pasteCommon":
                commands.Copy(ControlRef.Knob(3));
                commands.Paste(ControlRef.Knob(1));
                break;
            case "duplicate": commands.Duplicate(ControlRef.Key(1, 1)); break;
            case "duplicateFull":
                state.SelectPage(C);
                commands.Duplicate(ControlRef.Key(1, 1));
                break;
            case "clear": commands.Clear(ControlRef.Key(1, 1)); break;
            case "clearCommon": commands.Clear(ControlRef.Knob(1)); break;
            case "clearOwn":
                state.SelectPage(B);
                commands.Clear(ControlRef.Knob(2));
                break;
            default: commands.Copy(ControlRef.Knob(3)); break;
        }

        Assert.Equal(text, live.Notices[^1].Text);
    }

    [Fact]
    public void Despues_de_soltar_queda_elegido_el_destino_y_sobre_una_pestana_nada()
    {
        var (state, _, commands) = New();
        commands.Drop(Key(A, 1, 1), Key(A, 2, 2), copy: false);
        Assert.Equal(ControlRef.Key(2, 2), state.Selected);
        Assert.Null(state.Part);

        commands.DropOnPage(Key(A, 2, 2), B, copy: false);
        Assert.Equal(A, state.PageIndex);
        Assert.Null(state.Selected);
    }

    // ---- menus ----

    private static MenuEntry Entry(IReadOnlyList<MenuEntry> menu, string label) => Assert.Single(menu, e => e.Label == label);

    [Fact]
    public void El_menu_de_un_hueco_solo_deja_pegar_y_abrir_partes()
    {
        var (state, _, commands) = New();
        var menu = ContextMenus.ForControl(state, ControlRef.Key(2, 2));
        foreach (var label in new[] { "Copiar", "Pegar", "Duplicar", "Mover a la página", "Probar ahora", "Borrar" })
            Assert.True(Entry(menu, label).Disabled, label);
        Assert.False(Entry(menu, "Cambiar el texto…").Disabled);

        commands.Copy(ControlRef.Key(1, 1));
        Assert.False(Entry(ContextMenus.ForControl(state, ControlRef.Key(2, 2)), "Pegar «Uno»").Disabled);
        Assert.True(Entry(ContextMenus.ForControl(state, ControlRef.Knob(3)), "Pegar").Disabled);
    }

    [Fact]
    public void Mover_a_otra_pagina_ofrece_las_demas_y_marca_las_llenas()
    {
        var (state, _, _) = New();
        var pages = Entry(ContextMenus.ForControl(state, ControlRef.Key(1, 1)), "Mover a la página").Children;
        Assert.Equal(["B", "C (llena)"], pages.Select(p => p.Label));
        Assert.Equal([false, true], pages.Select(p => p.Disabled));
        Assert.Equal((MenuCommand.MoveTo, B), (pages[0].Command!.Value, pages[0].Page));
    }

    [Fact]
    public void El_menu_dice_antes_de_pegar_sobre_una_comun_que_cambia_todas()
    {
        var (state, _, commands) = New();
        commands.Copy(ControlRef.Knob(3));

        Assert.False(Entry(ContextMenus.ForControl(state, ControlRef.Knob(1)), "Pegar «Zoom» en todas las páginas").Disabled);
        Assert.False(Entry(ContextMenus.ForControl(state, ControlRef.Knob(4)), "Pegar «Zoom»").Disabled);
    }

    [Fact]
    public void El_menu_de_una_comun_dice_que_esta_en_todas()
    {
        var (state, _, _) = New();
        var menu = ContextMenus.ForControl(state, ControlRef.Knob(1));
        Assert.True(Entry(menu, "Mover a otra página (está en todas)").Disabled);
        Assert.True(Entry(menu, "Copiar a otra página (está en todas)").Disabled);
        Assert.False(Entry(menu, "Borrar en todas las páginas").Disabled);
    }

    [Fact]
    public void Probar_ahora_corre_lo_que_hace_al_presionar_o_al_tocar()
    {
        var (state, _, _) = New();
        Assert.Equal("/pages/0/keys/1,1/onPress", ContextMenus.TestPointer(state, ControlRef.Key(1, 1))!.ToString());
        Assert.Equal("/knobs/1/onPress", ContextMenus.TestPointer(state, ControlRef.Knob(1))!.ToString());
        Assert.Equal("/pages/0/strip/zones/3/onTap", ContextMenus.TestPointer(state, ControlRef.Knob(3))!.ToString());
        Assert.Null(ContextMenus.TestPointer(state, ControlRef.Key(1, 2)));
        Assert.Null(ContextMenus.TestPointer(state, ControlRef.Knob(2)));
    }

    [Fact]
    public void El_menu_de_una_pagina_no_deja_salir_de_los_bordes_ni_borrar_la_unica()
    {
        var profile = ControlMovesTests.Three();
        var first = ContextMenus.ForPage(profile, A);
        Assert.True(Entry(first, "Mover a la izquierda").Disabled);
        Assert.False(Entry(first, "Mover a la derecha").Disabled);
        Assert.False(Entry(first, "Borrar…").Disabled);

        var only = ContextMenus.ForPage(profile with { Pages = [profile.Pages[A]] }, 0);
        Assert.True(Entry(only, "Borrar…").Disabled);
        Assert.True(Entry(only, "Mover a la derecha").Disabled);
    }

    // ---- drag ----

    [Fact]
    public void No_se_arrastra_un_hueco_ni_la_franja()
    {
        var (state, _, _) = New();
        Assert.Null(DragSession.Start(state, "keys/2,2", null));
        Assert.Null(DragSession.Start(state, "strip", null));
        Assert.Null(DragSession.Start(state, "knobs/4", null));
        Assert.Null(DragSession.Start(state, null, 9));
        Assert.Equal("Uno", DragSession.Start(state, "keys/1,1", null)!.Name(state));
        Assert.Equal("Zoom", DragSession.Start(state, "strip/zones/3", null)!.Name(state));
    }

    [Fact]
    public void El_cartel_dice_que_va_a_pasar_y_marca_origen_y_destino()
    {
        var (state, _, _) = New();
        var drag = DragSession.Start(state, "keys/1,1", null)!;

        var swap = drag.Over(state, "keys/1,2", null, copy: false);
        Assert.Equal("Intercambiar con «Dos»", swap.Verb);
        Assert.Equal(["keys/1,2"], swap.Target);
        Assert.Equal(["keys/1,1"], swap.SwapBack);

        var onTab = drag.Over(state, null, B, copy: true);
        Assert.Equal(("Copiar a B, tecla 1,1", (int?)B, false), (onTab.Verb, onTab.Tab, onTab.Refused));
        Assert.True(drag.Over(state, null, C, copy: false).Refused);

        var nowhere = drag.Over(state, null, null, copy: false);
        Assert.Equal("Soltá sobre una tecla o una pestaña", nowhere.Verb);
        Assert.Empty(nowhere.Target);
        Assert.Equal(["keys/1,1"], nowhere.Source);
        Assert.Equal(nowhere.Verb, drag.Over(state, "knobs/1", null, copy: false).Verb);

        var dial = DragSession.Start(state, "knobs/3", null)!.Over(state, "strip/zones/4", null, copy: false);
        Assert.Equal(["knobs/4", "strip/zones/4"], dial.Target);
    }

    [Fact]
    public void Soltar_donde_no_hace_nada_no_cambia_el_perfil()
    {
        var (state, live, commands) = New();
        var drag = DragSession.Start(state, "keys/1,1", null)!;
        Assert.False(drag.Drop(commands, state, null, null, copy: false));
        Assert.False(drag.Drop(commands, state, "keys/1,1", null, copy: false));
        Assert.False(drag.Drop(commands, state, null, C, copy: false));
        Assert.False(state.CanUndo);
        Assert.Empty(live.Notices);
    }

    [Fact]
    public void Arrastrar_una_pestana_ordena_las_paginas()
    {
        var (state, _, commands) = New();
        var drag = DragSession.Start(state, null, A)!;
        Assert.Equal("Mover la página acá", drag.Over(state, null, C, copy: false).Verb);
        Assert.True(drag.Drop(commands, state, null, C, copy: false));
        Assert.Equal(["b", "c", "a"], state.Profile.Pages.Select(p => p.Id));
    }
}
