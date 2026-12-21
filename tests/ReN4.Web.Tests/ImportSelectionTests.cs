using ReN4.Web.Api;
using ReN4.Web.Editing;

namespace ReN4.Web.Tests;

public class ImportSelectionTests
{
    // "n4" here means the profile is for the connected device; a profile of the family that is not is built with C(..., n4: false, family: true).
    private static StreamDockCandidate C(string id, string name, string device, bool n4, int pages = 1, int keys = 3, int knobs = 0, bool assigned = false, string[]? apps = null, bool family = false) =>
        new(id, name, device.ToLowerInvariant(), device, n4 || family, pages, keys, knobs, apps ?? [], assigned, n4);

    private static ImportSelection Sample() => new(
    [
        C("a", "Trabajo", "N4E", true, 2, 10, 4, assigned: true),
        C("b", "Juegos", "N4E", true),
        C("c", "Fábrica uno", "K1 Pro", false),
        C("d", "Fábrica dos", "K1 Pro", false),
        C("e", "Fábrica tres", "XL", false),
    ]);

    [Fact]
    public void Los_del_N4E_empiezan_marcados_y_los_de_otros_equipos_sin_marcar()
    {
        var selection = Sample();

        Assert.Equal(["a", "b"], selection.SelectedIds);
        Assert.Equal(2, selection.Count);
        Assert.Equal(3, selection.OtherCount);
        Assert.False(selection.IsSelected("c"));
    }

    [Fact]
    public void Los_otros_equipos_se_agrupan_por_nombre_de_equipo()
    {
        var groups = Sample().OtherGroups;

        Assert.Equal(["K1 Pro", "XL"], groups.Select(g => g.DeviceName));
        Assert.Equal(2, groups[0].Candidates.Count);
    }

    [Fact]
    public void Marcar_y_desmarcar_cambia_la_lista_y_conserva_el_orden_de_origen()
    {
        var selection = Sample();

        selection.Set("e", true);
        selection.Set("a", false);

        Assert.Equal(["b", "e"], selection.SelectedIds);
    }

    [Fact]
    public void Un_id_que_no_existe_no_se_puede_marcar()
    {
        var selection = Sample();

        selection.Set("zzz", true);

        Assert.Equal(2, selection.Count);
    }

    [Fact]
    public void Marcar_un_equipo_entero_marca_todos_sus_perfiles()
    {
        var selection = Sample();

        selection.SetGroup("K1 Pro", true);

        Assert.True(selection.IsGroupSelected("K1 Pro"));
        Assert.False(selection.IsGroupSelected("XL"));
        Assert.Equal(["a", "b", "c", "d"], selection.SelectedIds);

        selection.SetGroup("K1 Pro", false);
        Assert.Equal(["a", "b"], selection.SelectedIds);
    }

    [Fact]
    public void El_boton_dice_cuantos_perfiles_se_importan()
    {
        var selection = Sample();
        Assert.Equal("Importar 2 perfiles", selection.ImportLabel);

        selection.Set("b", false);
        Assert.Equal("Importar 1 perfil", selection.ImportLabel);

        selection.Set("a", false);
        Assert.Equal("Importar 0 perfiles", selection.ImportLabel);
    }

    [Fact]
    public void Sin_candidatos_del_N4E_no_hay_nada_marcado()
    {
        var selection = new ImportSelection([C("c", "Fábrica", "K1 Pro", false)]);

        Assert.Empty(selection.ForN4E);
        Assert.Equal(0, selection.Count);
    }

    [Fact]
    public void La_descripcion_muestra_paginas_teclas_perillas_y_apps()
    {
        Assert.Equal("2 páginas · 10 teclas · 4 perillas", ImportSelection.Describe(C("a", "T", "N4E", true, 2, 10, 4)));
        Assert.Equal("1 página · 1 tecla · 0 perillas · se activa con Safari, Notas", ImportSelection.Describe(C("a", "T", "N4E", true, 1, 1, 0, false, ["Safari", "Notas"])));
    }

    [Fact]
    public void Un_N4_Pro_de_la_familia_que_no_esta_conectado_va_en_otros_equipos_con_la_nota_de_compatible()
    {
        var selection = new ImportSelection(
        [
            C("a", "Mío", "N4E", true),
            C("p", "Pro de fábrica", "N4 Pro", false, family: true),
        ]);

        Assert.Equal(["a"], selection.SelectedIds);
        Assert.Equal(["a"], selection.ForN4E.Select(c => c.SourceId));
        var group = Assert.Single(selection.OtherGroups);
        Assert.Equal("N4 Pro", group.DeviceName);
        Assert.Contains("compatible: misma rejilla", ImportSelection.Describe(group.Candidates[0]));
        Assert.DoesNotContain("compatible", ImportSelection.Describe(selection.ForN4E[0]));

        selection.Set("p", true);
        Assert.Equal(["a", "p"], selection.SelectedIds);
    }

    [Fact]
    public void La_ruta_por_defecto_es_la_de_StreamDock_en_el_Mac()
    {
        Assert.Equal("~/Library/Application Support/HotSpot/StreamDock/profiles", ImportSelection.DefaultPath);
    }
}

public class ImportReportSummaryTests
{
    private static ReportLine Line(string severity, string code, string text) => new(severity, code, text, null);

    [Fact]
    public void Las_lineas_repetidas_se_agrupan_con_su_cuenta_y_un_titulo_claro()
    {
        var lines = Enumerable.Range(1, 12).Select(i => Line("warning", "streamdock.image-missing", $"La imagen 'i{i}.png' no se encontró")).ToList();

        var group = Assert.Single(ImportReportSummary.GroupMessages(lines));

        Assert.Equal(12, group.Count);
        Assert.True(group.IsRepeated);
        Assert.Equal("Imagen no encontrada", group.Title);
    }

    [Fact]
    public void Una_linea_suelta_no_cuenta_como_repetida_y_un_codigo_desconocido_usa_su_texto()
    {
        var group = Assert.Single(ImportReportSummary.GroupMessages([Line("info", "otro.codigo", "Algo pasó")]));

        Assert.False(group.IsRepeated);
        Assert.Equal("Algo pasó", group.Title);
    }

    [Fact]
    public void Los_errores_van_primero_y_dentro_de_cada_gravedad_los_grupos_grandes_primero()
    {
        var groups = ImportReportSummary.GroupMessages(
        [
            Line("info", "a", "i"),
            Line("warning", "w1", "x"),
            Line("warning", "w2", "y"), Line("warning", "w2", "y"),
            Line("error", "e", "e"),
        ]);

        Assert.Equal(["e", "w2", "w1", "a"], groups.Select(g => g.Code));
    }

    [Fact]
    public void El_mismo_codigo_con_distinta_gravedad_no_se_mezcla()
    {
        var groups = ImportReportSummary.GroupMessages([Line("warning", "c", "x"), Line("info", "c", "x")]);

        Assert.Equal(2, groups.Count);
    }

    [Fact]
    public void Lo_no_soportado_se_agrupa_por_integracion_y_si_no_por_tipo()
    {
        var details = new List<ActionLine>
        {
            new("unsupported", "obsstudio.scene", "0,1", null, "m", "Integración no soportada: OBS"),
            new("unsupported", "obsstudio.record", "0,2", null, "m", "Integración no soportada: OBS"),
            new("unsupported", "foo.bar", "0,3", null, "m"),
            new("convertedWithWarning", "baz", "0,4", null, "m"),
        };

        var groups = ImportReportSummary.UnsupportedBy(details);

        Assert.Equal([("Integración no soportada: OBS", 2), ("foo.bar", 1)], groups.Select(g => (g.Label, g.Count)));
        Assert.Empty(ImportReportSummary.UnsupportedBy(null));
    }
}
