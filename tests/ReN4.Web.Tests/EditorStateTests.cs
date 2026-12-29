using ReN4.Core.Actions;
using ReN4.Core.Validation;
using ReN4.Web.Editing;

namespace ReN4.Web.Tests;

public class EditorStateTests
{
    private static EditorState New(FakeClock? clock = null) => new(Samples.Small(), "rev1", clock ?? new FakeClock());

    private static bool Retitle(EditorState state, string title, string? key = null) =>
        state.Apply(p => ProfileOps.UpdateKey(p, 0, "1,1", k => k with { Title = title }), key);

    [Fact]
    public void Un_perfil_recien_abierto_no_tiene_cambios()
    {
        var state = New();
        Assert.False(state.IsDirty);
        Assert.False(state.CanUndo);
        Assert.False(state.CanRedo);
    }

    [Fact]
    public void Editar_marca_cambios_y_deshacer_los_quita()
    {
        var state = New();
        Assert.True(Retitle(state, "Nuevo"));
        Assert.True(state.IsDirty);
        Assert.Equal("Nuevo", state.Profile.Pages[0].Keys!["1,1"].Title);

        Assert.True(state.Undo());
        Assert.False(state.IsDirty);
        Assert.Equal("Web", state.Profile.Pages[0].Keys!["1,1"].Title);
    }

    [Fact]
    public void Rehacer_vuelve_a_aplicar_el_cambio()
    {
        var state = New();
        Retitle(state, "Nuevo");
        state.Undo();
        Assert.True(state.CanRedo);
        Assert.True(state.Redo());
        Assert.Equal("Nuevo", state.Profile.Pages[0].Keys!["1,1"].Title);
        Assert.True(state.IsDirty);
    }

    [Fact]
    public void Un_cambio_nuevo_descarta_lo_que_se_podia_rehacer()
    {
        var state = New();
        Retitle(state, "Uno");
        state.Undo();
        Retitle(state, "Dos");
        Assert.False(state.CanRedo);
    }

    [Fact]
    public void Una_edicion_que_no_cambia_nada_no_se_registra()
    {
        var state = New();
        Assert.False(Retitle(state, "Web"));
        Assert.False(state.CanUndo);
        Assert.False(state.IsDirty);
    }

    [Fact]
    public void Permite_deshacer_al_menos_cincuenta_pasos()
    {
        var state = New();
        for (var i = 0; i < 60; i++) Retitle(state, $"Titulo {i}");

        var undone = 0;
        while (state.Undo()) undone++;
        Assert.True(undone >= 50);
        Assert.Equal("Web", state.Profile.Pages[0].Keys!["1,1"].Title);
    }

    [Fact]
    public void El_historial_tiene_un_limite()
    {
        var state = New();
        for (var i = 0; i < EditorState.MaxHistory + 40; i++) Retitle(state, $"T{i}");
        Assert.Equal(EditorState.MaxHistory, state.UndoDepth);
    }

    [Fact]
    public void Escribir_en_el_mismo_campo_es_un_solo_paso()
    {
        var clock = new FakeClock();
        var state = New(clock);
        foreach (var text in new[] { "H", "Ho", "Hol", "Hola" })
        {
            Retitle(state, text, "titulo");
            clock.Advance(TimeSpan.FromMilliseconds(200));
        }

        Assert.Equal(1, state.UndoDepth);
        state.Undo();
        Assert.Equal("Web", state.Profile.Pages[0].Keys!["1,1"].Title);
    }

    [Fact]
    public void Una_pausa_larga_separa_los_pasos()
    {
        var clock = new FakeClock();
        var state = New(clock);
        Retitle(state, "Uno", "titulo");
        clock.Advance(EditorState.CoalesceWindow + TimeSpan.FromSeconds(1));
        Retitle(state, "Dos", "titulo");
        Assert.Equal(2, state.UndoDepth);
    }

    [Fact]
    public void Campos_distintos_no_se_juntan()
    {
        var state = New();
        Retitle(state, "Uno", "titulo");
        state.Apply(p => ProfileOps.UpdateKey(p, 0, "1,1", k => k with { Style = new() { TitleColor = "#FF0000" } }), "color");
        Assert.Equal(2, state.UndoDepth);
    }

    [Fact]
    public void Despues_de_guardar_el_siguiente_cambio_es_un_paso_nuevo()
    {
        var clock = new FakeClock();
        var state = New(clock);
        Retitle(state, "Uno", "titulo");
        state.MarkSaved(state.CaptureForSave(), "rev2");
        Assert.False(state.IsDirty);
        Retitle(state, "Dos", "titulo");
        Assert.Equal(2, state.UndoDepth);
        state.Undo();
        Assert.False(state.IsDirty);
        Assert.Equal("rev2", state.Revision);
    }

    [Fact]
    public void Volver_con_deshacer_al_punto_guardado_deja_el_perfil_limpio()
    {
        var state = New();
        Retitle(state, "Uno");
        state.MarkSaved(state.CaptureForSave(), "rev2");
        Retitle(state, "Dos");
        Assert.True(state.IsDirty);
        state.Undo();
        Assert.False(state.IsDirty);
    }

    [Fact]
    public void La_validacion_se_actualiza_con_cada_cambio()
    {
        var state = New();
        Assert.Equal(0, state.Issues.Errors);
        state.Apply(p => ProfileOps.SetAction(p, ActionPointer.Of(0, ControlRef.Key(1, 1), "onPress"), new UrlOpenAction { Url = "" }));
        Assert.Equal(1, state.Issues.Errors);
        Assert.Single(state.Issues.At("/pages/0/keys/1,1/onPress/url"));
        state.Undo();
        Assert.Equal(0, state.Issues.Errors);
    }

    [Fact]
    public void Los_perfiles_conocidos_permiten_validar_el_cambio_de_perfil()
    {
        var state = New();
        state.SetKnownProfiles(["demo", "otro"]);
        var pointer = ActionPointer.Of(0, ControlRef.Key(2, 2), "onPress");
        state.Apply(p => ProfileOps.SetAction(p, pointer, new ProfileSwitchAction { Profile = "fantasma" }));
        Assert.Contains(state.Issues.All, i => i.Code == IssueCodes.ProfileNotFound);
        state.Apply(p => ProfileOps.SetAction(p, pointer, new ProfileSwitchAction { Profile = "otro" }));
        Assert.DoesNotContain(state.Issues.All, i => i.Code == IssueCodes.ProfileNotFound);
    }

    [Fact]
    public void Los_problemas_del_servidor_se_suman_sin_repetir_los_locales()
    {
        var state = New();
        state.Apply(p => ProfileOps.SetAction(p, ActionPointer.Of(0, ControlRef.Key(1, 1), "onPress"), new UrlOpenAction { Url = "" }));
        var local = state.Issues.At("/pages/0/keys/1,1/onPress/url")[0];
        state.SetServerIssues([local, new ValidationIssue(IssueSeverity.Error, "/pages/0/keys/1,2/icon/file", IssueCodes.AssetMissing, "No se encontró")]);
        Assert.Equal(2, state.Issues.Errors);
    }

    [Fact]
    public void Un_cambio_borra_los_problemas_viejos_del_servidor()
    {
        var state = New();
        state.SetServerIssues([new ValidationIssue(IssueSeverity.Error, "/pages/0/keys/1,2/icon/file", IssueCodes.AssetMissing, "x")]);
        Assert.Equal(1, state.Issues.Errors);
        Retitle(state, "Otro");
        Assert.Equal(0, state.Issues.Errors);
    }

    [Fact]
    public void Reset_vacia_el_historial_y_la_marca_de_cambios()
    {
        var state = New();
        Retitle(state, "Uno");
        state.Reset(Samples.Small(), "rev9");
        Assert.False(state.IsDirty);
        Assert.False(state.CanUndo);
        Assert.Equal("rev9", state.Revision);
    }

    [Fact]
    public void Borrar_la_pagina_actual_deja_una_seleccion_valida()
    {
        var state = New();
        state.SelectPage(1);
        Assert.True(state.RemovePage(1));
        Assert.Equal(0, state.PageIndex);
        Assert.NotNull(state.CurrentPage);
    }

    [Fact]
    public void No_se_puede_borrar_la_unica_pagina()
    {
        var state = new EditorState(Samples.Small() with { Pages = [Samples.Small().Pages[0]] }, "r");
        Assert.False(state.RemovePage(0));
    }

    [Fact]
    public void Mover_la_pagina_actual_la_sigue()
    {
        var state = New();
        Assert.True(state.MovePage(0, 1));
        Assert.Equal(1, state.PageIndex);
        Assert.Equal("principal", state.CurrentPage!.Id);
    }

    [Fact]
    public void Agregar_una_pagina_la_selecciona()
    {
        var state = New();
        state.AddPage("Nueva");
        Assert.Equal(2, state.PageIndex);
        Assert.Equal("nueva", state.CurrentPage!.Id);
    }

    [Fact]
    public void Revelar_un_problema_selecciona_su_pagina_y_control()
    {
        var state = New();
        Assert.True(state.Reveal("/pages/1/knobs/3/onPress/x"));
        Assert.Equal(1, state.PageIndex);
        Assert.Equal(ControlRef.Knob(3), state.Selected);
        Assert.False(state.Reveal("/name"));
    }

    [Fact]
    public void Copiar_una_tecla_vacia_deja_lo_copiado_antes()
    {
        var state = New();
        Assert.True(state.Copy(ControlRef.Key(1, 2)));
        Assert.Equal("Vol", state.Clipboard!.Name);
        Assert.False(state.Copy(ControlRef.Key(2, 5)));
        Assert.Equal("Vol", state.Clipboard!.Name);
        state.ForgetClipboard();
        Assert.Null(state.Clipboard);
    }

    [Fact]
    public void Recargar_el_perfil_vacia_el_portapapeles()
    {
        var state = New();
        state.Copy(ControlRef.Key(1, 2));
        state.Reset(state.Profile, "otra-revision");
        Assert.Null(state.Clipboard);
    }
}
