using System.Collections.Concurrent;
using ReN4.Core.Runtime;
using ReN4.Host.Profiles;
using ReN4.Host.Runtime;
using ReN4.Storage;

namespace ReN4.Host.Tests;

public class OfflineWatchTests
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(10);

    private sealed class Listener
    {
        private readonly ConcurrentQueue<ProfileReloadedEvent> _events = new();

        public Listener(IDeckRuntime runtime) =>
            runtime.EventRaised += e =>
            {
                if (e is ProfileReloadedEvent reloaded)
                {
                    _events.Enqueue(reloaded);
                }
            };

        public int Count => _events.Count;

        public async Task<ProfileReloadedEvent> NextAsync(Func<ProfileReloadedEvent, bool> match)
        {
            var deadline = DateTime.UtcNow + Limit;
            while (DateTime.UtcNow < deadline)
            {
                if (_events.FirstOrDefault(match) is { } found)
                {
                    return found;
                }

                await Task.Delay(20);
            }

            throw new TimeoutException("No llegó el evento de perfil esperado.");
        }
    }

    private static void Write(TestHost host, string id, string json)
    {
        var directory = Path.Combine(host.ProfilesDirectory, id);
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, "profile.json"), json);
    }

    [Fact]
    public async Task Un_perfil_nuevo_en_la_carpeta_produce_el_evento_con_su_revision()
    {
        await using var host = await TestHost.StartAsync();
        var listener = new Listener(host.Host.Services.Runtime);

        Write(host, "demo", Profiles.Plain());

        var reloaded = await listener.NextAsync(e => e.ProfileId == "demo");
        Assert.False(string.IsNullOrEmpty(reloaded.Revision));
        Assert.Equal(reloaded.Revision, host.Host.Services.Runtime.GetStatus().Profiles.Single(p => p.Id == "demo").Revision);
    }

    [Fact]
    public async Task Cambiar_un_profile_json_a_mano_avisa_con_la_revision_nueva()
    {
        await using var host = await TestHost.StartAsync();
        Write(host, "demo", Profiles.Plain());
        await host.Host.Services.Runtime.ReloadProfileAsync("demo");
        var before = host.Host.Services.Runtime.GetStatus().Profiles.Single().Revision;
        var listener = new Listener(host.Host.Services.Runtime);

        Write(host, "demo", Profiles.Plain(title: "Otro título"));

        var reloaded = await listener.NextAsync(e => e.ProfileId == "demo");
        Assert.NotEqual(before, reloaded.Revision);
    }

    [Fact]
    public async Task Borrar_el_perfil_avisa_sin_revision()
    {
        await using var host = await TestHost.StartAsync();
        Write(host, "demo", Profiles.Plain());
        await host.Host.Services.Runtime.ReloadProfileAsync("demo");
        var listener = new Listener(host.Host.Services.Runtime);

        Directory.Delete(Path.Combine(host.ProfilesDirectory, "demo"), recursive: true);

        var reloaded = await listener.NextAsync(e => e.ProfileId == "demo");
        Assert.Null(reloaded.Revision);
        Assert.Empty(host.Host.Services.Runtime.GetStatus().Profiles);
    }

    [Fact]
    public async Task Varias_escrituras_seguidas_se_juntan_en_un_solo_aviso()
    {
        await using var host = await TestHost.StartAsync();
        var listener = new Listener(host.Host.Services.Runtime);

        for (var i = 0; i < 5; i++)
        {
            Write(host, "demo", Profiles.Plain(title: "T" + i));
        }

        await listener.NextAsync(e => e.ProfileId == "demo");
        await Task.Delay(800);
        Assert.Equal(1, listener.Count);
    }

    [Fact]
    public async Task Lo_que_guarda_el_propio_editor_no_se_anuncia_dos_veces()
    {
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();
        var listener = new Listener(host.Host.Services.Runtime);

        await client.CreateProfileAsync(Profiles.Plain());
        await Task.Delay(1000);

        Assert.Equal(1, listener.Count);
    }

    [Fact]
    public async Task Al_cambiar_de_usuario_se_observa_la_carpeta_del_nuevo()
    {
        await using var host = await TestHost.StartAsync();
        host.Db.Users.Create("ana", "Ana");
        var runtime = host.Host.Services.Runtime;
        Assert.True((await runtime.SwitchUserAsync("ana")).Ok);
        var listener = new Listener(runtime);

        var directory = Path.Combine(host.Host.Services.Workspace.Current.User.ProfilesDirectory, "de-ana");
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, "profile.json"), Profiles.Plain(id: "de-ana"));

        await listener.NextAsync(e => e.ProfileId == "de-ana");
    }

    [Fact]
    public async Task Despues_de_liberar_el_runtime_ya_no_hay_eventos()
    {
        var root = Path.Combine(Path.GetTempPath(), "ren4-watch-tests-" + Guid.NewGuid().ToString("N"));
        var paths = DataPaths.FromRoot(root);
        var opened = Ren4Database.Open(paths, TimeProvider.System);
        Assert.True(opened.IsSuccess, opened.Error);
        try
        {
            var db = opened.Value!;
            db.Users.EnsureOwner("tester");
            var workspace = UserWorkspace.Create(db, null).Value!;
            var runtime = new OfflineDeckRuntime(db, workspace, new ProfileCatalog(db, workspace), TimeProvider.System, TimeSpan.FromMilliseconds(30));
            await runtime.InitializeAsync();
            var listener = new Listener(runtime);

            runtime.Dispose();
            var directory = Path.Combine(workspace.Current.User.ProfilesDirectory, "demo");
            Directory.CreateDirectory(directory);
            File.WriteAllText(Path.Combine(directory, "profile.json"), Profiles.Plain());
            await Task.Delay(600);

            Assert.Equal(0, listener.Count);
            runtime.Dispose();
        }
        finally
        {
            Ren4Database.ReleaseConnections();
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }
}
