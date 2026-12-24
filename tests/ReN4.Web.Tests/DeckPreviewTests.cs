using ReN4.Core.Actions;
using ReN4.Core.Model;
using ReN4.Web.Editing;
using ReN4.Web.Live;

namespace ReN4.Web.Tests;

public class DeckPreviewTests
{
    private static DeckPreview Preview(params string[] pending) => new(new EditorState(new Profile
    {
        Id = "demo",
        Name = "Demo",
        Knobs = new Dictionary<string, KnobSpec>
        {
            ["1"] = new() { Title = "Volumen", OnRotateLeft = new AudioVolumeAction { Step = -5 }, OnPress = new AudioMuteAction { Mode = "toggle" } },
        },
        Strip = new StripSpec { OnSwipeLeft = new PageNextAction() },
        Pages =
        [
            new Page
            {
                Id = "a",
                Name = "Inicio",
                Keys = new Dictionary<string, KeySpec>
                {
                    ["1,1"] = new() { Title = "Correo", Icon = new IconSpec { File = "assets/correo.png" }, OnPress = new AppOpenAction { BundleId = "org.example.Mail" } },
                    ["1,2"] = new() { Icon = new IconSpec { File = "../fuera.png" } },
                },
            },
            new Page { Id = "b" },
        ],
    }, null), file => "/plantilla/" + file, pending);

    [Fact]
    public void Describes_what_a_control_does_with_its_own_or_shared_actions()
    {
        var preview = Preview();

        Assert.Equal([new ActionDetail("Al presionar", "Abrir org.example.Mail")], preview.Describe(ControlRef.Key(1, 1)));
        Assert.Equal(["Al girar a la izquierda", "Al presionar"], preview.Describe(ControlRef.Knob(1)).Select(a => a.Label));
        Assert.Equal("Volumen: bajar 5 %", preview.Describe(ControlRef.Knob(1))[0].Value);
        Assert.Equal("Al tocar", Assert.Single(preview.Describe(ControlRef.Zone(1))).Label);
        Assert.Equal("Al deslizar a la izquierda", Assert.Single(preview.Describe(ControlRef.Strip)).Label);
        Assert.Empty(preview.Describe(ControlRef.Key(2, 5)));

        preview.State.SelectPage(1);
        Assert.Empty(preview.Describe(ControlRef.Key(1, 1)));
        Assert.NotEmpty(preview.Describe(ControlRef.Knob(1)));
    }

    [Fact]
    public void Locates_actions_in_words()
    {
        var preview = Preview();
        Assert.Equal("Inicio · Tecla 1,1 (Correo)", preview.Locate("/pages/0/keys/1,1/onPress"));
        Assert.Equal("Todas las páginas · Perilla 1 (Volumen)", preview.Locate("/knobs/1/onPress"));
    }

    [Fact]
    public void Marks_pending_controls_on_their_page_only()
    {
        var preview = Preview("/pages/0/keys/1,1/onPress", "/knobs/1/onPress");
        Assert.True(preview.IsPending(ControlRef.Key(1, 1)));
        Assert.False(preview.IsPending(ControlRef.Key(1, 2)));
        preview.State.SelectPage(1);
        Assert.False(preview.IsPending(ControlRef.Key(1, 1)));
        Assert.True(preview.IsPending(ControlRef.Knob(1)));
    }

    [Fact]
    public void Is_drawn_connected_and_still_with_its_own_images()
    {
        var preview = Preview();
        var scene = DeckScene.Build(DeckItems.For(preview.State, preview.IsPending), null, null, _ => false, preview.ScreenImageUrl);

        Assert.Equal(DeviceLink.Connected, scene.Link);
        Assert.Empty(scene.Held);
        Assert.Empty(scene.Motion);
        Assert.Equal("/plantilla/assets/correo.png", scene.Screens.Single(s => s.Id == "keys/1,1").Image);
        Assert.Null(scene.Screens.Single(s => s.Id == "keys/1,2").Image);
    }
}
