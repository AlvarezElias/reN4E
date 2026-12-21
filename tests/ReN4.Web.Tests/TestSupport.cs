using System.Net;
using System.Text;
using ReN4.Core.Actions;
using ReN4.Core.Json;
using ReN4.Core.Model;

namespace ReN4.Web.Tests;

internal sealed class FakeClock : TimeProvider
{
    private DateTimeOffset _now = new(2026, 1, 15, 12, 0, 0, TimeSpan.Zero);

    public override DateTimeOffset GetUtcNow() => _now;

    public void Advance(TimeSpan by) => _now += by;
}

/// <summary>Answers requests with whatever the test queued, and remembers what it was asked.</summary>
internal sealed class FakeHandler : HttpMessageHandler
{
    private readonly Queue<Func<HttpRequestMessage, Task<HttpResponseMessage>>> _responses = new();

    public List<RecordedRequest> Requests { get; } = [];

    public FakeHandler Enqueue(Func<HttpRequestMessage, HttpResponseMessage> response)
    {
        _responses.Enqueue(request => Task.FromResult(response(request)));
        return this;
    }

    public FakeHandler DelayResponse(Task<HttpResponseMessage> response)
    {
        _responses.Enqueue(_ => response);
        return this;
    }

    public FakeHandler Json(HttpStatusCode status, string json) =>
        Enqueue(_ => new HttpResponseMessage(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") });

    public FakeHandler Status(HttpStatusCode status) => Enqueue(_ => new HttpResponseMessage(status));

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
        Requests.Add(new RecordedRequest(
            request.Method.Method,
            request.RequestUri!.ToString(),
            body,
            request.Headers.ToDictionary(h => h.Key, h => string.Join(",", h.Value), StringComparer.OrdinalIgnoreCase)));
        if (_responses.Count == 0) throw new HttpRequestException("sin respuesta preparada");
        return await _responses.Dequeue()(request);
    }
}

internal sealed record RecordedRequest(string Method, string Url, string? Body, Dictionary<string, string> Headers);

internal static class Samples
{
    public static Profile Small() => new()
    {
        Id = "demo",
        Name = "Demo",
        Pages =
        [
            new Page
            {
                Id = "principal",
                Name = "Principal",
                Keys = new Dictionary<string, KeySpec>
                {
                    ["1,1"] = new() { Title = "Web", OnPress = new UrlOpenAction { Url = "https://example.com" } },
                    ["1,2"] = new() { Title = "Vol", OnPress = new AudioVolumeAction { Step = 5 } },
                },
            },
            new Page { Id = "otra", Name = "Otra" },
        ],
    };

    public static string SmallJson() => ProfileJson.Serialize(Small());

    public static string DocumentJson(Profile profile, string revision = "rev1", string status = "loaded") =>
        $$"""{"id":"{{profile.Id}}","status":"{{status}}","revision":"{{revision}}","profile":{{ProfileJson.Serialize(profile)}},"issues":[]}""";

    public static string RepoRoot { get; } = FindRepoRoot();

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
