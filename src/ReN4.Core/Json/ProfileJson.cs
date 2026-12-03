using System.Text;
using System.Text.Json;
using System.Text.Encodings.Web;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization.Metadata;
using ReN4.Core.Model;
using ReN4.Core.Validation;

namespace ReN4.Core.Json;

/// <summary>Reading and writing profiles as JSON. Always goes through source-generated metadata.</summary>
public static class ProfileJson
{
    // The generated context cannot set an encoder, so the options are copied from it. Accents and emoji
    // stay readable in the file; the output is still valid JSON for any reader.
    private static readonly JsonSerializerOptions ReadableOptions = new(ProfileJsonContext.Default.Options)
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static string Serialize(Profile profile) =>
        ReadableJson.RestoreEmoji(JsonSerializer.Serialize(profile, (JsonTypeInfo<Profile>)ReadableOptions.GetTypeInfo(typeof(Profile))));

    public static Profile? Deserialize(string json) =>
        JsonSerializer.Deserialize(json, ProfileJsonContext.Default.Profile);

    public static Profile? Deserialize(JsonNode node) =>
        node.Deserialize(ProfileJsonContext.Default.Profile);

    /// <summary>Parses without throwing; a failure comes back as a Spanish issue.</summary>
    public static bool TryDeserialize(JsonNode node, out Profile? profile, out ValidationIssue? issue)
    {
        try
        {
            profile = Deserialize(node);
            issue = profile is null
                ? new ValidationIssue(IssueSeverity.Error, "", IssueCodes.JsonInvalid, "El archivo del perfil está vacío.")
                : null;
            return profile is not null;
        }
        catch (JsonException ex)
        {
            profile = null;
            issue = new ValidationIssue(
                IssueSeverity.Error,
                JsonPointer.FromJsonPath(ex.Path),
                IssueCodes.JsonInvalid,
                "El perfil tiene un formato incorrecto: un campo tiene un tipo de dato que no corresponde.");
            return false;
        }
    }

    /// <summary>Parses raw bytes into a JSON tree; a failure comes back as a Spanish issue.</summary>
    public static bool TryParseNode(ReadOnlySpan<byte> utf8, out JsonNode? node, out ValidationIssue? issue)
    {
        if (utf8.StartsWith<byte>([0xEF, 0xBB, 0xBF]))
        {
            utf8 = utf8[3..];
        }

        try
        {
            node = JsonNode.Parse(utf8, documentOptions: new JsonDocumentOptions
            {
                CommentHandling = JsonCommentHandling.Skip,
                AllowTrailingCommas = true,
            });
            issue = node is JsonObject
                ? null
                : new ValidationIssue(IssueSeverity.Error, "", IssueCodes.JsonInvalid, "El perfil debe ser un objeto JSON.");
            return issue is null;
        }
        catch (Exception ex) when (ex is JsonException or ArgumentException)
        {
            node = null;
            var where = ex is JsonException { LineNumber: { } line } ? $" (línea {line + 1})" : "";
            issue = new ValidationIssue(IssueSeverity.Error, "", IssueCodes.JsonInvalid, $"El archivo no es un JSON válido{where}.");
            return false;
        }
    }

    public static byte[] ToFileBytes(Profile profile) =>
        new UTF8Encoding(false).GetBytes(Serialize(profile) + "\n");
}
