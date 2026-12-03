using System.Text.Json.Nodes;
using ReN4.Core.Migration;
using ReN4.Core.Variables;

namespace ReN4.Core.Tests;

public class VariablesAndMigrationTests
{
    private static readonly Dictionary<string, string> Vars = new() { ["repo"] = "~/Source/mi-api", ["n"] = "5" };

    [Fact]
    public void Expands_defined_variables_and_keeps_undefined() =>
        Assert.Equal("5 y ${otra}", VariableExpander.Expand("${n} y ${otra}", Vars));

    [Fact]
    public void Expansion_is_single_pass()
    {
        var vars = new Dictionary<string, string> { ["a"] = "${b}", ["b"] = "x" };
        Assert.Equal("${b}", VariableExpander.Expand("${a}", vars));
    }

    [Fact]
    public void Expand_without_variables_returns_text() =>
        Assert.Equal("${x}", VariableExpander.Expand("${x}", null));

    [Theory]
    [InlineData("~", "/home/u")]
    [InlineData("~/Source/x", "/home/u/Source/x")]
    [InlineData("~otro/x", "~otro/x")]
    [InlineData("/a/~/b", "/a/~/b")]
    [InlineData("${repo}/src", "/home/u/Source/mi-api/src")]
    public void Tilde_is_expanded_only_at_the_start(string input, string expected) =>
        Assert.Equal(expected, VariableExpander.ExpandPath(input, Vars, "/home/u"));

    [Fact]
    public void Tilde_expansion_tolerates_trailing_slash_in_home() =>
        Assert.Equal("/home/u/x", VariableExpander.ExpandPath("~/x", null, "/home/u/"));

    [Fact]
    public void Finds_references_in_order_and_ignores_malformed()
    {
        Assert.Equal(["a", "b", "a"], VariableExpander.FindReferences("${a}-${b}-${a} ${} ${1x} ${sin cierre"));
        Assert.Empty(VariableExpander.FindReferences(null));
    }

    [Theory]
    [InlineData("repo", true)]
    [InlineData("_x1", true)]
    [InlineData("1x", false)]
    [InlineData("a-b", false)]
    [InlineData("", false)]
    public void Variable_name_rules(string name, bool valid) =>
        Assert.Equal(valid, VariableExpander.IsValidName(name));

    [Fact]
    public void Current_version_needs_no_migration()
    {
        var root = (JsonObject)JsonNode.Parse("""{ "schemaVersion": 1 }""")!;
        Assert.Equal(MigrationStatus.UpToDate, new ProfileMigrator().Migrate(root).Status);
    }

    [Fact]
    public void Newer_version_is_rejected_and_tree_is_untouched()
    {
        var root = (JsonObject)JsonNode.Parse("""{ "schemaVersion": 7, "x": 1 }""")!;
        var result = new ProfileMigrator().Migrate(root);

        Assert.Equal(MigrationStatus.TooNew, result.Status);
        Assert.Contains("Actualiza reN4", result.Message);
        Assert.Equal("""{"schemaVersion":7,"x":1}""", root.ToJsonString());
    }

    [Theory]
    [InlineData("""{ }""")]
    [InlineData("""{ "schemaVersion": "1" }""")]
    [InlineData("""{ "schemaVersion": 0 }""")]
    public void Missing_or_invalid_version_is_rejected(string json) =>
        Assert.Equal(MigrationStatus.Invalid, new ProfileMigrator().Migrate((JsonObject)JsonNode.Parse(json)!).Status);

    private sealed class RenameMigration : IProfileMigration
    {
        public int FromVersion => 1;
        public void Migrate(JsonObject profile)
        {
            profile["name"] = profile["title"]!.DeepClone();
            profile.Remove("title");
        }
    }

    [Fact]
    public void Older_version_is_migrated_step_by_step()
    {
        var root = (JsonObject)JsonNode.Parse("""{ "schemaVersion": 1, "title": "Hola" }""")!;
        var result = new ProfileMigrator([new RenameMigration()], currentVersion: 2).Migrate(root);

        Assert.Equal(MigrationStatus.Migrated, result.Status);
        Assert.Equal(1, result.FromVersion);
        Assert.Equal(2, root["schemaVersion"]!.GetValue<int>());
        Assert.Equal("Hola", root["name"]!.GetValue<string>());
    }

    [Fact]
    public void Missing_migration_step_is_reported()
    {
        var root = (JsonObject)JsonNode.Parse("""{ "schemaVersion": 1 }""")!;
        Assert.Equal(MigrationStatus.MissingStep, new ProfileMigrator(null, currentVersion: 2).Migrate(root).Status);
    }
}
