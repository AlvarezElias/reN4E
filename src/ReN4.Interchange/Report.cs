using System.Text;

namespace ReN4.Interchange;

public enum MessageSeverity
{
    Info,
    Warning,
    Error,
}

/// <summary>A line of an import or export report. Text is in Spanish; <see cref="Code"/> is stable.</summary>
public sealed record ReportMessage(MessageSeverity Severity, string Code, string Text, string? Location = null);

/// <summary>How the actions of one profile fared (StreamDock imports).</summary>
public sealed record ActionCounts(int Converted, int ConvertedWithWarning, int Unsupported, int Ignored);

/// <summary>A profile written (or ready to be written) by an import.</summary>
/// <param name="Replaced">An existing profile with the same id was replaced (StreamDock imports with the replace option).</param>
public sealed record ImportedProfile(string SourceId, string Id, string Name, bool Renamed, bool Replaced = false, ActionCounts? Actions = null);

internal static class ReportText
{
    /// <summary>
    /// Folds the warnings and notes that repeat (same severity and code) into their first line plus a count, so a
    /// big import does not print the same message dozens of times. Errors are never folded.
    /// </summary>
    public static IEnumerable<ReportMessage> Collapse(IReadOnlyList<ReportMessage> messages)
    {
        var groups = messages
            .Select((m, i) => (Message: m, Index: i))
            .GroupBy(x => x.Message.Severity == MessageSeverity.Error ? (object)x.Index : (x.Message.Severity, x.Message.Code))
            .OrderBy(g => g.First().Index);
        foreach (var group in groups)
        {
            var first = group.First().Message;
            var extra = group.Count() - 1;
            yield return extra == 0
                ? first
                : first with { Text = $"{first.Text} (y {extra} más del mismo tipo)" };
        }
    }

    public static string Render(IEnumerable<ReportMessage> messages)
    {
        var sb = new StringBuilder();
        foreach (var m in messages)
        {
            var tag = m.Severity switch
            {
                MessageSeverity.Error => "ERROR",
                MessageSeverity.Warning => "AVISO",
                _ => "INFO",
            };
            sb.Append('[').Append(tag).Append("] ").Append(m.Text);
            if (m.Location is { Length: > 0 }) sb.Append(" (").Append(m.Location).Append(')');
            sb.AppendLine();
        }

        return sb.ToString();
    }
}
