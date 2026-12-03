using System.Text.Json.Nodes;
using ReN4.Core.Json;
using ReN4.Core.Model;
using ReN4.Core.Validation;

namespace ReN4.Core.Tests;

internal static class TestSupport
{
    public static string RepoRoot { get; } = FindRepoRoot();

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "ReN4.slnx"))) dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("No se encontró la raíz del repositorio.");
    }

    /// <summary>Minimal valid profile with the given JSON as the first page's body (without braces around "id").</summary>
    public static string ProfileJson(string pageBody = "", string extra = "") =>
        $$"""
        { "schemaVersion": 1, "id": "demo", "name": "Demo" {{extra}},
          "pages": [ { "id": "p1" {{(pageBody.Length > 0 ? "," + pageBody : "")}} } ] }
        """;

    public static Profile Parse(string json) => ReN4.Core.Json.ProfileJson.Deserialize(json)!;

    public static IReadOnlyList<ValidationIssue> Validate(string json, ValidationOptions? options = null) =>
        ProfileValidator.Validate(Parse(json), options);

    /// <summary>Validates a profile whose first key "1,1" has the given onPress action JSON.</summary>
    public static IReadOnlyList<ValidationIssue> ValidateAction(string actionJson, string extra = "") =>
        Validate(ProfileJson($$"""  "keys": { "1,1": { "onPress": {{actionJson}} } } """, extra));

    public static bool SameJson(string a, string b) => JsonNode.DeepEquals(JsonNode.Parse(a), JsonNode.Parse(b));

    public static string TempDir()
    {
        var path = Path.Combine(Path.GetTempPath(), "ren4-core-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }
}

internal sealed class TempFolder : IDisposable
{
    public string Path { get; } = TestSupport.TempDir();
    public void Dispose() => Directory.Delete(Path, recursive: true);
}
