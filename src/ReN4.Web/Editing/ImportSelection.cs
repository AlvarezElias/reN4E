using ReN4.Web.Api;

namespace ReN4.Web.Editing;

/// <summary>
/// Which of the profiles found in a StreamDock folder the user wants to import. The ones for the N4E start checked; the
/// factory profiles of other devices (K1 Pro, XL…) start unchecked and are grouped by device.
/// </summary>
public sealed class ImportSelection
{
    /// <summary>Where StreamDock keeps its profiles on a Mac.</summary>
    public const string DefaultPath = "~/Library/Application Support/HotSpot/StreamDock/profiles";

    /// <summary>For the N4 Pro profiles of the family: not the user's device, but the same grid.</summary>
    public const string CompatibleNote = "compatible: misma rejilla";

    private readonly HashSet<string> _selected;

    public ImportSelection(IReadOnlyList<StreamDockCandidate> candidates)
    {
        Candidates = candidates;
        ForN4E = candidates.Where(c => c.Connected).ToList();
        OtherGroups = candidates.Where(c => !c.Connected)
            .GroupBy(c => c.DeviceName)
            .OrderBy(g => g.Key, StringComparer.CurrentCultureIgnoreCase)
            .Select(g => new DeviceGroup(g.Key, g.ToList()))
            .ToList();
        _selected = new HashSet<string>(ForN4E.Select(c => c.SourceId), StringComparer.Ordinal);
    }

    public sealed record DeviceGroup(string DeviceName, IReadOnlyList<StreamDockCandidate> Candidates);

    public IReadOnlyList<StreamDockCandidate> Candidates { get; }

    /// <summary>"Para tu N4E": the profiles of the device the user has connected.</summary>
    public IReadOnlyList<StreamDockCandidate> ForN4E { get; }

    /// <summary>"Otros equipos": the rest, by device.</summary>
    public IReadOnlyList<DeviceGroup> OtherGroups { get; }

    public int OtherCount => OtherGroups.Sum(g => g.Candidates.Count);

    public bool IsSelected(string sourceId) => _selected.Contains(sourceId);

    public int Count => _selected.Count;

    /// <summary>The ids to import, in the order the candidates came.</summary>
    public IReadOnlyList<string> SelectedIds => Candidates.Where(c => _selected.Contains(c.SourceId)).Select(c => c.SourceId).ToList();

    public void Set(string sourceId, bool selected)
    {
        if (Candidates.All(c => c.SourceId != sourceId)) return;
        if (selected) _selected.Add(sourceId);
        else _selected.Remove(sourceId);
    }

    /// <summary>Checks or unchecks every profile of one device.</summary>
    public void SetGroup(string deviceName, bool selected)
    {
        foreach (var candidate in OtherGroups.FirstOrDefault(g => g.DeviceName == deviceName)?.Candidates ?? [])
        {
            Set(candidate.SourceId, selected);
        }
    }

    public bool IsGroupSelected(string deviceName) =>
        OtherGroups.FirstOrDefault(g => g.DeviceName == deviceName) is { } group && group.Candidates.All(c => IsSelected(c.SourceId));

    public string ImportLabel => Count == 1 ? "Importar 1 perfil" : $"Importar {Count} perfiles";

    /// <summary>"5 páginas · 10 teclas · 4 perillas · Apps: Safari": what one row of the list says about a profile.</summary>
    public static string Describe(StreamDockCandidate candidate)
    {
        var parts = new List<string>
        {
            Plural(candidate.Pages, "página", "páginas"),
            Plural(candidate.Keys, "tecla", "teclas"),
            Plural(candidate.Knobs, "perilla", "perillas"),
        };
        if (candidate.Apps.Count > 0) parts.Add("se activa con " + string.Join(", ", candidate.Apps));
        if (candidate.IsN4Family && !candidate.Connected) parts.Add(CompatibleNote);
        return string.Join(" · ", parts);
    }

    private static string Plural(int count, string one, string many) => $"{count} {(count == 1 ? one : many)}";
}
