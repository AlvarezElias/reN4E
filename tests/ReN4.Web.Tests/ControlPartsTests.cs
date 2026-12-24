using ReN4.Core.Actions;
using ReN4.Core.Model;
using ReN4.Web.Editing;

namespace ReN4.Web.Tests;

public class ControlPartsTests
{
    private static EditorState State() => new(new Profile
    {
        Id = "p", Name = "P",
        Pages =
        [
            new Page
            {
                Id = "a",
                Keys = new Dictionary<string, KeySpec>
                {
                    ["1,1"] = new() { Title = "Uno", States = [new(), new()] },
                    ["1,2"] = new() { Title = "Dos" },
                },
            },
            new Page { Id = "b" },
        ],
    }, "r1");

    [Theory]
    [InlineData("/pages/0/keys/1,1/title", "text")]
    [InlineData("/pages/0/keys/1,1/icon/file", "image")]
    [InlineData("/pages/0/keys/1,1/style/background", "background")]
    [InlineData("/pages/0/keys/1,1/style/titleSize", "text")]
    [InlineData("/pages/0/keys/1,1/onPress/url", "onPress")]
    [InlineData("/pages/0/keys/1,1/states/1/title", "states/text")]
    [InlineData("/pages/0/keys/1,1/states/1/onPress", "states/onPress")]
    [InlineData("/pages/0/keys/1,1", null)]
    public void Un_problema_abre_la_parte_donde_se_arregla(string pointer, string? part)
    {
        var state = State();
        Assert.True(state.Reveal(pointer));
        Assert.Equal(part, state.Part);
        Assert.Equal(ControlRef.Key(1, 1), state.Selected);
    }

    [Fact]
    public void De_un_aspecto_se_vuelve_a_la_lista_de_aspectos()
    {
        Assert.Equal("states", ControlParts.Parent("states/text"));
        Assert.Null(ControlParts.Parent("states"));
        Assert.Null(ControlParts.Parent("text"));
    }

    [Fact]
    public void Cambiar_de_control_o_de_pagina_cierra_la_parte()
    {
        var state = State();
        state.Select(ControlRef.Key(1, 1));
        state.OpenPart(ControlParts.Text);
        state.Select(ControlRef.Key(1, 2));
        Assert.Null(state.Part);
        state.OpenPart(ControlParts.Text);
        state.SelectPage(1);
        Assert.Null(state.Part);
    }

    [Fact]
    public void Una_accion_recien_elegida_no_se_marca_como_error_hasta_cerrarla()
    {
        var state = State();
        state.Select(ControlRef.Key(1, 2));
        state.OpenPart("onPress");
        state.Apply(p => ProfileOps.SetAction(p, ActionPointer.Of(0, ControlRef.Key(1, 2), "onPress"), new UrlOpenAction { Url = "" }));
        state.BeginAction("/pages/0/keys/1,2/onPress");
        Assert.Equal(0, state.Issues.Errors);
        Assert.True(state.AllIssues.Errors > 0);
        state.OpenPart(null);
        Assert.True(state.Issues.Errors > 0);
    }

    [Fact]
    public void Una_perilla_y_su_pantalla_se_eligen_juntas()
    {
        var state = State();
        state.Select(ControlRef.Zone(2));
        Assert.True(state.IsSelected(ControlRef.Knob(2)));
        Assert.False(state.IsSelected(ControlRef.Knob(1)));
    }

    [Fact]
    public void Mover_y_deshacer_conservan_la_pagina_abierta()
    {
        var state = State();
        state.SelectPage(1);
        state.MovePage(0, 1);
        Assert.Equal(("b", 0), (state.CurrentPage!.Id, state.PageIndex));
        state.Undo();
        Assert.Equal(("b", 1), (state.CurrentPage!.Id, state.PageIndex));
    }
}
