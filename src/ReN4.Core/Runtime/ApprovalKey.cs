using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ReN4.Core.Actions;
using ReN4.Core.Json;
using ReN4.Core.Variables;

namespace ReN4.Core.Runtime;

/// <summary>
/// Content hash that approves a sensitive action. The engine and the host must compute it the same way.
/// It covers the action's JSON and the values of the variables it uses, so editing either one
/// (including a variable defined elsewhere in the profile) requires a new approval. It does not
/// depend on where the action sits, so moving a key keeps its approval.
/// </summary>
public static class ApprovalKey
{
    /// <summary>The action's JSON with variables left as written: what the hash covers before adding their values.</summary>
    public static string ActionJson(ProfileAction action) =>
        JsonSerializer.Serialize(action, ProfileJsonContext.Default.ProfileAction);

    public static string Compute(ProfileAction action, IReadOnlyDictionary<string, string>? variables)
    {
        var json = ActionJson(action);

        var text = new StringBuilder(json);
        foreach (var name in VariableExpander.FindReferences(json).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal))
        {
            var value = variables is not null && variables.TryGetValue(name, out var v) ? v : "";
            text.Append('\n').Append(name).Append('=').Append(value);
        }

        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())));
    }
}
