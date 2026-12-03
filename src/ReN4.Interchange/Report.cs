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

/// <summary>A profile written (or ready to be written) by an import.</summary>
public sealed record ImportedProfile(string SourceId, string Id, string Name, bool Renamed);

internal static class ReportText
{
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
