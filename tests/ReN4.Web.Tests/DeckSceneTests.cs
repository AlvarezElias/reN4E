using System.Buffers.Binary;
using System.Text.Json;
using ReN4.Core.Actions;
using ReN4.Core.Model;
using ReN4.Core.Runtime;
using ReN4.Web.Api;
using ReN4.Web.Editing;
using ReN4.Web.Live;

namespace ReN4.Web.Tests;

public class DeckSceneTests
{
    private static EditorState State() => new(new Profile
    {
        Id = "demo",
        Name = "Demo",
        Knobs = new Dictionary<string, KnobSpec> { ["1"] = new() { Title = "Volumen", OnPress = new AudioMuteAction { Mode = "toggle" } } },
        Pages =
        [
            new Page
            {
                Id = "a",
                Keys = new Dictionary<string, KeySpec>
                {
                    ["1,1"] = new() { Title = "Correo", Icon = new IconSpec { File = "assets/correo.png" } },
                    ["1,2"] = new() { Icon = new IconSpec { File = "../fuera.png" } },
                },
            },
        ],
    }, null);

    private static IReadOnlyList<DeckItem> Items(EditorState state, Func<ControlRef, bool>? pending = null) =>
        DeckItems.For(state, pending ?? (_ => false));

    private static LiveState Live(DeviceConnection connection = DeviceConnection.Connected)
    {
        var live = new LiveState(new FakeClock());
        live.SetConnected(true);
        live.SetStatus(Status(connection));
        return live;
    }

    private static RuntimeStatus Status(DeviceConnection connection) => new()
    {
        UserId = "owner",
        ActiveProfileId = "demo",
        ActivePageId = "a",
        Device = new DeviceStatus { Connection = connection },
    };

    private static void Send(LiveState live, string control, ControlInput input, int count = 1) =>
        live.Apply(new ControlInputEvent { At = DateTimeOffset.UnixEpoch, Control = control, Input = input, Count = count });

    [Fact]
    public void Cada_control_tiene_su_elemento_y_un_nombre_accesible()
    {
        var items = Items(State(), control => control == ControlRef.Key(1, 1));

        Assert.Equal(19, items.Count);
        Assert.Equal("Tecla 1,1, Correo. Requiere aprobación", items[0].Label);
        Assert.Equal("Tecla 2,5, vacía", items[9].Label);
        Assert.True(items[9].IsEmpty);
        Assert.Equal("Zona 1 de la franja táctil, muestra Volumen. Común a todas las páginas", items[10].Label);
        Assert.Equal("Perilla 1, Volumen. Común a todas las páginas", items[14].Label);
        Assert.False(items[14].IsEmpty);
        Assert.True(items[15].IsEmpty);
        Assert.Equal(ControlRef.Strip, items[^1].Control);
    }

    [Fact]
    public void Un_icono_que_sale_de_la_carpeta_del_perfil_no_se_muestra()
    {
        var state = State();
        var items = Items(state);
        Assert.Equal("assets/correo.png", DeckItems.SafeIcon(state.Profile, items[0].Screen));
        Assert.Null(DeckItems.SafeIcon(state.Profile, items[1].Screen));
        Assert.Null(DeckItems.SafeIcon(state.Profile, null));
    }

    [Fact]
    public void La_escena_lleva_pantallas_seleccion_y_movimientos()
    {
        var state = State();
        var live = Live();
        Send(live, "keys/1,1", ControlInput.Down);
        Send(live, "knobs/1", ControlInput.RotateLeft, 3);

        var scene = DeckScene.Build(Items(state), ControlRef.Knob(1), live, live.IsLit, screen => DeckItems.SafeIcon(state.Profile, screen));

        Assert.Equal(14, scene.Screens.Count);
        Assert.Equal("assets/correo.png", scene.Screens[0].Image);
        Assert.True(scene.Screens[9].Empty);
        Assert.False(scene.Screens[10].Empty);
        Assert.Equal("knobs/1", scene.Selected);
        Assert.Equal(["keys/1,1"], scene.Held);
        Assert.Equal(["keys/1,1", "knobs/1"], scene.Lit);
        Assert.Equal(new ControlMotion(-3, 0), scene.Motion["knobs/1"]);
        Assert.Equal(DeviceLink.Connected, scene.Link);

        // The names deck3d.js reads.
        using var json = JsonDocument.Parse(JsonSerializer.Serialize(scene, WebJsonContext.Default.DeckScene));
        Assert.Equal("Connected", json.RootElement.GetProperty("link").GetString());
        Assert.Equal(-3, json.RootElement.GetProperty("motion").GetProperty("knobs/1").GetProperty("turned").GetInt32());
        Assert.Equal("Correo", json.RootElement.GetProperty("screens")[0].GetProperty("title")[0].GetProperty("text").GetString());
    }

    [Fact]
    public void Los_movimientos_son_totales_y_sobreviven_a_un_toque_rapido()
    {
        var live = Live();
        Send(live, "keys/1,1", ControlInput.Down);
        Send(live, "keys/1,1", ControlInput.Up);
        Send(live, "knobs/2", ControlInput.RotateRight, 4);
        Send(live, "knobs/2", ControlInput.RotateLeft);
        Send(live, "knobs/2", ControlInput.Down);
        Send(live, "strip/zones/3", ControlInput.Tap);

        Assert.False(live.IsHeld(ControlRef.Key(1, 1)));
        Assert.Equal(new ControlMotion(0, 1), live.MotionOf(ControlRef.Key(1, 1)));
        Assert.Equal(new ControlMotion(3, 1), live.MotionOf(ControlRef.Knob(2)));
        Assert.Equal(new ControlMotion(0, 1), live.MotionOf(ControlRef.Zone(3)));
        Assert.Equal(default, live.MotionOf(ControlRef.Knob(1)));
    }

    [Theory]
    [InlineData(DeviceConnection.Connected, DeviceLink.Connected, "ok")]
    [InlineData(DeviceConnection.Connecting, DeviceLink.Connecting, "wait")]
    [InlineData(DeviceConnection.Disconnected, DeviceLink.Disconnected, "off")]
    public void El_puerto_PD_refleja_la_conexion_del_equipo(DeviceConnection connection, DeviceLink link, string css)
    {
        var live = Live(connection);
        Assert.Equal(link, live.Link);
        Assert.Equal(css, PortText.Css(live.Link));
    }

    [Fact]
    public void Sin_senal_de_reN4_no_se_afirma_que_el_equipo_este_desconectado()
    {
        var live = Live();
        live.SetConnected(false);
        Assert.Equal(DeviceLink.Unknown, live.Link);
        Assert.Contains("no se sabe", PortText.Long(live.Link));
    }

    [Fact]
    public void El_modelo_tiene_todas_las_piezas_que_mueve_el_editor()
    {
        var names = ModelNodeNames();
        string[] needed =
        [
            "Panel", "Cable_PD", "Mark_PD", "Label_PD", "Port_PD", "Port_USB3_C", "Port_USB3_A1", "Port_USB3_A2",
            .. ControlRef.AllKeys().Select(key => key.Id.Replace(',', '_')).SelectMany(id => new[] { $"Key_{id}", $"KeyCap_{id}", $"KeyScreen_{id}" }),
            .. Enumerable.Range(1, DeckItems.Dials).SelectMany(n => new[] { $"Knob_{n}", $"KnobCollar_{n}", $"ZoneScreen_{n}" }),
        ];
        Assert.Empty(needed.Except(names));
    }

    private static HashSet<string> ModelNodeNames()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "ReN4.slnx"))) folder = folder.Parent;
        var glb = File.ReadAllBytes(Path.Combine(folder!.FullName, "src", "ReN4.Web", "wwwroot", "models", "n4e.glb"));

        // A GLB starts with a 12-byte header and the length and type of its JSON chunk.
        var length = BinaryPrimitives.ReadInt32LittleEndian(glb.AsSpan(12));
        using var json = JsonDocument.Parse(glb.AsMemory(20, length));
        return [.. json.RootElement.GetProperty("nodes").EnumerateArray().Select(node => node.GetProperty("name").GetString()!)];
    }
}
