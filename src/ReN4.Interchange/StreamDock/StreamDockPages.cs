using System.Text.Json.Nodes;

namespace ReN4.Interchange.StreamDock;

internal sealed record PageSource(string Label, string Dir, JsonObject Manifest, string Id, string Name);

/// <summary>Finds the pages of a profile: the root page plus the folders under <c>profiles/</c> that the page list names.</summary>
internal static class StreamDockPages
{
    /// <summary>
    /// Pages in the order of <c>Pages.Pages</c>. That list includes the root page itself, which is not a missing page.
    /// Folders under <c>profiles/</c> that the list does not name are leftovers of deleted pages and are skipped,
    /// with one message that counts them.
    /// </summary>
    public static List<PageSource> Collect(string rootDir, string sourceId, JsonObject manifest, List<ReportMessage> messages)
    {
        var profilesDir = Path.Combine(rootDir, "profiles");
        var profilesIsLink = Directory.Exists(profilesDir) && StreamDockFiles.IsLink(profilesDir);
        if (profilesIsLink)
        {
            messages.Add(new(MessageSeverity.Warning, "streamdock.profiles-link",
                "La carpeta profiles del perfil es un enlace y no se siguió: sus páginas no se importaron.", sourceId));
        }

        var rootFolder = Path.GetFileName(rootDir.TrimEnd(Path.DirectorySeparatorChar));
        var hasMainActions = (manifest["Actions"] as JsonObject)?.Count > 0;
        var root = new PageSource("principal", rootDir, manifest, "principal", "Principal");

        var pages = new List<PageSource>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var rootListed = false;
        var number = 0;
        var names = (manifest["Pages"] as JsonObject)?["Pages"] as JsonArray;
        foreach (var name in names?.Select(J.Str).OfType<string>() ?? [])
        {
            var folder = name.EndsWith(StreamDockFiles.ProfileExtension, StringComparison.OrdinalIgnoreCase) ? name : name + StreamDockFiles.ProfileExtension;
            if (!seen.Add(folder)) continue;

            if (string.Equals(folder, rootFolder, StringComparison.OrdinalIgnoreCase))
            {
                rootListed = true;
                pages.Add(root);
                continue;
            }

            number++;
            var path = Path.Combine(profilesDir, folder);
            if (profilesIsLink) continue;
            if (!IsSafeName(folder) || !Directory.Exists(path) || StreamDockFiles.IsLink(path))
            {
                messages.Add(new(MessageSeverity.Warning, "streamdock.page-missing",
                    $"La página {number} de la lista no se encontró en la carpeta profiles y se omitió.", sourceId));
                continue;
            }

            var problem = StreamDockFiles.ReadManifest(path, out var pageManifest);
            if (problem is not null)
            {
                messages.Add(new(MessageSeverity.Warning, "streamdock.page-unreadable", $"No se pudo importar \"profiles/{folder}\": {problem}", sourceId));
                continue;
            }

            pages.Add(new PageSource($"profiles/{folder}", path, pageManifest!, $"pagina-{number}", $"Página {number}"));
        }

        if (!rootListed && (hasMainActions || pages.Count == 0)) pages.Insert(0, root);

        if (Directory.Exists(profilesDir) && !profilesIsLink)
        {
            var stale = Directory.EnumerateDirectories(profilesDir, "*" + StreamDockFiles.ProfileExtension)
                .Count(d => !seen.Contains(Path.GetFileName(d)) && !StreamDockFiles.IsLink(d));
            if (stale > 0)
            {
                messages.Add(new(MessageSeverity.Info, "streamdock.stale-folders",
                    $"Se omitieron {stale} carpeta(s) de páginas que la lista de páginas del perfil no nombra (restos de páginas borradas).", sourceId));
            }
        }

        return pages;
    }

    private static bool IsSafeName(string name) =>
        name.Length > 0 && !name.Contains('/') && !name.Contains('\\') && name != ".." && name != ".";
}
