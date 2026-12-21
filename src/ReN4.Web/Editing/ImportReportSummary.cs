using ReN4.Web.Api;

namespace ReN4.Web.Editing;

/// <summary>Repeated report lines of one kind, shown once with their count.</summary>
/// <param name="Title">What the group says: a fixed title for known codes, else the first line.</param>
public sealed record MessageGroup(string Severity, string Code, string Title, int Count, IReadOnlyList<ReportLine> Lines)
{
    /// <summary>A lone line is shown as it is; only repeats get a count and a folded list.</summary>
    public bool IsRepeated => Count > 1;
}

/// <summary>Unsupported actions that share a type or an integration.</summary>
public sealed record UnsupportedGroup(string Label, int Count);

/// <summary>Turns the long list of an import report into something readable: no dozens of identical lines.</summary>
public static class ImportReportSummary
{
    private static readonly Dictionary<string, string> Titles = new(StringComparer.Ordinal)
    {
        ["streamdock.image-missing"] = "Imagen no encontrada",
        ["streamdock.image-path"] = "Ruta de imagen no permitida",
        ["streamdock.image-rejected"] = "Imagen rechazada (enlace o demasiado grande)",
        ["streamdock.image-svg"] = "Imagen SVG, no soportada",
        ["streamdock.mbg"] = "Imagen .mbg que no se pudo decodificar",
        ["streamdock.page-missing"] = "Página de la lista que no se encontró",
        ["streamdock.page-unreadable"] = "Página que no se pudo leer",
        ["streamdock.skipped-folder"] = "Carpeta que no se pudo leer",
        ["streamdock.profiles-link"] = "Carpeta profiles que es un enlace",
        ["streamdock.profile-skipped"] = "Perfil que no se importó",
        ["streamdock.app-identifier"] = "Perfil que se activa con una app",
        ["streamdock.delays"] = "Pausas entre acciones",
        ["streamdock.strip"] = "Zona táctil",
        ["streamdock.strip-background"] = "Fondo de la zona táctil",
    };

    private static int Rank(string severity) => severity switch { "error" => 0, "warning" => 1, _ => 2 };

    /// <summary>Groups by severity and code. Errors first, then warnings, then notes; bigger groups first within each.</summary>
    public static IReadOnlyList<MessageGroup> GroupMessages(IReadOnlyList<ReportLine> messages) =>
        messages
            .GroupBy(m => (m.Severity, m.Code))
            .Select(g => new MessageGroup(g.Key.Severity, g.Key.Code, TitleFor(g.Key.Code, g.First()), g.Count(), g.ToList()))
            .OrderBy(g => Rank(g.Severity))
            .ThenByDescending(g => g.Count)
            .ToList();

    private static string TitleFor(string code, ReportLine first) => Titles.GetValueOrDefault(code, first.Text);

    /// <summary>The "Lo que no se pudo convertir" list: by integration (for example OBS) when there is one, else by action type.</summary>
    public static IReadOnlyList<UnsupportedGroup> UnsupportedBy(IReadOnlyList<ActionLine>? details) =>
        (details ?? [])
            .Where(d => d.Status == "unsupported")
            .GroupBy(d => d.Group ?? d.SourceType)
            .Select(g => new UnsupportedGroup(g.Key, g.Count()))
            .OrderByDescending(g => g.Count)
            .ThenBy(g => g.Label, StringComparer.Ordinal)
            .ToList();

    /// <summary>How many lines of a repeated group the folded list shows.</summary>
    public const int MaxLinesShown = 50;
}
