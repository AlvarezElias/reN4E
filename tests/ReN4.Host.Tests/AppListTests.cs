using System.Net;

namespace ReN4.Host.Tests;

public class AppListTests
{
    private static readonly byte[] OnePixel = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==");

    [Fact]
    public async Task Listing_requires_opt_in_and_stops_on_revocation()
    {
        var scans = 0;
        await using var host = await TestHost.StartAsync(configure: o => o with
        {
            AppScanner = _ =>
            {
                scans++;
                return [("Editor", "org.example.Editor")];
            },
        });
        var client = await host.LoginAsync();
        var initial = await ApiClient.ReadAsync(await client.GetAsync("/api/apps"));
        Assert.False(initial.GetProperty("enabled").GetBoolean());
        Assert.Empty(initial.GetProperty("apps").EnumerateArray());
        Assert.Equal(0, scans);

        using var consent = await client.PutJsonAsync("/api/apps/settings", """{"enabled":true}""");
        Assert.Equal(HttpStatusCode.OK, consent.StatusCode);
        Assert.Equal(0, scans);
        using var response = await client.GetAsync("/api/apps");
        Assert.True(response.Headers.CacheControl?.NoStore);
        var result = await ApiClient.ReadAsync(response);
        var app = Assert.Single(result.GetProperty("apps").EnumerateArray());
        Assert.Equal("Editor", app.GetProperty("name").GetString());
        Assert.Equal("org.example.Editor", app.GetProperty("bundleId").GetString());
        Assert.Equal(2, app.EnumerateObject().Count());
        Assert.Equal(1, scans);

        using var revoke = await client.PutJsonAsync("/api/apps/settings", """{"enabled":false}""");
        Assert.Equal(HttpStatusCode.OK, revoke.StatusCode);
        var after = await ApiClient.ReadAsync(await client.GetAsync("/api/apps"));
        Assert.Empty(after.GetProperty("apps").EnumerateArray());
        Assert.Equal(1, scans);
    }

    [Fact]
    public async Task Consent_is_per_local_user()
    {
        await using var host = await TestHost.StartAsync(configure: o => o with
        {
            AppScanner = _ => throw new InvalidOperationException(),
        });
        var client = await host.LoginAsync();
        host.Db.Users.Create("ana", "Ana");
        using var enabled = await client.PutJsonAsync("/api/apps/settings", """{"enabled":true}""");
        enabled.EnsureSuccessStatusCode();
        using var switched = await client.PutJsonAsync("/api/users/active", """{"id":"ana"}""");
        switched.EnsureSuccessStatusCode();
        var other = await ApiClient.ReadAsync(await client.GetAsync("/api/apps"));
        Assert.False(other.GetProperty("enabled").GetBoolean());
        Assert.Empty(other.GetProperty("apps").EnumerateArray());
    }

    [Fact]
    public async Task App_list_cannot_be_enabled_without_csrf_token()
    {
        await using var host = await TestHost.StartAsync(configure: o => o with
        {
            AppScanner = _ => throw new InvalidOperationException(),
        });
        var client = await host.LoginAsync();
        using var response = await client.SendAsync(HttpMethod.Put, "/api/apps/settings",
            ApiClient.Json("""{"enabled":true}"""), csrfToken: null);
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.False((await ApiClient.ReadAsync(await client.GetAsync("/api/apps"))).GetProperty("enabled").GetBoolean());
    }

    [Fact]
    public async Task Icons_need_the_same_permission_as_the_list()
    {
        var asked = new List<string>();
        await using var host = await TestHost.StartAsync(configure: o => o with
        {
            AppScanner = _ => [],
            AppIcon = (id, _) =>
            {
                asked.Add(id);
                return id == "org.example.Editor" ? OnePixel : id == "org.example.Rota" ? [1, 2, 3] : null;
            },
        });
        var client = await host.LoginAsync();
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/apps/org.example.Editor/icon")).StatusCode);
        Assert.Empty(asked);

        (await client.PutJsonAsync("/api/apps/settings", """{"enabled":true}""")).EnsureSuccessStatusCode();
        using var icon = await client.GetAsync("/api/apps/org.example.Editor/icon");
        Assert.Equal("image/png", icon.Content.Headers.ContentType?.MediaType);
        Assert.Equal([0x89, 0x50, 0x4E, 0x47], (await icon.Content.ReadAsByteArrayAsync())[..4]);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/apps/org.example.Rota/icon")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/apps/org.example.Otra/icon")).StatusCode);
    }
}
