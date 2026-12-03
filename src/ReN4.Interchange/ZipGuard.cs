using System.IO.Compression;

namespace ReN4.Interchange;

/// <summary>Limits and structural checks applied to a <c>.ren4</c> before any byte is extracted.</summary>
public static class ZipGuard
{
    public const int MaxEntries = 2_000;
    public const long MaxTotalBytes = 200L * 1024 * 1024;
    public const long MaxEntryBytes = 32L * 1024 * 1024;
    public const int MaxCompressionRatio = 100;

    private const int UnixTypeMask = 0xF000;
    private const int UnixSymlink = 0xA000;

    /// <summary>Returns one Spanish message per problem; an empty list means the archive may be read.</summary>
    public static IReadOnlyList<ReportMessage> Check(ZipArchive archive)
    {
        var problems = new List<ReportMessage>();
        void Add(string code, string text, string? where = null) =>
            problems.Add(new ReportMessage(MessageSeverity.Error, code, text, where));

        var entries = archive.Entries;
        if (entries.Count > MaxEntries)
        {
            Add("zip.too-many-entries", $"El paquete tiene {entries.Count} entradas; el máximo es {MaxEntries}.");
            return problems;
        }

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        long total = 0;
        foreach (var entry in entries)
        {
            var name = entry.FullName;
            if (NameProblem(name) is { } reason)
            {
                Add("zip.bad-name", $"El paquete contiene una ruta no permitida ({reason}).", Printable(name));
                continue;
            }

            if (!seen.Add(name.TrimEnd('/')))
            {
                Add("zip.duplicate", "El paquete contiene dos entradas con el mismo nombre (sin distinguir mayúsculas).", name);
            }

            if (((entry.ExternalAttributes >> 16) & UnixTypeMask) == UnixSymlink)
            {
                Add("zip.symlink", "El paquete contiene un enlace simbólico, que no se admite.", name);
            }

            if (entry.Length > MaxEntryBytes)
            {
                Add("zip.entry-too-big", $"Un archivo del paquete supera los {MaxEntryBytes / (1024 * 1024)} MB descomprimido.", name);
            }

            if (entry.Length > 0 && entry.Length / (double)Math.Max(entry.CompressedLength, 1) > MaxCompressionRatio)
            {
                Add("zip.ratio", $"Un archivo del paquete tiene una relación de compresión mayor que {MaxCompressionRatio}, típica de un zip bomba.", name);
            }

            total += entry.Length;
        }

        if (total > MaxTotalBytes)
        {
            Add("zip.too-big", $"El paquete ocupa más de {MaxTotalBytes / (1024 * 1024)} MB descomprimido.");
        }

        return problems;
    }

    /// <summary>Why a ZIP entry name is unsafe, or null when it is fine. A trailing "/" marks a directory.</summary>
    public static string? NameProblem(string name)
    {
        if (name.Length == 0) return "nombre vacío";
        if (name.Contains('\\')) return "contiene \"\\\"";
        if (name.Any(c => c < 0x20 || c == 0x7F)) return "contiene caracteres de control";
        if (name[0] == '/') return "ruta absoluta";
        if (name.Length >= 2 && name[1] == ':') return "ruta absoluta";

        var segments = name.TrimEnd('/').Split('/');
        if (segments.Any(s => s == ".."))
        {
            return "contiene \"..\"";
        }

        if (segments.Any(s => s.Length == 0 || s == ".")) return "segmento vacío";
        return null;
    }

    private static string Printable(string name) =>
        new(name.Select(c => c < 0x20 || c == 0x7F ? '?' : c).ToArray());
}
