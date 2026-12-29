using ReN4.Web.Editing;

namespace ReN4.Web.Tests;

public class ControlKeysTests
{
    private static readonly ControlRef Uno = ControlRef.Key(1, 1), Dos = ControlRef.Key(1, 2);

    private static EditorState New(ControlRef? selected = null, string? part = null)
    {
        var state = new EditorState(ControlMovesTests.Three(), "rev1", new FakeClock());
        if (selected is { } control) state.Select(control);
        if (part is not null) state.OpenPart(part);
        return state;
    }

    private static readonly string[] Keys = ["copy", "paste", "duplicate", "delete", "menu"];

    [Theory]
    [InlineData(null, false)]
    [InlineData("keys/1,1", false)]
    [InlineData("keys/1,2", true)]
    public void Mientras_se_graba_un_atajo_no_actua_ninguna(string? focused, bool byKeyboard)
    {
        var state = New(Uno, "onPress");
        Assert.All(Keys, key => Assert.Null(ControlKeys.Target(
            new KeyPress(key) { Focused = focused, FocusByKeyboard = byKeyboard, Recording = true }, state, controlTab: true)));
    }

    [Theory]
    [InlineData("onPress")]
    [InlineData("text")]
    [InlineData("image")]
    [InlineData("more")]
    public void Con_una_parte_abierta_y_sin_control_enfocado_no_actua_ninguna(string part)
    {
        var state = New(Uno, part);
        Assert.All(Keys, key => Assert.Null(ControlKeys.Target(new KeyPress(key), state, controlTab: true)));
    }

    [Fact]
    public void Sin_control_enfocado_actuan_sobre_el_elegido_mientras_el_panel_lo_muestre()
    {
        var state = New(Uno);
        Assert.All(Keys, key => Assert.Equal(Uno, ControlKeys.Target(new KeyPress(key), state, controlTab: true)));
        Assert.All(Keys, key => Assert.Null(ControlKeys.Target(new KeyPress(key), state, controlTab: false)));
        Assert.Null(ControlKeys.Target(new KeyPress("delete"), New(), controlTab: true));
        Assert.Null(ControlKeys.Target(new KeyPress("delete"), New(ControlRef.Strip), controlTab: true));
    }

    [Fact]
    public void Con_el_selector_de_imagenes_abierto_pegar_es_suyo_este_donde_este_el_foco()
    {
        foreach (var part in new[] { "image", ControlParts.OfState("image") })
        {
            var state = New(Uno, part);
            Assert.Null(ControlKeys.Target(new KeyPress("paste") { Focused = Uno.Path }, state, controlTab: true));
            Assert.Null(ControlKeys.Target(new KeyPress("paste") { Focused = Dos.Path, FocusByKeyboard = true }, state, controlTab: true));
            // The other keys still mean the focused control, and without the picker in sight so does paste.
            Assert.Equal(Uno, ControlKeys.Target(new KeyPress("copy") { Focused = Uno.Path }, state, controlTab: true));
            Assert.Equal(Uno, ControlKeys.Target(new KeyPress("paste") { Focused = Uno.Path }, state, controlTab: false));
        }
    }

    [Fact]
    public void Un_foco_que_quedo_en_un_control_no_elegido_y_sin_anillo_no_cuenta()
    {
        var press = new KeyPress("delete") { Focused = Dos.Path };
        Assert.Equal(Uno, ControlKeys.Target(press, New(Uno), controlTab: true));
        // After dropping on a tab or following the N4E nothing is selected: there is nothing to delete.
        Assert.Null(ControlKeys.Target(press, New(), controlTab: true));
        Assert.Equal(Dos, ControlKeys.Target(press with { FocusByKeyboard = true }, New(Uno), controlTab: true));
        Assert.Equal(Dos, ControlKeys.Target(press, New(Dos), controlTab: false));
    }
}
