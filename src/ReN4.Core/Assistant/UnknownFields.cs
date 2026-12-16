using System.Text.Json.Nodes;
using ReN4.Core.Json;
using ReN4.Core.Model;
using ReN4.Core.Validation;

namespace ReN4.Core.Assistant;

/// <summary>
/// Finds fields a profile has in its JSON that the model does not know. The reader ignores them without a word, so an
/// assistant that wrote <c>"label"</c> instead of <c>"title"</c> would get a profile that silently lacks it.
/// </summary>
public static class UnknownFields
{
    /// <summary>Warnings for each field of <paramref name="raw"/> that is lost when <paramref name="profile"/> is written back.</summary>
    public static IReadOnlyList<ValidationIssue> Find(JsonObject raw, Profile profile)
    {
        var issues = new List<ValidationIssue>();
        if (JsonNode.Parse(ProfileJson.Serialize(profile)) is JsonObject canonical)
        {
            Walk(raw, canonical, "", issues);
        }

        return issues;
    }

    private static void Walk(JsonNode? raw, JsonNode? canonical, string path, List<ValidationIssue> issues)
    {
        switch (raw)
        {
            case JsonObject rawObject when canonical is JsonObject canonicalObject:
                foreach (var (name, value) in rawObject)
                {
                    if (value is null)
                    {
                        continue;
                    }

                    var child = JsonPointer.Append(path, name);
                    if (!canonicalObject.TryGetPropertyValue(name, out var found) || found is null)
                    {
                        issues.Add(new(IssueSeverity.Warning, child, IssueCodes.FieldUnknown,
                            $"El campo \"{name}\" no existe en este lugar y se ignora."));
                        continue;
                    }

                    // Free-form maps (variables, env) and unknown actions keep whatever they hold.
                    Walk(value, found, child, issues);
                }

                break;
            case JsonArray rawArray when canonical is JsonArray canonicalArray && rawArray.Count == canonicalArray.Count:
                for (var i = 0; i < rawArray.Count; i++)
                {
                    Walk(rawArray[i], canonicalArray[i], JsonPointer.Append(path, i), issues);
                }

                break;
        }
    }
}
