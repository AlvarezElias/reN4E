using System.Net;
using ReN4.Core.Json;
using ReN4.Core.Model;
using ReN4.Host.Profiles;

namespace ReN4.Host.Tests;

/// <summary>Sensitive actions in the knobs and strip shared by every page are approved like any other.</summary>
public class CommonControlApprovalTests
{
    private const string Profile = """
        { "schemaVersion": 1, "id": "demo", "name": "Demo",
          "knobs": { "1": { "onPress": { "type": "terminal.run", "command": "uno" },
                            "onRotateLeft": { "type": "media", "command": "previous" } } },
          "strip": { "zones": { "2": { "onTap": { "type": "terminal.run", "command": "dos" } } },
                     "onSwipeLeft": { "type": "terminal.run", "command": "tres" } },
          "pages": [ { "id": "p1", "keys": { "1,1": { "onPress": { "type": "terminal.run", "command": "cuatro" } } },
                       "knobs": { "2": { "onPress": { "type": "terminal.run", "command": "cinco" } } } } ] }
        """;

    [Fact]
    public void Collect_lists_common_actions_first_with_profile_level_paths()
    {
        var found = SensitiveActions.Collect(ProfileJson.Deserialize(Profile)!);

        Assert.Equal(
            ["/knobs/1/onPress", "/strip/zones/2/onTap", "/strip/onSwipeLeft", "/pages/0/keys/1,1/onPress", "/pages/0/knobs/2/onPress"],
            found.Select(a => a.Path));
        var common = found.Take(3).ToList();
        Assert.All(common, a => Assert.Equal("", a.PageId));
        Assert.Equal(["knobs/1", "strip/zones/2", "strip"], common.Select(a => a.Control));
        Assert.Equal("p1", found[3].PageId);
    }

    [Fact]
    public void Collect_skips_safe_common_actions()
    {
        var found = SensitiveActions.Collect(ProfileJson.Deserialize(Profile)!);
        Assert.DoesNotContain(found, a => a.Path == "/knobs/1/onRotateLeft");
    }

    [Fact]
    public async Task The_api_lists_and_approves_a_common_action_by_its_path()
    {
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();
        await client.CreateProfileAsync(Profile);

        using var list = await client.GetAsync("/api/profiles/demo/approvals");
        var items = (await ApiClient.ReadAsync(list)).EnumerateArray().ToList();
        Assert.Equal(5, items.Count);
        Assert.Equal("/knobs/1/onPress", items[0].GetProperty("path").GetString());
        Assert.Equal("", items[0].GetProperty("pageId").GetString());

        using var approve = await client.PostJsonAsync("/api/approvals", """{ "profileId": "demo", "path": "/knobs/1/onPress" }""");
        Assert.Equal(HttpStatusCode.OK, approve.StatusCode);

        var profile = ProfileJson.Deserialize(await File.ReadAllTextAsync(Path.Combine(host.ProfilesDirectory, "demo", "profile.json")))!;
        Assert.True(host.Db.Approvals.IsApproved("owner", ReN4.Core.Runtime.ApprovalKey.Compute(profile.Knobs!["1"].OnPress!, profile.Variables)));
    }

    [Fact]
    public async Task Approving_all_from_the_command_line_covers_the_common_actions()
    {
        using var home = new CliHome();
        await using var host = await TestHost.StartAsync(fakeRuntime: true, root: home.Root);
        host.WriteProfile("demo", Profile);

        var result = await home.RunAsync("approve", "demo", "--all");

        Assert.Equal(0, result.Exit);
        Assert.Contains("Aprobadas 5 acción(es) de \"demo\":", result.Out);
        Assert.Contains("/knobs/1/onPress", result.Out);
        Assert.Contains("/strip/onSwipeLeft", result.Out);
    }

    [Fact]
    public void Hidden_states_have_distinct_approval_locations()
    {
        var profile = ProfileJson.Deserialize("""
            {"id":"demo","name":"Demo","knobs":{"1":{"states":[{},{"onPress":{"type":"hotkey","keys":"cmd+j"}}]}},
             "pages":[{"id":"a","keys":{"1,1":{"states":[{},{"onPress":{"type":"hotkey","keys":"cmd+k"}}]}}}]}
            """)!;
        Assert.Equal(["/knobs/1/states/1/onPress", "/pages/0/keys/1,1/states/1/onPress"],
            SensitiveActions.Collect(profile).Select(a => a.Path));
    }
}
