using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using ReN4.Core.Runtime;
using ReN4.Storage;

namespace ReN4.Host.Tests;

internal sealed class FakeClock : TimeProvider
{
    private DateTimeOffset _now = new(2026, 1, 15, 12, 0, 0, TimeSpan.Zero);

    public override DateTimeOffset GetUtcNow() => _now;

    public void Advance(TimeSpan by) => _now += by;
}

/// <summary>A runtime that records the commands it receives. Never touches a device.</summary>
internal sealed class FakeRuntime : IDeckRuntime
{
    public List<string> Calls { get; } = [];

    /// <summary>Runs after each command is recorded (lets a test change things mid-way).</summary>
    public Action<string>? OnCall { get; set; }

    public RuntimeStatus Status { get; set; } = new()
    {
        UserId = "owner",
        Device = new DeviceStatus { Connection = DeviceConnection.Connected, ModelName = "Fake N4E", Brightness = 80 },
    };

    public RuntimeCommandResult Result { get; set; } = RuntimeCommandResult.Success;

    public event Action<RuntimeEvent>? EventRaised;

    public void Raise(RuntimeEvent e) => EventRaised?.Invoke(e);

    public bool HasSubscribers => EventRaised is not null;

    public RuntimeStatus GetStatus() => Status;

    public Task<RuntimeCommandResult> SwitchUserAsync(string userId, CancellationToken cancellationToken = default) =>
        Record($"switch:{userId}");

    public Task<RuntimeCommandResult> ActivateProfileAsync(string profileId, string? pageId = null, CancellationToken cancellationToken = default) =>
        Record($"activate:{profileId}:{pageId}");

    public Task<RuntimeCommandResult> ReloadProfileAsync(string profileId, CancellationToken cancellationToken = default) =>
        Record($"reload:{profileId}");

    public Task<RuntimeCommandResult> SetBrightnessAsync(int value, CancellationToken cancellationToken = default) =>
        Record($"brightness:{value}");

    public Task<RuntimeCommandResult> TestActionAsync(string profileId, string actionPointer, CancellationToken cancellationToken = default) =>
        Record($"test:{profileId}:{actionPointer}");

    private Task<RuntimeCommandResult> Record(string call)
    {
        lock (Calls)
        {
            Calls.Add(call);
        }

        OnCall?.Invoke(call);

        return Task.FromResult(Result);
    }
}

/// <summary>A real Kestrel on 127.0.0.1:0 with a throwaway data folder. Never touches the real reN4 folder.</summary>
internal sealed class TestHost : IAsyncDisposable
{
    private TestHost(string root, RunningHost host, FakeClock clock, FakeRuntime? runtime)
    {
        Root = root;
        Host = host;
        Clock = clock;
        Runtime = runtime;
        Http = new HttpClient(new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false, UseProxy = false })
        {
            BaseAddress = host.BaseUri,
            Timeout = TimeSpan.FromSeconds(30),
        };
    }

    public string Root { get; }

    public RunningHost Host { get; }

    public FakeClock Clock { get; }

    public FakeRuntime? Runtime { get; }

    public HttpClient Http { get; }

    public int Port => Host.Port;

    public string Origin => $"http://127.0.0.1:{Port}";

    public Ren4Database Db => Host.Services.Database;

    public string ProfilesDirectory => Host.Services.Workspace.Current.User.ProfilesDirectory;

    public static string RepoRoot { get; } = FindRepoRoot();

    public static async Task<TestHost> StartAsync(bool fakeRuntime = false, Func<HostOptions, HostOptions>? configure = null, string? root = null)
    {
        root ??= Path.Combine(Path.GetTempPath(), "ren4-host-tests-" + Guid.NewGuid().ToString("N"));
        var clock = new FakeClock();
        FakeRuntime? runtime = fakeRuntime ? new FakeRuntime() : null;
        var options = new HostOptions
        {
            Paths = DataPaths.FromRoot(root),
            Port = 0,
            Clock = clock,
            Quiet = true,
            WebRootPath = Path.Combine(RepoRoot, "src", "ReN4.Host", "wwwroot"),
            RuntimeFactory = runtime is null ? null : _ => runtime,
            // Never read the StreamDock.app that may be installed on the machine running the tests.
            StreamDockAppResources = Path.Combine(root, "sin-streamdock-app"),
        };
        options = configure?.Invoke(options) ?? options;
        var started = await RunningHost.StartAsync(options);
        Assert.True(started.IsSuccess, started.Error);
        return new TestHost(root, started.Value!, clock, runtime);
    }

    public async Task<ApiClient> LoginAsync()
    {
        var code = await IssueCodeAsync();
        using var response = await Http.GetAsync($"/auth?code={code}");
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var cookie = response.Headers.GetValues("Set-Cookie").Single().Split(';')[0];

        using var session = new HttpRequestMessage(HttpMethod.Get, "/api/session");
        session.Headers.Add("Cookie", cookie);
        using var sessionResponse = await Http.SendAsync(session);
        var json = JsonDocument.Parse(await sessionResponse.Content.ReadAsStringAsync()).RootElement;
        return new ApiClient(this, cookie, json.GetProperty("csrfToken").GetString()!);
    }

    public async Task<string> IssueCodeAsync()
    {
        using var content = new StringContent($$"""{ "secret": "{{Host.Secret}}" }""", Encoding.UTF8, "application/json");
        using var response = await Http.PostAsync("/auth/code", content);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.GetProperty("code").GetString()!;
    }

    public void WriteProfile(string id, string json)
    {
        var directory = Path.Combine(ProfilesDirectory, id);
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, "profile.json"), json);
    }

    public async ValueTask DisposeAsync()
    {
        Http.Dispose();
        await Host.DisposeAsync();
        Ren4Database.ReleaseConnections();
        if (Directory.Exists(Root))
        {
            Directory.Delete(Root, recursive: true);
        }
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "ReN4.slnx")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new InvalidOperationException("No se encontró la raíz del repositorio.");
    }
}

/// <summary>A logged-in browser: cookie, CSRF token and the Origin it sends.</summary>
internal sealed class ApiClient(TestHost host, string cookie, string csrf)
{
    public string Cookie { get; } = cookie;

    public string Csrf { get; } = csrf;

    public async Task<HttpResponseMessage> SendAsync(
        HttpMethod method, string path, HttpContent? content = null,
        bool origin = true, bool session = true, string? csrfToken = "default", string? ifMatch = null)
    {
        var request = new HttpRequestMessage(method, path) { Content = content };
        if (origin)
        {
            request.Headers.Add("Origin", host.Origin);
        }

        if (session)
        {
            request.Headers.Add("Cookie", Cookie);
        }

        if (csrfToken is not null)
        {
            request.Headers.Add("X-ReN4-CSRF", csrfToken == "default" ? Csrf : csrfToken);
        }

        if (ifMatch is not null)
        {
            request.Headers.TryAddWithoutValidation("If-Match", ifMatch);
        }

        return await host.Http.SendAsync(request);
    }

    public Task<HttpResponseMessage> GetAsync(string path) => SendAsync(HttpMethod.Get, path);

    public Task<HttpResponseMessage> PostJsonAsync(string path, string json) => SendAsync(HttpMethod.Post, path, Json(json));

    public Task<HttpResponseMessage> PutJsonAsync(string path, string json, string? ifMatch = null) =>
        SendAsync(HttpMethod.Put, path, Json(json), ifMatch: ifMatch);

    public Task<HttpResponseMessage> DeleteAsync(string path) => SendAsync(HttpMethod.Delete, path);

    public static StringContent Json(string json) => new(json, Encoding.UTF8, "application/json");

    public static ByteArrayContent Bytes(byte[] data, string contentType = "application/octet-stream")
    {
        var content = new ByteArrayContent(data);
        content.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        return content;
    }

    public static async Task<JsonElement> ReadAsync(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.Clone();

    /// <summary>Creates a profile through the API and returns its revision.</summary>
    public async Task<string> CreateProfileAsync(string json)
    {
        using var response = await PostJsonAsync("/api/profiles", json);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await ReadAsync(response)).GetProperty("revision").GetString()!;
    }
}

internal static class Profiles
{
    /// <summary>One page, one key with a sensitive terminal command.</summary>
    public static string WithCommand(string id = "demo", string command = "echo hola", string coordinate = "1,1") =>
        $$"""
        { "schemaVersion": 1, "id": "{{id}}", "name": "Demo",
          "pages": [ { "id": "p1", "keys": { "{{coordinate}}": { "title": "A", "onPress": { "type": "terminal.run", "command": "{{command}}" } } } } ] }
        """;

    /// <summary>No sensitive actions.</summary>
    public static string Plain(string id = "demo", string title = "A") =>
        $$"""
        { "schemaVersion": 1, "id": "{{id}}", "name": "Demo",
          "pages": [ { "id": "p1", "keys": { "1,1": { "title": "{{title}}", "onPress": { "type": "media", "command": "playpause" } } } } ] }
        """;

    public static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 0];
}
