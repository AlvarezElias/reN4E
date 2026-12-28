using System.Net;
using ReN4.Host.Api;

namespace ReN4.Host.Tests;

public class GiphyTests
{
    private sealed class Keys : IGiphyKeys
    {
        public string? Value;
        public string? Read(string user) => Value;
        public bool Save(string user, string? value) { Value = value; return true; }
    }

    private sealed class Service : HttpMessageHandler
    {
        public readonly List<Uri> Calls = [];
        public Action? DuringDownload { get; set; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var uri = request.RequestUri!;
            Calls.Add(uri);
            if (uri.AbsolutePath == "/media/demo.gif") DuringDownload?.Invoke();
            const string item = """{"id":"abc123","username":"demo","images":{"fixed_width":{"url":"https://media2.giphy.com/media/demo.gif?signature=abc&v=1"},"fixed_width_still":{"url":"https://media2.giphy.com/media/demo_s.gif"}}}""";
            const string bad = """{"id":"evil","images":{"fixed_width":{"url":"https://media.giphy.com.example.org/a.gif"},"fixed_width_still":{"url":"https://media.giphy.com/a_s.gif"}}}""";
            const string noStill = """{"id":"moving","images":{"fixed_width":{"url":"https://media.giphy.com/media/b.gif"},"fixed_width_still":{"url":"https://media.giphy.com.example.org/b_s.gif"}}}""";
            var content = uri.AbsolutePath switch
            {
                "/v1/gifs/search" => """{"data":[""" + item + "," + bad + "," + noStill + "]}",
                "/v1/gifs/abc123" => """{"data":""" + item + "}",
                "/media/demo.gif" => "GIF89a",
                _ => throw new InvalidOperationException()
            };
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(content) });
        }
    }

    [Fact]
    public async Task Revocation_during_download_discards_the_response_and_logs_only_measurements()
    {
        var service = new Service();
        using var http = new HttpClient(service);
        await using var host = await TestHost.StartAsync(configure: o => o with
        {
            GiphyKeys = new Keys(), GiphyClient = http, TraceGif = true,
        });
        var client = await host.LoginAsync();
        var services = host.Host.Services;
        var logs = new List<string>();
        services.Log = logs.Add;
        using var enabled = await client.PutJsonAsync("/api/giphy/settings", """{"key":"test123456"}""");
        using var select = await client.PostJsonAsync("/api/giphy/select/abc123", "{}");
        service.DuringDownload = () => services.Database.Preferences.SetBoolean("owner", "giphy.enabled", false);
        Assert.Null(await GiphyEndpoints.Play(services, "owner", "abc123", default));
        var line = Assert.Single(logs, l => l.StartsWith("gif ", StringComparison.Ordinal));
        Assert.Matches(@"^gif metadata_ms=[0-9.]+ download_ms=[0-9.]+ bytes=6$", line);
    }

    [Fact]
    public async Task Download_requires_selection_and_the_profile_copy_survives_disabling_giphy()
    {
        var service = new Service();
        using var http = new HttpClient(service);
        await using var host = await TestHost.StartAsync(configure: o => o with { GiphyKeys = new Keys(), GiphyClient = http });
        host.WriteProfile("demo", Profiles.Plain());
        var client = await host.LoginAsync();
        const string download = "/api/giphy/download/abc123";
        const string asset = "/api/profiles/demo/assets/assets/giphy-abc123.gif";
        using var enabled = await client.PutJsonAsync("/api/giphy/settings", """{"key":"test123456"}""");
        using var denied = await client.GetAsync(download);
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        Assert.Empty(service.Calls);
        using var select = await client.PostJsonAsync("/api/giphy/select/abc123", "{}");
        using var gif = await client.GetAsync(download);
        Assert.Equal("image/gif", gif.Content.Headers.ContentType?.MediaType);
        var bytes = await gif.Content.ReadAsByteArrayAsync();
        Assert.Equal("GIF89a"u8.ToArray(), bytes);
        using var put = await client.SendAsync(HttpMethod.Put, asset, ApiClient.Bytes(bytes));
        Assert.Equal(HttpStatusCode.NoContent, put.StatusCode);
        using var disabled = await client.PutJsonAsync("/api/giphy/settings", """{"key":null}""");
        using var blocked = await client.GetAsync(download);
        Assert.Equal(HttpStatusCode.Forbidden, blocked.StatusCode);
        using var local = await client.GetAsync(asset);
        Assert.Equal(bytes, await local.Content.ReadAsByteArrayAsync());
        Assert.Equal(2, service.Calls.Count);
    }

    [Fact]
    public async Task Only_selected_ids_can_play_and_only_the_api_receives_the_key()
    {
        var keys = new Keys();
        var service = new Service();
        using var http = new HttpClient(service);
        await using var host = await TestHost.StartAsync(configure: o => o with { GiphyKeys = keys, GiphyClient = http });
        var client = await host.LoginAsync();
        var services = host.Host.Services;
        const string url = "/api/giphy/search?q=fuego";
        using var denied = await client.GetAsync(url);
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        Assert.Empty(service.Calls);
        using var enabled = await client.PutJsonAsync("/api/giphy/settings", """{"key":"test123456"}""");
        Assert.True(enabled.IsSuccessStatusCode);
        Assert.DoesNotContain("test123456", await enabled.Content.ReadAsStringAsync());
        using var search = await client.GetAsync(url);
        var result = await ApiClient.ReadAsync(search);
        var item = Assert.Single(result.GetProperty("items").EnumerateArray());
        Assert.Equal("@demo", item.GetProperty("credit").GetString());
        Assert.Equal("https://media2.giphy.com/media/demo_s.gif", item.GetProperty("still").GetString());
        Assert.Null(await GiphyEndpoints.Play(services, "owner", "abc123", default));
        Assert.Single(service.Calls);
        using var select = await client.PostJsonAsync("/api/giphy/select/abc123", "{}");
        Assert.True(select.IsSuccessStatusCode);
        Assert.NotNull(await GiphyEndpoints.Play(services, "owner", "abc123", default));
        Assert.Equal(3, service.Calls.Count);
        Assert.Contains("api_key=test123456", service.Calls[0].Query);
        Assert.Equal("https://media2.giphy.com/media/demo.gif?signature=abc&v=1", service.Calls[2].AbsoluteUri);
        using var disabled = await client.PutJsonAsync("/api/giphy/settings", """{"key":null}""");
        Assert.Null(keys.Value);
        Assert.Null(await GiphyEndpoints.Play(services, "owner", "abc123", default));
        Assert.Equal(3, service.Calls.Count);
    }
}
