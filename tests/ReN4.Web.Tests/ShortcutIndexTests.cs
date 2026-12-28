using ReN4.Core.Actions;
using ReN4.Core.Model;
using ReN4.Platform.MacOS;
using ReN4.Web.Editing;

namespace ReN4.Web.Tests;

public class ShortcutIndexTests
{
    private static readonly Profile Empty = new() { Id = "t", Name = "Trabajo", Pages = [new Page { Id = "uno", Name = "Inicio" }] };
    private static readonly ControlRef Knob = new(ControlKind.Knob, "3");
    private static readonly KnobUse Free = new(null, null, null);

    private static IReadOnlyList<ActionSuggestion> Find(string query, string slot = "onPress", KnobUse? knob = null) =>
        ActionSearch.Find(query, new ActionSearchScope(slot, null, Empty, []) { Knob = knob });

    private static string? Keys(ActionSuggestion suggestion) => (suggestion.Action as HotkeyAction)?.Keys;

    /// <summary>A key, the press of a knob and each of its sides.</summary>
    public static TheoryData<string, bool> Places => new()
    {
        { "onPress", false }, { "onPress", true }, { "onRotateLeft", true }, { "onRotateRight", true },
    };

    [Theory]
    [MemberData(nameof(Places))]
    public void Zoom_ofrece_acercar_alejar_y_restablecer(string slot, bool knob)
    {
        var keys = Find("zoom", slot, knob ? Free : null).Where(s => s.Turn is null).Select(Keys).ToList();
        Assert.Contains("cmd+=", keys);
        Assert.Contains("cmd+-", keys);
        Assert.Contains("cmd+0", keys);
    }

    [Theory]
    [InlineData("onPress", false, "cmd+=")]
    [InlineData("onPress", true, "cmd+0")]
    [InlineData("onTap", true, "cmd+0")]
    [InlineData("onRotateLeft", true, "cmd+-")]
    [InlineData("onRotateRight", true, "cmd+=")]
    public void Primero_va_el_zoom_de_ese_gesto(string slot, bool knob, string keys) =>
        Assert.Equal(keys, Keys(Find("zoom", slot, knob ? Free : null)[0]));

    [Theory]
    [MemberData(nameof(Places))]
    public void Restablecer_y_cmd_0_dan_el_tamano_real(string slot, bool knob)
    {
        foreach (var query in new[] { "restablecer", "reestablecer", "resetear", "reset", "tamaño original", "100", "cmd 0", "⌘0" })
        {
            Assert.Equal("cmd+0", Keys(Find(query, slot, knob ? Free : null)[0]));
        }
    }

    [Theory]
    [MemberData(nameof(Places))]
    public void Acercar_display_y_monitor_se_encuentran(string slot, bool knob)
    {
        var use = knob ? Free : null;
        Assert.Equal("cmd+=", Keys(Find("acercar", slot, use)[0]));
        Assert.Equal("cmd+=", Keys(Find("agrandar", slot, use)[0]));
        Assert.Equal("cmd+-", Keys(Find("alejar", slot, use)[0]));
        Assert.Equal("cmd+-", Keys(Find("achicar", slot, use)[0]));
        Assert.IsType<ScreenBrightnessAction>(Find("display", slot, use)[0].Action);
        Assert.Contains(Find("monitor", slot, use), s => s.Action is ScreenBrightnessAction);
    }

    [Theory]
    [InlineData("cmd +")]
    [InlineData("cmd+")]
    [InlineData("⌘+")]
    [InlineData("cmd plus")]
    public void Escribir_el_signo_mas_encuentra_acercar(string query) => Assert.Equal("cmd+=", Keys(Find(query)[0]));

    [Fact]
    public void El_signo_menos_tipografico_encuentra_alejar() => Assert.Equal("cmd+-", Keys(Find("⌘−")[0]));

    [Fact]
    public void Los_atajos_de_zoom_se_leen_como_en_los_menus()
    {
        Assert.Equal("Aprieta ⌘+", Find("acercar")[0].Detail);
        Assert.Equal("Aprieta ⌘-", Find("alejar")[0].Detail);
    }

    [Theory]
    [InlineData("onRotateLeft", "ctrl+shift+tab")]
    [InlineData("onRotateRight", "ctrl+tab")]
    [InlineData("onPress", "cmd+t")]
    public void Las_pestanas_respetan_el_gesto(string slot, string keys) => Assert.Equal(keys, Keys(Find("pestaña", slot, Free)[0]));

    [Fact]
    public void Pedir_un_lado_por_su_nombre_gana_al_gesto()
    {
        Assert.Equal("ctrl+shift+tab", Keys(Find("pestaña anterior", "onRotateRight", Free)[0]));
        Assert.Equal("cmd+z", Keys(Find("atrás", "onRotateRight", Free)[0]));
        Assert.Equal("ctrl+left", Keys(Find("escritorio izquierda", "onRotateRight", Free)[0]));
    }

    [Theory]
    [InlineData("zoom", "Zoom completo")]
    [InlineData("restablecer", "Zoom completo")]
    [InlineData("cmd 0", "Zoom completo")]
    [InlineData("volumen", "Volumen completo")]
    [InlineData("canción", "Música completa")]
    [InlineData("pestañas", "Pestañas del navegador")]
    public void En_una_perilla_se_ofrece_la_combinacion(string query, string title)
    {
        foreach (var slot in new[] { ControlParts.Turn, "onPress", "onRotateLeft", "onRotateRight", "onTap" })
        {
            var combo = Assert.Single(Find(query, slot, Free), s => s.Title == title);
            Assert.NotNull(combo.Turn);
            Assert.NotNull(combo.Action);
        }
    }

    [Fact]
    public void Una_tecla_o_un_estado_no_ofrecen_combinaciones()
    {
        Assert.DoesNotContain(Find("zoom"), s => s.Turn is not null);
        Assert.DoesNotContain(ActionSearch.Browse(new("onPress", null, Empty, [])).SelectMany(g => g.Items), s => s.Turn is not null);
    }

    [Theory]
    [InlineData("volumen", "onRotateRight", "Subir el volumen")]
    [InlineData("mute", "onPress", "Silenciar o activar el sonido")]
    [InlineData("volumen", ControlParts.Turn, "Volumen del Mac")]
    [InlineData("zoom", ControlParts.Turn, "Zoom")]
    [InlineData("play", "onPress", "Reproducir o pausar")]
    [InlineData("canción", "onPress", "Reproducir o pausar")]
    [InlineData("canción", "onRotateLeft", "Reproducir o pausar")]
    [InlineData("canción", "onTap", "Reproducir o pausar")]
    [InlineData("tema", "onPress", "Canción siguiente")]
    [InlineData("tema", "onRotateRight", "Canción siguiente")]
    [InlineData("tema", "onTap", "Canción siguiente")]
    [InlineData("pestañas", "onPress", "Nueva pestaña")]
    [InlineData("pestañas", "onTap", "Nueva pestaña")]
    [InlineData("pestañas", "onRotateLeft", "Pestaña anterior")]
    [InlineData("pestañas", "onRotateRight", "Pestaña siguiente")]
    [InlineData("agrandar", ControlParts.Turn, "Zoom")]
    [InlineData("achicar", ControlParts.Turn, "Zoom")]
    public void La_combinacion_no_desplaza_al_primero(string query, string slot, string title) =>
        Assert.Equal(title, Find(query, slot, Free)[0].Title);

    [Theory]
    [InlineData("zoom completo")]
    [InlineData("pestañas del navegador")]
    [InlineData("volumen completo")]
    public void La_combinacion_nombrada_va_primero(string query)
    {
        foreach (var slot in new[] { ControlParts.Turn, "onPress", "onRotateLeft", "onTap" })
        {
            Assert.Equal(query, Find(query, slot, Free)[0].Title, ignoreCase: true);
        }
    }

    [Fact]
    public void Con_una_sola_palabra_va_segunda() => Assert.Equal("Zoom completo", Find("zoom", "onPress", Free)[1].Title);

    [Fact]
    public void Sin_otro_resultado_va_primera() => Assert.Equal("Zoom completo", Find("restablecer", ControlParts.Turn, Free)[0].Title);

    [Fact]
    public void La_combinacion_avisa_de_los_aspectos_que_presionan_otra_cosa()
    {
        var profile = ProfileOps.SetStates(Empty, 0, Knob, [new ControlState(), new ControlState { OnPress = new MediaAction { Command = "next" } }]);
        var use = SuggestionEdit.Use(profile, 0, Knob);
        Assert.Contains("presionar seguirá haciendo lo suyo", Find("zoom completo", "onPress", use)[0].Detail);
        Assert.DoesNotContain("seguirá", Find("zoom completo", "onPress", Free)[0].Detail);
    }

    [Fact]
    public void Los_atajos_de_Finder_lo_dicen()
    {
        Assert.Equal("En Finder · Aprieta ⌘⌫", Find("borrar").Single(s => Keys(s) == "cmd+delete").Detail);
        Assert.All(ShortcutIndex.All, s => Assert.Equal(s.Category == "Finder", s.Suggestion.Detail.StartsWith("En Finder · ", StringComparison.Ordinal)));
    }

    [Fact]
    public void El_detalle_dice_cada_gesto_y_lo_que_reemplaza()
    {
        var free = Find("zoom completo", "onPress", Free)[0].Detail;
        Assert.Contains("alejar y acercar", free);
        Assert.Contains("volver al tamaño real", free);
        Assert.DoesNotContain("Reemplaza", free);

        var used = new KnobUse(new AudioVolumeAction { Step = -5 }, null, new HotkeyAction { Keys = "cmd+0" });
        Assert.EndsWith("Reemplaza lo que ya hace al girar a la izquierda.", Find("zoom completo", "onPress", used)[0].Detail);
    }

    [Fact]
    public void Zoom_completo_deja_las_tres_acciones_y_un_Deshacer_las_quita()
    {
        var state = new EditorState(Empty, "1");
        var combo = Find("zoom completo", "onRotateRight", Free)[0];
        var pointer = ActionPointer.Of(0, Knob, "onRotateRight");

        Assert.True(state.Apply(p => SuggestionEdit.SetActions(p, 0, Knob, pointer, combo)));

        var use = SuggestionEdit.Use(state.Profile, 0, Knob);
        Assert.Equal(new HotkeyAction { Keys = "cmd+-" }, use.Left);
        Assert.Equal(new HotkeyAction { Keys = "cmd+=" }, use.Right);
        Assert.Equal(new HotkeyAction { Keys = "cmd+0" }, use.Press);

        Assert.True(state.Undo());
        Assert.Equal(Free, SuggestionEdit.Use(state.Profile, 0, Knob));
        Assert.False(state.Undo());
    }

    [Fact]
    public void Ningun_atajo_usa_una_tecla_desconocida()
    {
        var actions = ShortcutIndex.All.Select(s => s.Keys).Concat(ShortcutIndex.Combos
            .SelectMany(c => new[] { c.Left, c.Right, c.Press }).OfType<HotkeyAction>().Select(a => a.Keys!));
        Assert.All(actions, keys => Assert.True(KeyShortcut.TryParse(keys, out _, out var error), error));
    }

    [Fact]
    public void El_indice_no_repite_atajos_ni_nombres()
    {
        Assert.Equal(ShortcutIndex.All.Count, ShortcutIndex.All.Select(s => HotkeyParts.Parse(s.Keys).Format()).Distinct().Count());
        Assert.Equal(ShortcutIndex.All.Count, ShortcutIndex.All.Select(s => s.Title).Distinct().Count());
        Assert.Equal(
            ["Zoom", "Edición", "Navegador", "Ventanas y escritorios", "Finder", "Captura", "Sistema"],
            ShortcutIndex.All.Select(s => s.Category).Distinct());
    }

    [Fact]
    public void Ver_todo_agrupa_el_indice_y_en_Al_girar_los_pares()
    {
        var key = ActionSearch.Browse(new("onPress", null, Empty, []));
        Assert.Equal(ShortcutIndex.All.Count, key.Sum(g => g.Items.Count));

        var turn = ActionSearch.Browse(new(ControlParts.Turn, null, Empty, []) { Knob = Free });
        Assert.All(turn.SelectMany(g => g.Items), s => Assert.NotNull(s.Turn));
        Assert.Contains(turn.SelectMany(g => g.Items), s => s.Title == "Zoom completo");
    }

    [Theory]
    [InlineData("copiar", "cmd+c")]
    [InlineData("pegar", "cmd+v")]
    [InlineData("deshacer", "cmd+z")]
    [InlineData("captura", "shift+cmd+4")]
    [InlineData("buscar", "cmd+space")]
    [InlineData("cerrar", "cmd+w")]
    [InlineData("pestaña", "cmd+t")]
    [InlineData("ventanas", "ctrl+up")]
    public void Lo_de_siempre_sigue_primero(string query, string keys) => Assert.Equal(keys, Keys(Find(query)[0]));
}
