using System.Text;

namespace ReN4.Core.Validation;

public enum IssueSeverity
{
    Warning,
    Error,
}

/// <summary>A problem found in a profile. <see cref="Path"/> is a JSON Pointer (RFC 6901).</summary>
public sealed record ValidationIssue(IssueSeverity Severity, string Path, string Code, string Message);

public static class IssueCodes
{
    public const string JsonInvalid = "json.invalid";
    public const string FileNotFound = "file.not-found";
    public const string SchemaUnsupported = "schema.unsupported-version";
    public const string SchemaTooNew = "schema.too-new";
    public const string MigrationMissing = "schema.migration-missing";
    public const string IdInvalid = "id.invalid";
    public const string IdDuplicate = "id.duplicate";
    public const string IdMismatch = "id.mismatch";
    public const string IdExists = "id.exists";
    public const string NameMissing = "name.missing";
    public const string StatesInvalid = "states.invalid";
    public const string PagesEmpty = "pages.empty";
    public const string KeyInvalid = "key.invalid-coordinate";
    public const string KeyOutOfRange = "key.out-of-range";
    public const string KnobOutOfRange = "knob.out-of-range";
    public const string ZoneOutOfRange = "zone.out-of-range";
    public const string FieldMissing = "field.missing";
    public const string ValueInvalid = "value.invalid";
    public const string OutOfRange = "value.out-of-range";
    public const string PathNotRelative = "path.not-relative";
    public const string AssetMissing = "asset.missing";
    public const string VariableUndefined = "variable.undefined";
    public const string VariableInvalid = "variable.invalid-name";
    public const string PageNotFound = "reference.page-not-found";
    public const string ProfileNotFound = "reference.profile-not-found";
    public const string ActionUnknown = "action.unknown";
    public const string FieldUnknown = "field.unknown";
    public const string ActionTooDeep = "action.too-deep";
    public const string SaveConflict = "save.conflict";
    public const string SaveInvalid = "save.invalid";
}

public static class ValidationIssues
{
    public static bool HasErrors(this IEnumerable<ValidationIssue> issues) =>
        issues.Any(i => i.Severity == IssueSeverity.Error);
}

public static class JsonPointer
{
    /// <summary>Appends a segment, escaping "~" and "/" as RFC 6901 requires.</summary>
    public static string Append(string pointer, string segment) =>
        pointer + "/" + segment.Replace("~", "~0").Replace("/", "~1");

    public static string Append(string pointer, int index) => pointer + "/" + index;

    /// <summary>Converts "$.pages[0].keys['1,2']" style paths from System.Text.Json into a pointer.</summary>
    public static string FromJsonPath(string? path)
    {
        if (string.IsNullOrEmpty(path) || path == "$") return "";
        var result = new StringBuilder();
        var segment = new StringBuilder();
        void Flush()
        {
            if (segment.Length > 0) result.Append('/').Append(segment.ToString().Replace("~", "~0").Replace("/", "~1"));
            segment.Clear();
        }

        for (var i = 0; i < path.Length; i++)
        {
            var c = path[i];
            switch (c)
            {
                case '$':
                    break;
                case '.':
                case '[':
                    Flush();
                    break;
                case ']':
                    Flush();
                    break;
                case '\'':
                    break;
                default:
                    segment.Append(c);
                    break;
            }
        }

        Flush();
        return result.ToString();
    }
}

internal static class DictionaryExtensions
{
    public static IEnumerable<KeyValuePair<string, TValue>> OrEmpty<TValue>(this IReadOnlyDictionary<string, TValue>? source) =>
        source ?? (IEnumerable<KeyValuePair<string, TValue>>)[];
}
