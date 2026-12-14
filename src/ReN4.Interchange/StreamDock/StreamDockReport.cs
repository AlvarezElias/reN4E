using System.Text;

namespace ReN4.Interchange.StreamDock;

public enum ActionStatus
{
    Converted,
    ConvertedWithWarning,
    /// <summary>No equivalent: kept as an unknown action (or dropped when there is no slot for it).</summary>
    Unsupported,
    /// <summary>Visual only (for example the page indicator): nothing to import.</summary>
    Ignored,
}

/// <summary>One source action and what became of it. Locations are readable paths, not file system paths.</summary>
/// <param name="Group">What the report groups unsupported actions by when it is not the type (for example an integration).</param>
public sealed record ActionReportEntry(
    ActionStatus Status,
    string SourceType,
    string SourceLocation,
    string? TargetLocation,
    string Message,
    string? Group = null);

public sealed record StreamDockImportResult(
    bool Success,
    IReadOnlyList<ImportedProfile> Profiles,
    IReadOnlyList<ActionReportEntry> Actions,
    IReadOnlyList<ReportMessage> Messages,
    int SensitiveActionCount)
{
    public int Count(ActionStatus status) => Actions.Count(a => a.Status == status);

    /// <summary>Counts and general messages: what the CLI prints by default.</summary>
    public string ToSummaryText() => Summary(groupMessages: true);

    private string Summary(bool groupMessages)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"Perfiles importados: {Profiles.Count}");
        var replaced = Profiles.Count(p => p.Replaced);
        if (replaced > 0) sb.AppendLine($"Perfiles reemplazados: {replaced}");
        sb.AppendLine($"Acciones: {Count(ActionStatus.Converted)} convertidas, {Count(ActionStatus.ConvertedWithWarning)} con aviso, " +
                      $"{Count(ActionStatus.Unsupported)} no soportadas, {Count(ActionStatus.Ignored)} ignoradas");
        sb.AppendLine($"Acciones sensibles sin aprobar: {SensitiveActionCount}");

        var unsupported = Actions.Where(a => a.Status == ActionStatus.Unsupported)
            .GroupBy(a => a.Group ?? a.SourceType).OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal);
        foreach (var g in unsupported) sb.AppendLine($"  No soportada: {g.Key} ({g.Count()})");

        sb.Append(ReportText.Render(groupMessages ? ReportText.Collapse(Messages) : Messages));
        return sb.ToString();
    }

    /// <summary>The summary plus one line per action.</summary>
    public string ToDetailedText()
    {
        var sb = new StringBuilder(Summary(groupMessages: false));
        sb.AppendLine();
        foreach (var a in Actions)
        {
            var status = a.Status switch
            {
                ActionStatus.Converted => "convertida",
                ActionStatus.ConvertedWithWarning => "con aviso",
                ActionStatus.Unsupported => "no soportada",
                _ => "ignorada",
            };
            sb.AppendLine($"[{status}] {a.SourceType}: {a.SourceLocation} -> {a.TargetLocation ?? "(sin destino)"}: {a.Message}");
        }

        return sb.ToString();
    }
}
