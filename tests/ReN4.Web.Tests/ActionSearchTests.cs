using ReN4.Core.Actions;
using ReN4.Core.Model;
using ReN4.Core.Runtime;
using ReN4.Web.Editing;

namespace ReN4.Web.Tests;

public class ActionSearchTests
{
    private static readonly Profile Work = new()
    {
        Id = "trabajo", Name = "Trabajo",
        Pages = [new Page { Id = "uno", Name = "Inicio" }, new Page { Id = "reuniones", Name = "Reuniones" }],
    };

    private static readonly InstalledApp[] Installed =
    [
        new("Notas", "com.apple.Notes"), new("Spotify", "com.spotify.client"), new("Visual Studio Code", "com.microsoft.VSCode"),
        new("Notas de ejemplo", "org.example.notas"),
    ];

    private static ActionSearchScope Scope(string slot = "onPress", bool apps = true) => new(slot, apps ? Installed : null, Work, []);

    private static ActionSuggestion First(string query, string slot = "onPress", bool apps = true) => ActionSearch.Find(query, Scope(slot, apps))[0];

    [Theory]
    [InlineData("abrir finder", "com.apple.finder")]
    [InlineData("finder", "com.apple.finder")]
    [InlineData("quiero que este botón abra spotify", "com.spotify.client")]
    [InlineData("SPOTIFI", "com.spotify.client")]
    [InlineData("notas", "com.apple.Notes")]
    [InlineData("visual studio", "com.microsoft.VSCode")]
    [InlineData("code", "com.microsoft.VSCode")]
    public void Encuentra_apps(string query, string id) => Assert.Equal(id, Assert.IsType<AppOpenAction>(First(query).Action).BundleId);

    [Theory]
    [InlineData("quiero que este boton abra la carpeta download usando finder", "~/Downloads")]
    [InlineData("quiero que este botón abra la carpeta de descargas", "~/Downloads")]
    [InlineData("descargas", "~/Downloads")]
    [InlineData("carpeta documentos", "~/Documents")]
    [InlineData("abrir escritorio", "~/Desktop")]
    [InlineData("~/Proyectos/reN4", "~/Proyectos/reN4")]
    public void Encuentra_carpetas(string query, string path) => Assert.Equal(path, Assert.IsType<FileOpenAction>(First(query).Action).Path);

    [Theory]
    [InlineData("subir volumen", 5)]
    [InlineData("subir el volúmen", 5)]
    [InlineData("quiero que baje el volumen", -5)]
    [InlineData("bajar volumen", -5)]
    [InlineData("volumen", 5)]
    public void Encuentra_el_volumen(string query, int step) => Assert.Equal(step, Assert.IsType<AudioVolumeAction>(First(query).Action).Step);

    [Fact]
    public void En_el_giro_a_la_izquierda_volumen_baja() =>
        Assert.Equal(-5, Assert.IsType<AudioVolumeAction>(First("volumen", "onRotateLeft").Action).Step);

    [Theory]
    [InlineData("silenciar micrófono", true)]
    [InlineData("silenciar", null)]
    [InlineData("mute", null)]
    [InlineData("silenciar el mac", null)]
    public void Distingue_sonido_y_microfono(string query, bool? microphone) =>
        Assert.Equal(microphone, Assert.IsType<AudioMuteAction>(First(query).Action).Microphone);

    [Theory]
    [InlineData("cmd shift m", "shift+cmd+m")]
    [InlineData("⌘⇧M", "shift+cmd+m")]
    [InlineData("Control + Espacio", "ctrl+space")]
    [InlineData("copiar", "cmd+c")]
    [InlineData("captura de pantalla", "shift+cmd+4")]
    public void Encuentra_atajos(string query, string keys) => Assert.Equal(keys, Assert.IsType<HotkeyAction>(First(query).Action).Keys);

    [Theory]
    [InlineData("github.com/ejemplo", "https://github.com/ejemplo")]
    [InlineData("abrir https://example.org/a?b=1", "https://example.org/a?b=1")]
    [InlineData("localhost:3000", "http://localhost:3000")]
    [InlineData("youtube", "https://www.youtube.com")]
    public void Encuentra_paginas_web(string query, string url) => Assert.Equal(url, Assert.IsType<UrlOpenAction>(First(query).Action).Url);

    [Fact]
    public void Encuentra_las_paginas_del_perfil()
    {
        Assert.Equal("reuniones", Assert.IsType<PageGotoAction>(First("ir a reuniones").Action).Page);
        Assert.IsType<PageNextAction>(First("pagina siguiente").Action);
    }

    [Fact]
    public void Escribir_usa_el_texto_tal_cual() =>
        Assert.Equal("Hola, ¿Cómo va?", Assert.IsType<TextTypeAction>(First("escribir Hola, ¿Cómo va?").Action).Text);

    [Fact]
    public void Para_girar_ofrece_los_dos_lados()
    {
        var turn = First("volumen", ControlParts.Turn).Turn!.Value;
        Assert.Equal(-5, Assert.IsType<AudioVolumeAction>(turn.Left).Step);
        Assert.Equal(5, Assert.IsType<AudioVolumeAction>(turn.Right).Step);
        Assert.All(ActionSearch.Find("", Scope(ControlParts.Turn)), s => Assert.NotNull(s.Turn));
    }

    [Theory]
    [InlineData("xyzzy")]
    [InlineData("¿?")]
    public void Lo_que_no_conoce_no_inventa_nada(string query) => Assert.Empty(ActionSearch.Find(query, Scope()));

    [Fact]
    public void Sin_permiso_para_leer_apps_conoce_las_del_Mac()
    {
        Assert.Equal("com.apple.Notes", Assert.IsType<AppOpenAction>(First("notes", apps: false).Action).BundleId);
        Assert.DoesNotContain(ActionSearch.Find("spotify", Scope(apps: false)), s => s.Action is AppOpenAction { BundleId: "com.spotify.client" });
    }

    [Theory]
    [InlineData("hola", "holas", 2)]
    [InlineData("spotyfi", "spotify", 0)]
    [InlineData("volumne", "volumen", 2)]
    [InlineData("mapa", "tapa", 0)]
    public void Tolera_un_error_de_tipeo(string typed, string word, int atLeast)
    {
        var score = SearchText.Match(typed, word);
        if (atLeast == 0) Assert.Equal(0, score);
        else Assert.True(score >= atLeast);
    }

    [Fact]
    public void Las_acciones_completas_describen_lo_que_hacen()
    {
        var names = new ActionNames(id => id == "com.spotify.client" ? "Spotify" : id, id => id, id => id);
        Assert.Equal("Abre Spotify", ActionSummary.Describe(new AppOpenAction { BundleId = "com.spotify.client" }, names));
        Assert.Equal("Abre Descargas", ActionSummary.Describe(new FileOpenAction { Path = "~/Downloads" }, names));
        Assert.Equal("Aprieta ⇧⌘M", ActionSummary.Describe(new HotkeyAction { Keys = "cmd+shift+m" }, names));
        Assert.Equal("Baja el volumen", ActionSummary.Describe(new AudioVolumeAction { Step = -5 }, names));
        Assert.Equal("Hace 2 cosas: abre example.org, reproduce o pausa",
            ActionSummary.Describe(new SequenceAction { Steps = [new UrlOpenAction { Url = "https://www.example.org/" }, new MediaAction { Command = "playpause" }] }, names));
        // Every kind needs words of its own, also when it was just picked.
        Assert.All(ActionKinds.All, kind => Assert.NotEmpty(ActionSummary.Describe(kind.Create(), names)));
    }
}
