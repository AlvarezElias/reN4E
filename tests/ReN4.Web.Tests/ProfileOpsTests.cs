using ReN4.Core.Actions;
using ReN4.Core.Json;
using ReN4.Core.Model;
using ReN4.Core.Validation;
using ReN4.Web.Editing;

namespace ReN4.Web.Tests;

public class ProfileOpsTests
{
    private static ActionPointer Press(string coordinate) =>
        ActionPointer.Of(0, new ControlRef(ControlKind.Key, coordinate), "onPress");

    [Fact]
    public void Lee_y_escribe_una_accion_por_su_puntero()
    {
        var profile = Samples.Small();
        Assert.IsType<UrlOpenAction>(ProfileOps.GetAction(profile, Press("1,1")));

        var changed = ProfileOps.SetAction(profile, Press("2,3"), new MediaAction { Command = "next" });
        Assert.IsType<MediaAction>(ProfileOps.GetAction(changed, Press("2,3")));
        Assert.Null(ProfileOps.GetAction(profile, Press("2,3")));
    }

    [Fact]
    public void Quitar_la_ultima_accion_de_una_tecla_vacia_la_elimina_del_json()
    {
        var profile = Samples.Small();
        var emptied = ProfileOps.SetAction(profile, Press("1,1"), null);
        var key = emptied.Pages[0].Keys!["1,1"];
        Assert.Equal("Web", key.Title);

        emptied = ProfileOps.UpdateKey(emptied, 0, "1,1", k => k with { Title = null });
        Assert.False(emptied.Pages[0].Keys!.ContainsKey("1,1"));
        Assert.DoesNotContain("1,1", ProfileJson.Serialize(emptied));
    }

    [Fact]
    public void Si_no_queda_ninguna_tecla_desaparece_el_diccionario()
    {
        var profile = Samples.Small();
        profile = ProfileOps.UpdateKey(profile, 0, "1,1", _ => new KeySpec());
        profile = ProfileOps.UpdateKey(profile, 0, "1,2", _ => new KeySpec());
        Assert.Null(profile.Pages[0].Keys);
    }

    [Fact]
    public void Una_edicion_sin_efecto_devuelve_la_misma_instancia()
    {
        var profile = Samples.Small();
        Assert.Same(profile, ProfileOps.UpdateKey(profile, 0, "1,1", k => k));
        Assert.Same(profile, ProfileOps.SetAction(profile, Press("3,3"), null));
        Assert.Same(profile, ProfileOps.SetAction(profile, ActionPointer.Of(7, ControlRef.Key(1, 1), "onPress"), null));
    }

    [Fact]
    public void Edita_perillas_zonas_y_franja()
    {
        var profile = Samples.Small();
        profile = ProfileOps.SetAction(profile, ActionPointer.Of(0, ControlRef.Knob(2), "onRotateLeft"), new AudioVolumeAction { Step = -2 });
        profile = ProfileOps.SetAction(profile, ActionPointer.Of(0, ControlRef.Zone(3), "onTap"), new PageNextAction());
        profile = ProfileOps.SetAction(profile, ActionPointer.Of(0, ControlRef.Strip, "onSwipeRight"), new PagePreviousAction());

        Assert.IsType<AudioVolumeAction>(profile.Pages[0].Knobs!["2"].OnRotateLeft);
        Assert.IsType<PageNextAction>(profile.Pages[0].Strip!.Zones!["3"].OnTap);
        Assert.IsType<PagePreviousAction>(profile.Pages[0].Strip!.OnSwipeRight);

        profile = ProfileOps.SetAction(profile, ActionPointer.Of(0, ControlRef.Zone(3), "onTap"), null);
        profile = ProfileOps.SetAction(profile, ActionPointer.Of(0, ControlRef.Strip, "onSwipeRight"), null);
        Assert.Null(profile.Pages[0].Strip);
    }

    [Fact]
    public void Edita_pasos_anidados_de_una_secuencia()
    {
        var pointer = Press("1,1");
        var profile = ProfileOps.SetAction(Samples.Small(), pointer, new SequenceAction { Steps = [] });
        profile = ProfileOps.AddStep(profile, pointer, new UrlOpenAction { Url = "https://a.example" });
        profile = ProfileOps.AddStep(profile, pointer, new SequenceAction { Steps = [] });
        profile = ProfileOps.AddStep(profile, pointer.Step(1), new DelayAction { Milliseconds = 100 });

        var inner = ProfileOps.GetAction(profile, pointer.Step(1).Step(0));
        Assert.IsType<DelayAction>(inner);

        profile = ProfileOps.SetAction(profile, pointer.Step(1).Step(0), new DelayAction { Milliseconds = 900 });
        Assert.Equal(900, ((DelayAction)ProfileOps.GetAction(profile, pointer.Step(1).Step(0))!).Milliseconds);
        Assert.DoesNotContain(ProfileValidator.Validate(profile), i => i.Path.Contains("/steps/1/steps/0"));
    }

    [Fact]
    public void Agrega_quita_y_reordena_pasos()
    {
        var pointer = Press("1,1");
        var profile = ProfileOps.SetAction(Samples.Small(), pointer, new SequenceAction { Steps = [new MediaAction { Command = "next" }] });
        profile = ProfileOps.AddStep(profile, pointer, new DelayAction { Milliseconds = 10 });
        profile = ProfileOps.AddStep(profile, pointer, new MediaAction { Command = "previous" });

        profile = ProfileOps.MoveStep(profile, pointer, 2, -1);
        var steps = ((SequenceAction)ProfileOps.GetAction(profile, pointer)!).Steps!;
        Assert.Equal(["media", "media", "delay"], steps.Select(s => s.Type));
        Assert.Equal("previous", ((MediaAction)steps[1]).Command);

        profile = ProfileOps.RemoveStep(profile, pointer, 1);
        Assert.Equal(2, ((SequenceAction)ProfileOps.GetAction(profile, pointer)!).Steps!.Count);
    }

    [Fact]
    public void Mover_un_paso_fuera_de_rango_no_hace_nada()
    {
        var pointer = Press("1,1");
        var profile = ProfileOps.SetAction(Samples.Small(), pointer, new SequenceAction { Steps = [new DelayAction { Milliseconds = 1 }] });
        Assert.Same(profile, ProfileOps.MoveStep(profile, pointer, 0, -1));
        Assert.Same(profile, ProfileOps.MoveStep(profile, pointer, 0, 1));
        Assert.Same(profile, ProfileOps.RemoveStep(profile, pointer, 5));
    }

    [Fact]
    public void Intercambia_dos_teclas_y_mueve_una_a_un_hueco()
    {
        var profile = ProfileOps.SwapKeys(Samples.Small(), 0, "1,1", "1,2");
        Assert.Equal("Vol", profile.Pages[0].Keys!["1,1"].Title);
        Assert.Equal("Web", profile.Pages[0].Keys!["1,2"].Title);

        profile = ProfileOps.SwapKeys(profile, 0, "1,1", "2,5");
        Assert.False(profile.Pages[0].Keys!.ContainsKey("1,1"));
        Assert.Equal("Vol", profile.Pages[0].Keys!["2,5"].Title);
    }

    [Fact]
    public void Intercambiar_dos_huecos_no_cambia_nada()
    {
        var profile = Samples.Small();
        Assert.Same(profile, ProfileOps.SwapKeys(profile, 0, "2,1", "2,2"));
        Assert.Same(profile, ProfileOps.SwapKeys(profile, 0, "1,1", "1,1"));
    }

    [Fact]
    public void Las_paginas_se_crean_renombran_mueven_y_borran()
    {
        var profile = ProfileOps.AddPage(Samples.Small(), "Página nueva");
        Assert.Equal("pagina-nueva", profile.Pages[2].Id);

        profile = ProfileOps.AddPage(profile, "Página nueva");
        Assert.Equal("pagina-nueva-2", profile.Pages[3].Id);

        profile = ProfileOps.RenamePage(profile, 2, "Música");
        Assert.Equal("Música", profile.Pages[2].Name);
        Assert.Equal("pagina-nueva", profile.Pages[2].Id);

        profile = ProfileOps.MovePage(profile, 2, -2);
        Assert.Equal("pagina-nueva", profile.Pages[0].Id);

        profile = ProfileOps.RemovePage(profile, 0);
        Assert.Equal(3, profile.Pages.Count);
    }

    [Fact]
    public void Duplicar_una_pagina_copia_sus_teclas_con_un_id_nuevo()
    {
        var profile = ProfileOps.DuplicatePage(Samples.Small(), 0);
        Assert.Equal(3, profile.Pages.Count);
        Assert.NotEqual(profile.Pages[0].Id, profile.Pages[1].Id);
        Assert.Equal("Web", profile.Pages[1].Keys!["1,1"].Title);
        Assert.DoesNotContain(ProfileValidator.Validate(profile), i => i.Code == IssueCodes.IdDuplicate);
    }

    [Fact]
    public void Las_variables_y_las_apps_se_asignan_y_se_limpian()
    {
        var profile = ProfileOps.SetVariables(Samples.Small(), [new("repo", "~/api")]);
        Assert.Equal("~/api", profile.Variables!["repo"]);
        Assert.Null(ProfileOps.SetVariables(profile, []).Variables);

        profile = ProfileOps.SetActivateApps(profile, ["com.apple.Safari"]);
        Assert.Equal(["com.apple.Safari"], profile.ActivateWhen!.Apps);
        Assert.Null(ProfileOps.SetActivateApps(profile, []).ActivateWhen);
    }

    [Theory]
    [InlineData("Página nueva", "pagina-nueva")]
    [InlineData("  ÁÉÍ  ", "aei")]
    [InlineData("Mi_perfil 2", "mi-perfil-2")]
    [InlineData("¡¡¡", "x")]
    public void El_id_sale_del_nombre(string name, string expected) =>
        Assert.Equal(expected, IdGenerator.Slug(name, "x"));

    [Fact]
    public void El_id_generado_pasa_la_validacion_de_ids()
    {
        foreach (var name in new[] { "Música", "123", "-a-", "Mi perfil (copia)" })
        {
            Assert.True(ProfileValidator.IsValidId(IdGenerator.Slug(name, "perfil")), name);
        }
    }

    [Fact]
    public void Todos_los_tipos_de_accion_del_editor_se_pueden_serializar_y_leer()
    {
        foreach (var kind in ActionKinds.All)
        {
            var profile = ProfileOps.SetAction(Samples.Small(), Press("2,2"), kind.Create());
            var round = ProfileJson.Deserialize(ProfileJson.Serialize(profile))!;
            Assert.Equal(kind.Type, ProfileOps.GetAction(round, Press("2,2"))!.Type);
        }
    }

    [Fact]
    public void El_catalogo_cubre_todos_los_tipos_conocidos_del_nucleo() =>
        Assert.Equal(
            ActionTypes.Known.Keys.Order(StringComparer.Ordinal),
            ActionKinds.All.Select(k => k.Type).Order(StringComparer.Ordinal));

    [Theory]
    [InlineData("/pages/0/keys/1,1/states/1/onPress")]
    [InlineData("/knobs/2/states/1/onPress")]
    public void State_actions_round_trip_including_sequences_and_undo(string path)
    {
        Assert.True(ActionPointer.TryParse(path, out var pointer));
        Assert.Equal(path, pointer.ToString());
        var profile = ProfileOps.SetStates(Samples.Small(), pointer.PageIndex, pointer.Control, [new(), new()]);
        var session = new EditorState(profile, null);
        var action = new SequenceAction { Steps = [new MediaAction { Command = "next" }] };
        Assert.True(session.Apply(p => ProfileOps.SetAction(p, pointer, action)));
        Assert.True(ActionPointer.TryParse(path + "/steps/0", out var step));
        Assert.IsType<MediaAction>(ProfileOps.GetAction(session.Profile, step));
        Assert.True(session.Reveal(path));
        Assert.Equal(1, session.StateIndex);
        Assert.Contains("Estado 2", IssueIndex.Describe(session.Profile, path));
        Assert.True(session.Undo());
        Assert.Null(ProfileOps.GetAction(session.Profile, pointer));
        Assert.True(session.Redo());
        Assert.IsType<SequenceAction>(ProfileOps.GetAction(session.Profile, pointer));
    }

    [Fact]
    public void System_source_switch_preserves_states_and_never_truncates_a_longer_cycle()
    {
        var control = ControlRef.Knob(1);
        var source = new StateSource { Type = "audio.muted" };
        var profile = ProfileOps.SetStateSource(Samples.Small(), -1, control, source);
        Assert.Equal(2, profile.Knobs!["1"].States!.Count);
        Assert.Equal(source, profile.Knobs["1"].StateSource);
        var cycle = ProfileOps.SetStateSource(profile, -1, control, null);
        Assert.Null(cycle.Knobs!["1"].StateSource);
        Assert.Equal(profile.Knobs["1"].States, cycle.Knobs["1"].States);
        var longer = ProfileOps.SetStates(cycle, -1, control, [new(), new(), new()]);
        Assert.Same(longer, ProfileOps.SetStateSource(longer, -1, control, source));
        Assert.Null(ProfileOps.SetStates(profile, -1, control, null).Knobs?.GetValueOrDefault("1"));
    }
}
