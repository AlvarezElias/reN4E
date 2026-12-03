using ReN4.Core.Validation;
using ReN4.Web.Editing;

namespace ReN4.Web.Tests;

public class PointerTests
{
    [Theory]
    [InlineData("/pages/0/keys/1,2/onPress")]
    [InlineData("/pages/3/keys/2,5/onLongPress/steps/1")]
    [InlineData("/pages/0/knobs/4/onRotateLeft")]
    [InlineData("/pages/1/strip/zones/2/onTap")]
    [InlineData("/pages/1/strip/onSwipeLeft")]
    [InlineData("/pages/0/keys/1,1/onPress/steps/2/steps/0")]
    public void Un_puntero_de_accion_va_y_vuelve(string pointer)
    {
        Assert.True(ActionPointer.TryParse(pointer, out var parsed));
        Assert.Equal(pointer, parsed!.ToString());
    }

    [Theory]
    [InlineData("")]
    [InlineData("pages/0/keys/1,1/onPress")]
    [InlineData("/pages/x/keys/1,1/onPress")]
    [InlineData("/pages/0/keys/1,1/onRotateLeft")]
    [InlineData("/pages/0/keys/1,1/onPress/steps")]
    [InlineData("/pages/0/keys/1,1/onPress/pasos/1")]
    [InlineData("/pages/0/keys/1,1")]
    [InlineData("/name")]
    public void Los_punteros_que_no_son_de_accion_se_rechazan(string pointer) =>
        Assert.False(ActionPointer.TryParse(pointer, out _));

    [Fact]
    public void Los_punteros_coinciden_con_los_que_usa_el_nucleo()
    {
        // The strings the validator and the host use must be what the editor builds, or issues would not find their field.
        Assert.Equal("/pages/0/keys/1,2/onPress", ActionPointer.Of(0, ControlRef.Key(1, 2), "onPress").ToString());
        Assert.Equal(JsonPointer.Append("/pages/0/keys", "1,2") + "/onPress", ActionPointer.Of(0, ControlRef.Key(1, 2), "onPress").ToString());
    }

    [Fact]
    public void Un_paso_sabe_cual_es_su_secuencia()
    {
        var step = ActionPointer.Of(0, ControlRef.Key(1, 1), "onPress").Step(2);
        Assert.Equal("/pages/0/keys/1,1/onPress/steps/2", step.ToString());
        Assert.Equal("/pages/0/keys/1,1/onPress/steps", step.Parent().StepsPointer);
        Assert.Equal("/pages/0/keys/1,1/onPress/steps/2/url", step.Pointer("url"));
    }

    [Theory]
    [InlineData("keys/1,2", ControlKind.Key)]
    [InlineData("knobs/3", ControlKind.Knob)]
    [InlineData("strip/zones/4", ControlKind.Zone)]
    [InlineData("strip", ControlKind.Strip)]
    public void Los_nombres_de_control_del_runtime_se_reconocen(string name, ControlKind kind)
    {
        Assert.True(ControlRef.TryParse(name, out var control));
        Assert.Equal(kind, control.Kind);
        Assert.Equal(name, control.Path);
    }

    [Theory]
    [InlineData("")]
    [InlineData("keys/1")]
    [InlineData("keys/a,b")]
    [InlineData("knobs/")]
    [InlineData("zonas/1")]
    public void Los_nombres_de_control_raros_se_rechazan(string name) =>
        Assert.False(ControlRef.TryParse(name, out _));

    [Theory]
    [InlineData("/pages/0/keys/1,2/onPress/url", 0, "keys/1,2", "onPress")]
    [InlineData("/pages/2/knobs/3", 2, "knobs/3", null)]
    [InlineData("/pages/1/strip/zones/4/onTap", 1, "strip/zones/4", "onTap")]
    [InlineData("/pages/1/strip/onSwipeLeft", 1, "strip", "onSwipeLeft")]
    [InlineData("/pages/1/strip", 1, "strip", null)]
    [InlineData("/pages/1/keys/9,9", 1, "keys/9,9", null)]
    public void Ubica_un_problema_en_su_control(string pointer, int page, string control, string? slot)
    {
        var location = PointerLocation.Parse(pointer);
        Assert.Equal(page, location.PageIndex);
        Assert.Equal(control, location.Control!.Value.Path);
        Assert.Equal(slot, location.Slot);
    }

    [Theory]
    [InlineData("/name")]
    [InlineData("/variables/repo")]
    [InlineData("")]
    [InlineData("/pages")]
    public void Un_problema_del_perfil_no_tiene_control(string pointer)
    {
        var location = PointerLocation.Parse(pointer);
        Assert.Null(location.Control);
    }

    [Fact]
    public void Describe_el_lugar_de_un_problema_en_espanol()
    {
        var profile = Samples.Small();
        Assert.Equal("Página \"Principal\" · Tecla 1,2 · Al presionar", IssueIndex.Describe(profile, "/pages/0/keys/1,2/onPress/step"));
        Assert.Equal("Perfil · nombre", IssueIndex.Describe(profile, "/name"));
        Assert.Equal("Variables · repo", IssueIndex.Describe(profile, "/variables/repo"));
        Assert.Equal("Página \"Otra\" · Perilla 2", IssueIndex.Describe(profile, "/pages/1/knobs/2"));
    }

    [Fact]
    public void El_indice_de_problemas_agrupa_por_ruta_y_por_control()
    {
        var index = new IssueIndex(
        [
            new ValidationIssue(IssueSeverity.Error, "/pages/0/keys/1,1/onPress/url", "c", "m"),
            new ValidationIssue(IssueSeverity.Warning, "/pages/0/keys/1,1/onPress", "c", "m"),
            new ValidationIssue(IssueSeverity.Error, "/pages/0/keys/1,10/onPress", "c", "m"),
        ]);
        Assert.Single(index.At("/pages/0/keys/1,1/onPress/url"));
        Assert.Equal(2, index.Within("/pages/0/keys/1,1").Count);
        Assert.True(index.HasErrorsWithin("/pages/0/keys/1,1"));
        Assert.False(index.HasErrorsWithin("/pages/0/keys/1,2"));
        Assert.Equal(2, index.Errors);
        Assert.Equal(1, index.Warnings);
        Assert.Equal("/pages/0/keys/1,1", IssueIndex.ControlPointer(0, ControlRef.Key(1, 1)));
    }
}
