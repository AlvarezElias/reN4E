using ReN4.Core.Actions;
using ReN4.Core.Json;
using ReN4.Core.Model;
using ReN4.Core.Runtime;
using ReN4.Web.Editing;

namespace ReN4.Web.Tests;

public class ControlMovesTests
{
    // Common to every page: dials 1 (knob and touch) and 2 (knob).
    // Page A: keys 1,1 and 1,2, and its own dial 3. Page B hides dial 1 and has its own version of dial 2.
    // Page C: every key taken.
    internal static Profile Three() => new()
    {
        Id = "demo",
        Name = "Demo",
        Knobs = new Dictionary<string, KnobSpec>
        {
            ["1"] = new() { Title = "Volumen", OnPress = new AudioMuteAction { Mode = "toggle" } },
            ["2"] = new() { Title = "Brillo" },
        },
        Strip = new StripSpec { Zones = new Dictionary<string, ZoneSpec> { ["1"] = new() { OnTap = new MediaAction { Command = "previous" } } } },
        Pages =
        [
            new Page
            {
                Id = "a",
                Name = "A",
                Keys = new Dictionary<string, KeySpec>
                {
                    ["1,1"] = new() { Title = "Uno", OnPress = new TerminalRunAction { Command = "echo uno" } },
                    ["1,2"] = new() { Title = "Dos" },
                },
                Knobs = new Dictionary<string, KnobSpec> { ["3"] = new() { Title = "Zoom" } },
                Strip = new StripSpec { Zones = new Dictionary<string, ZoneSpec> { ["3"] = new() { OnTap = new MediaAction { Command = "next" } } } },
            },
            new Page
            {
                Id = "b",
                Name = "B",
                Knobs = new Dictionary<string, KnobSpec> { ["1"] = new(), ["2"] = new() { Title = "Luz de B" } },
                Strip = new StripSpec { Zones = new Dictionary<string, ZoneSpec> { ["1"] = new() } },
            },
            new Page
            {
                Id = "c",
                Name = "C",
                Keys = ControlRef.AllKeys().ToDictionary(k => k.Id, k => new KeySpec { Title = k.Id }),
            },
        ],
    };

    private const int A = 0, B = 1, C = 2;

    private static Spot Key(int page, int row, int column) => new(page, ControlRef.Key(row, column));

    private static Spot Dial(int page, int number) => new(page, ControlRef.Knob(number));

    private static string? Title(Profile profile, Spot at) =>
        ControlMoves.Read(profile, at) is { } content ? content.Name : null;

    private static (Profile Result, DropPlan Plan) Drop(Profile profile, Spot from, Spot to, bool copy = false)
    {
        var plan = ControlMoves.Plan(profile, from, to, copy)!;
        return (ControlMoves.Apply(profile, plan), plan);
    }

    // ---- keys ----

    [Fact]
    public void Arrastrar_una_tecla_a_un_hueco_la_mueve()
    {
        var (result, plan) = Drop(Three(), Key(A, 1, 1), Key(A, 2, 5));
        Assert.Equal("Mover acá", plan.Verb);
        Assert.Null(Title(result, Key(A, 1, 1)));
        Assert.Equal("Uno", Title(result, Key(A, 2, 5)));
    }

    [Fact]
    public void Arrastrar_sobre_una_tecla_ocupada_las_intercambia()
    {
        var (result, plan) = Drop(Three(), Key(A, 1, 1), Key(A, 1, 2));
        Assert.Equal("Intercambiar con «Dos»", plan.Verb);
        Assert.Equal("Dos", Title(result, Key(A, 1, 1)));
        Assert.Equal("Uno", Title(result, Key(A, 1, 2)));
    }

    [Theory]
    [InlineData(5, "Copiar acá")]
    [InlineData(2, "Copiar y reemplazar")]
    public void Con_Option_copia_y_el_origen_queda(int column, string verb)
    {
        var (result, plan) = Drop(Three(), Key(A, 1, 1), Key(A, 1, column), copy: true);
        Assert.Equal(verb, plan.Verb);
        Assert.Equal("Uno", Title(result, Key(A, 1, 1)));
        Assert.Equal("Uno", Title(result, Key(A, 1, column)));
    }

    [Fact]
    public void No_hay_nada_que_hacer_en_el_mismo_lugar_desde_un_hueco_o_entre_tecla_y_perilla()
    {
        var profile = Three();
        Assert.Null(ControlMoves.Plan(profile, Key(A, 1, 1), Key(A, 1, 1), false));
        Assert.Null(ControlMoves.Plan(profile, Key(A, 2, 2), Key(A, 1, 1), false));
        Assert.Null(ControlMoves.Plan(profile, Key(A, 1, 1), Dial(A, 4), false));
        Assert.Null(ControlMoves.Plan(profile, Dial(A, 3), Key(A, 2, 2), false));
    }

    [Fact]
    public void Una_tecla_va_a_otra_pagina_sin_cambiar_la_accion_ni_pedir_aprobacion_de_nuevo()
    {
        var profile = Three();
        var action = profile.Pages[A].Keys!["1,1"].OnPress!;
        var approved = ApprovalKey.Compute(action, profile.Variables);

        var (result, _) = Drop(profile, Key(A, 1, 1), Key(B, 2, 2));

        Assert.False(result.Pages[A].Keys!.ContainsKey("1,1"));
        var moved = result.Pages[B].Keys!["2,2"].OnPress!;
        Assert.Same(action, moved);
        Assert.Equal(approved, ApprovalKey.Compute(moved, result.Variables));
    }

    // ---- a page's own dials ----

    [Fact]
    public void La_perilla_se_mueve_con_su_pantalla_y_su_toque()
    {
        var (result, _) = Drop(Three(), Dial(A, 3), Dial(A, 4));
        var page = result.Pages[A];
        Assert.Equal(["4"], page.Knobs!.Keys);
        Assert.Equal(["4"], page.Strip!.Zones!.Keys);
        Assert.Equal("Zoom", page.Knobs["4"].Title);
        Assert.Equal("next", ((MediaAction)page.Strip.Zones["4"].OnTap!).Command);
    }

    [Fact]
    public void Las_zonas_de_la_pantalla_valen_por_su_perilla()
    {
        var spot = new Spot(A, ControlRef.Zone(3));
        Assert.Equal(Dial(A, 3), spot);
    }

    // ---- dials every page shares ----

    [Fact]
    public void Mover_una_comun_a_un_hueco_cambia_todas_las_paginas_y_lo_dice()
    {
        var (result, plan) = Drop(Three(), Dial(A, 1), Dial(A, 4));

        Assert.True(plan.Everywhere);
        Assert.Equal("Mover acá en todas las páginas", plan.Verb);
        Assert.Equal(["2", "4"], result.Knobs!.Keys.Order());
        Assert.Equal(["4"], result.Strip!.Zones!.Keys);
        // Page B hid it, and keeps hiding it where it went.
        Assert.True(ProfileOps.KnobIsEmpty(result.Pages[B].Knobs!["4"]));
        Assert.Null(result.Pages[B].Strip!.Zones!["4"].OnTap);
        Assert.False(result.Pages[B].Knobs!.ContainsKey("1"));
        Assert.Null(Title(result, Dial(B, 4)));
        Assert.Equal("Volumen", Title(result, Dial(C, 4)));
        Assert.Null(Title(result, Dial(C, 1)));
    }

    [Fact]
    public void Intercambiar_dos_comunes_se_lleva_lo_que_cada_pagina_hizo_con_ellas()
    {
        var (result, plan) = Drop(Three(), Dial(A, 1), Dial(A, 2));

        Assert.Equal("Intercambiar con «Brillo» en todas las páginas", plan.Verb);
        Assert.Equal("Volumen", result.Knobs!["2"].Title);
        Assert.Equal("Brillo", result.Knobs["1"].Title);
        Assert.NotNull(result.Strip!.Zones!["2"].OnTap);
        Assert.False(result.Strip.Zones.ContainsKey("1"));
        var b = result.Pages[B];
        Assert.Equal("Luz de B", b.Knobs!["1"].Title);
        Assert.True(ProfileOps.KnobIsEmpty(b.Knobs["2"]));
        Assert.Null(Title(result, Dial(B, 2)));
    }

    [Fact]
    public void Mover_una_comun_donde_una_pagina_tiene_la_suya_deja_la_suya_y_la_nombra()
    {
        var profile = Three();
        var (result, plan) = Drop(profile, Dial(C, 1), Dial(C, 3));

        Assert.True(plan.Everywhere);
        Assert.Equal([A], ControlMoves.PagesKeepingOwn(profile, plan));
        Assert.Equal("Zoom", Title(result, Dial(A, 3)));
        Assert.Equal("Volumen", Title(result, Dial(C, 3)));
    }

    [Theory]
    [InlineData(1, 3, "Intercambiar con «Zoom» solo en esta página")]
    [InlineData(3, 1, "Intercambiar con «Volumen» solo en esta página")]
    public void Mezclar_una_comun_con_una_propia_cambia_solo_esta_pagina(int from, int to, string verb)
    {
        var profile = Three();
        var (result, plan) = Drop(profile, Dial(A, from), Dial(A, to));

        Assert.False(plan.Everywhere);
        Assert.Equal(verb, plan.Verb);
        Assert.Same(profile.Knobs, result.Knobs);
        Assert.Same(profile.Strip, result.Strip);
        Assert.Same(profile.Pages[B], result.Pages[B]);
        Assert.Equal("Zoom", Title(result, Dial(A, 1)));
        Assert.Equal("Volumen", Title(result, Dial(A, 3)));
        Assert.Equal("Volumen", Title(result, Dial(C, 1)));
    }

    [Fact]
    public void Mover_lo_propio_de_una_pagina_deja_ver_de_nuevo_la_comun()
    {
        var profile = Three();
        var (result, plan) = Drop(profile, Dial(B, 2), Dial(B, 1));

        Assert.False(plan.Everywhere);
        Assert.Equal("Luz de B", Title(result, Dial(B, 1)));
        Assert.Equal("Brillo", Title(result, Dial(B, 2)));
        Assert.Same(profile.Knobs, result.Knobs);
    }

    [Fact]
    public void Mover_una_comun_a_un_lugar_que_la_pagina_tapa_deja_el_origen_en_blanco()
    {
        // Page B shows dial 2 as it is and hides dial 1.
        var profile = Three();
        var b = profile.Pages[B] with { Knobs = new Dictionary<string, KnobSpec> { ["1"] = new() } };
        profile = profile with { Pages = [profile.Pages[A], b, profile.Pages[C]] };

        var (result, plan) = Drop(profile, Dial(B, 2), Dial(B, 1));

        Assert.False(plan.Everywhere);
        Assert.Equal("Mover acá solo en esta página", plan.Verb);
        Assert.Equal("Brillo", Title(result, Dial(B, 1)));
        Assert.Null(Title(result, Dial(B, 2)));
        Assert.True(ProfileOps.KnobIsEmpty(result.Pages[B].Knobs!["2"]));
        Assert.Equal("Brillo", Title(result, Dial(C, 2)));
    }

    [Fact]
    public void Copiar_sobre_una_comun_la_reemplaza_en_todas()
    {
        var (result, plan) = Drop(Three(), Dial(A, 1), Dial(A, 2), copy: true);

        Assert.Equal("Copiar y reemplazar en todas las páginas", plan.Verb);
        Assert.Equal("Volumen", result.Knobs!["2"].Title);
        Assert.Equal("Volumen", result.Knobs["1"].Title);
        Assert.NotNull(result.Strip!.Zones!["2"].OnTap);
        // B's own version of dial 2 stays B's.
        Assert.Equal("Luz de B", Title(result, Dial(B, 2)));
    }

    // ---- a common dial held while another page opens ----

    [Fact]
    public void Una_comun_soltada_en_el_mismo_lugar_de_otra_pagina_ya_esta()
    {
        var plan = ControlMoves.Plan(Three(), Dial(A, 1), Dial(C, 1), false)!;
        Assert.True(plan.Refused);
        Assert.Equal("Ya está en todas las páginas", plan.Verb);
    }

    [Fact]
    public void Una_comun_llevada_a_otra_pagina_y_a_otra_perilla_vacia_cambia_todas()
    {
        var (result, plan) = Drop(Three(), Dial(A, 1), Dial(C, 4));
        Assert.True(plan.Everywhere);
        Assert.Equal("Volumen", result.Knobs!["4"].Title);
    }

    // Page B hides dial 1 and has its own 2, so dragging those from A cannot move the common ones there.

    [Theory]
    [InlineData(1, 2)]
    [InlineData(2, 2)]
    public void Una_comun_no_reemplaza_sin_opcion_lo_de_una_pagina_que_no_la_usa(int from, int to)
    {
        var profile = Three();
        var (result, plan) = Drop(profile, Dial(A, from), Dial(B, to));

        Assert.True(plan.Refused);
        Assert.Equal($"Acá la perilla {from} no es la común: apretá ⌥ para copiar", plan.Verb);
        Assert.Same(profile, result);
    }

    [Theory]
    [InlineData(1, 4)]
    [InlineData(1, 1)]
    [InlineData(2, 4)]
    public void Sobre_un_lugar_vacio_de_esa_pagina_se_copia_solo_ahi(int from, int to)
    {
        var profile = Three();
        var (result, plan) = Drop(profile, Dial(A, from), Dial(B, to));

        Assert.False(plan.Everywhere);
        Assert.Equal(DropKind.Copy, plan.Kind);
        Assert.Equal("Copiar acá, sin cambiar la común", plan.Verb);
        Assert.Equal(Title(profile, Dial(A, from)), Title(result, Dial(B, to)));
        Assert.Same(profile.Knobs, result.Knobs);
        Assert.Same(profile.Pages[A], result.Pages[A]);
    }

    [Fact]
    public void Con_opcion_la_comun_reemplaza_lo_de_esa_pagina_y_solo_eso()
    {
        var profile = Three();
        var (result, plan) = Drop(profile, Dial(A, 1), Dial(B, 2), copy: true);

        Assert.False(plan.Everywhere);
        Assert.Equal("Copiar y reemplazar, sin cambiar la común", plan.Verb);
        Assert.Equal("Volumen", Title(result, Dial(B, 2)));
        Assert.Same(profile.Knobs, result.Knobs);
        Assert.Same(profile.Pages[A], result.Pages[A]);
    }

    [Fact]
    public void La_pestana_de_una_pagina_que_no_usa_la_comun_pide_abrirla()
    {
        var plan = ControlMoves.PlanOnPage(Three(), Dial(A, 1), B, false)!;

        Assert.True(plan.Refused);
        Assert.Equal("En B la perilla 1 no es la común: esperá para abrirla", plan.Verb);
    }

    [Fact]
    public void La_perilla_propia_va_a_otra_pagina_con_su_toque()
    {
        var (result, _) = Drop(Three(), Dial(A, 3), Dial(C, 4));
        Assert.Null(result.Pages[A].Knobs);
        Assert.Null(result.Pages[A].Strip);
        Assert.Equal("Zoom", result.Pages[C].Knobs!["4"].Title);
        Assert.NotNull(result.Pages[C].Strip!.Zones!["4"].OnTap);
    }

    // ---- onto a tab ----

    [Fact]
    public void Sobre_una_pestana_va_al_mismo_lugar_o_al_primero_libre()
    {
        var profile = Three();
        var free = ControlMoves.PlanOnPage(profile, Key(A, 1, 1), B, false)!;
        Assert.Equal(Key(B, 1, 1), free.To);
        Assert.Equal("Mover a B, tecla 1,1", free.Verb);

        profile = ControlMoves.Apply(profile, free);
        var taken = ControlMoves.PlanOnPage(profile, Key(C, 1, 1), B, true)!;
        Assert.Equal(Key(B, 1, 2), taken.To);
        Assert.Equal("Copiar a B, tecla 1,2", taken.Verb);
    }

    [Fact]
    public void Una_pagina_llena_o_una_perilla_comun_no_se_pueden_soltar_sobre_su_pestana()
    {
        var profile = Three();
        var full = ControlMoves.PlanOnPage(profile, Key(A, 1, 1), C, false)!;
        Assert.True(full.Refused);
        Assert.Equal("C está llena: esperá para abrirla", full.Verb);
        Assert.Same(profile, ControlMoves.Apply(profile, full));

        Assert.True(ControlMoves.PlanOnPage(profile, Dial(A, 1), C, false)!.Refused);
        Assert.Null(ControlMoves.PlanOnPage(profile, Key(A, 1, 1), A, false));
        Assert.Equal("Mover a B, perilla 3", ControlMoves.PlanOnPage(profile, Dial(A, 3), B, false)!.Verb);
    }

    // ---- paste, duplicate and clear ----

    [Fact]
    public void Una_tecla_solo_se_pega_en_una_tecla_y_una_perilla_en_una_perilla()
    {
        var profile = Three();
        var key = ControlMoves.Read(profile, Key(A, 1, 1))!;
        var dial = ControlMoves.Read(profile, Dial(A, 3))!;

        Assert.True(ControlMoves.CanPaste(Key(B, 1, 1), key));
        Assert.False(ControlMoves.CanPaste(Dial(B, 1), key));
        Assert.False(ControlMoves.CanPaste(Key(B, 1, 1), dial));
        Assert.Same(profile, ControlMoves.Paste(profile, Dial(B, 4), key));

        var result = ControlMoves.Paste(profile, Dial(B, 4), dial);
        Assert.Equal("Zoom", Title(result, Dial(B, 4)));
        Assert.NotNull(result.Pages[B].Strip!.Zones!["4"].OnTap);
    }

    [Fact]
    public void Pegar_sobre_una_comun_la_cambia_en_todas()
    {
        var profile = Three();
        var result = ControlMoves.Paste(profile, Dial(A, 1), ControlMoves.Read(profile, Dial(A, 3))!);
        Assert.Equal("Zoom", result.Knobs!["1"].Title);
        Assert.Equal("next", ((MediaAction)result.Strip!.Zones!["1"].OnTap!).Command);
        Assert.Equal("Zoom", Title(result, Dial(C, 1)));
    }

    [Fact]
    public void Duplicar_usa_el_primer_lugar_libre_solo_en_esta_pagina()
    {
        var profile = Three();
        var key = ControlMoves.FreeSlot(profile, A, ControlRef.Key(1, 1))!.Value;
        Assert.Equal(Key(A, 1, 3), key);
        Assert.Equal("Uno", Title(ControlMoves.Duplicate(profile, Key(A, 1, 1), key), key));
        Assert.Null(ControlMoves.FreeSlot(profile, C, ControlRef.Key(1, 1)));

        var dial = ControlMoves.FreeSlot(profile, A, ControlRef.Knob(1))!.Value;
        var result = ControlMoves.Duplicate(profile, Dial(A, 1), dial);
        Assert.Equal(Dial(A, 4), dial);
        Assert.Equal("Volumen", result.Pages[A].Knobs!["4"].Title);
        Assert.NotNull(result.Pages[A].Strip!.Zones!["4"].OnTap);
        Assert.Same(profile.Knobs, result.Knobs);
    }

    [Fact]
    public void Borrar_una_comun_la_quita_de_todas_con_sus_huecos()
    {
        var result = ControlMoves.Clear(Three(), Dial(A, 1));
        Assert.Equal(["2"], result.Knobs!.Keys);
        Assert.Null(result.Strip);
        Assert.False(result.Pages[B].Knobs!.ContainsKey("1"));
        Assert.Null(result.Pages[B].Strip);
    }

    [Fact]
    public void Borrar_lo_propio_de_una_pagina_vuelve_a_mostrar_la_comun()
    {
        var profile = Three();
        var result = ControlMoves.Clear(profile, Dial(B, 2));
        Assert.Equal("Brillo", Title(result, Dial(B, 2)));
        Assert.Same(profile.Knobs, result.Knobs);

        Assert.Null(Title(ControlMoves.Clear(profile, Dial(A, 3)), Dial(A, 3)));
        Assert.Null(ControlMoves.Clear(profile, Key(A, 1, 1)).Pages[A].Keys!.GetValueOrDefault("1,1"));
        Assert.Same(profile, ControlMoves.Clear(profile, Key(A, 2, 2)));
    }

    [Fact]
    public void Borrar_lo_que_queda_de_una_comun_la_tapa_solo_en_esa_pagina()
    {
        var profile = Three();
        // Page B hides the knob and still has the common touch.
        profile = profile with { Pages = [profile.Pages[A], profile.Pages[B] with { Strip = null }, profile.Pages[C]] };

        var result = ControlMoves.Clear(profile, Dial(B, 1));

        Assert.Null(Title(result, Dial(B, 1)));
        Assert.Same(profile.Knobs, result.Knobs);
        Assert.Equal("Volumen", Title(result, Dial(C, 1)));
    }

    [Fact]
    public void Lo_que_resulta_se_puede_guardar()
    {
        var profile = Three();
        foreach (var (from, to) in new[] { (Dial(A, 1), Dial(A, 4)), (Dial(A, 1), Dial(A, 3)), (Dial(A, 3), Dial(B, 1)) })
        {
            var result = Drop(profile, from, to).Result;
            Assert.Empty(ReN4.Core.Validation.ProfileValidator.Validate(result)
                .Where(i => i.Severity == ReN4.Core.Validation.IssueSeverity.Error)
                .Select(i => $"{i.Path}: {i.Message}"));
            Assert.NotNull(ProfileJson.Serialize(result));
        }
    }
}
