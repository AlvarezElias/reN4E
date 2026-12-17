using ReN4.Core.Model;
using ReN4.Core.Validation;

namespace ReN4.Web.Editing;

/// <summary>
/// Validation problems grouped by JSON Pointer, so a field can ask "what is wrong with me?" and a
/// control can ask "is anything wrong inside me?".
/// </summary>
public sealed class IssueIndex
{
    public static IssueIndex Empty { get; } = new([]);

    private readonly Dictionary<string, List<ValidationIssue>> _byPath = [];

    public IssueIndex(IEnumerable<ValidationIssue> issues)
    {
        All = issues.ToList();
        foreach (var issue in All)
        {
            if (!_byPath.TryGetValue(issue.Path, out var list)) _byPath[issue.Path] = list = [];
            list.Add(issue);
        }
    }

    public IReadOnlyList<ValidationIssue> All { get; }

    public int Errors => All.Count(i => i.Severity == IssueSeverity.Error);

    public int Warnings => All.Count(i => i.Severity == IssueSeverity.Warning);

    /// <summary>Problems exactly at <paramref name="path"/>.</summary>
    public IReadOnlyList<ValidationIssue> At(string path) =>
        _byPath.TryGetValue(path, out var list) ? list : [];

    /// <summary>Problems at <paramref name="prefix"/> or anywhere below it.</summary>
    public IReadOnlyList<ValidationIssue> Within(string prefix) =>
        All.Where(i => Pointers.IsWithin(i.Path, prefix)).ToList();

    public bool HasErrorsWithin(string prefix) =>
        All.Any(i => i.Severity == IssueSeverity.Error && Pointers.IsWithin(i.Path, prefix));

    public bool HasWarningsWithin(string prefix) =>
        All.Any(i => i.Severity == IssueSeverity.Warning && Pointers.IsWithin(i.Path, prefix));

    public static string ControlPointer(int pageIndex, ControlRef control) =>
        pageIndex == ActionPointer.CommonIndex
            ? Pointers.Join(control.Path.Split('/'))
            : Pointers.Join(["pages", pageIndex.ToString(), .. control.Path.Split('/')]);

    /// <summary>
    /// A readable place for a problem: <c>Página "Principal" · Tecla 1,2 · Al presionar</c>.
    /// Falls back to the raw pointer for anything the editor does not show.
    /// </summary>
    public static string Describe(Profile? profile, string pointer)
    {
        if (pointer.Length == 0) return "Perfil";
        var parts = Pointers.Split(pointer);
        if (parts[0] == "name" || parts[0] == "id") return "Perfil · " + (parts[0] == "name" ? "nombre" : "id");
        if (parts[0] == "variables") return "Variables" + (parts.Length > 1 ? $" · {parts[1]}" : "");
        if (parts[0] == "activateWhen") return "Perfil · apps que lo activan";
        var location = PointerLocation.Parse(pointer);
        var state = location.StateIndex is { } position ? $" · Estado {position + 1}" : "";
        if (location.IsCommon && location.Control is { } common)
        {
            return "Común a todas las páginas · " + common.Label + state
                + (location.Slot is { } commonSlot ? " · " + ControlRef.SlotLabel(commonSlot) : "");
        }

        if (location.PageIndex is not { } page) return pointer;
        var pageName = profile is not null && page < profile.Pages.Count
            ? profile.Pages[page].Name ?? profile.Pages[page].Id
            : $"{page + 1}";
        var text = $"Página \"{pageName}\"";
        if (location.Control is { } control) text += " · " + control.Label + state;
        if (location.Slot is { } slot) text += " · " + ControlRef.SlotLabel(slot);
        return text;
    }
}
