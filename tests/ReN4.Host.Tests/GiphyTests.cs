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
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var uri = request.RequestUri!;
            Calls.Add(uri);
            const string item = """{"id":"abc123","username":"demo","images":{"fixed_width":{"url":"https://media2.giphy.com/media/demo.gif?signature=abc&v=1"}}}""";
            const string bad = """{"id":"evil","images":{"fixed_width":{"url":"https://media.giphy.com.example.org/a.gif"}}}""";
            var content = uri.AbsolutePath switch
            {
                "/v1/gifs/search" => """{"data":[""" + item + "," + bad + "]}",
                "/v1/gifs/abc123" => """{"data":""" + item + "}",
                "/media/demo.gif" => "GIF89a",
                _ => throw new InvalidOperationException()
            };
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(content) });
        }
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
