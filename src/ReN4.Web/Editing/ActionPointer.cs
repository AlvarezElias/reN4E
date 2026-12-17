using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using ReN4.Core.Model;

namespace ReN4.Web.Editing;

/// <summary>Helpers for RFC 6901 JSON Pointers, which is how validation, approvals and tests name things.</summary>
public static class Pointers
{
    public static string[] Split(string pointer)
    {
        if (pointer.Length == 0) return [];
        return pointer.TrimStart('/').Split('/').Select(s => s.Replace("~1", "/").Replace("~0", "~")).ToArray();
    }

    public static string Join(IEnumerable<string> segments) =>
        string.Concat(segments.Select(s => "/" + s.Replace("~", "~0").Replace("/", "~1")));

    public static bool IsWithin(string path, string prefix) =>
        path == prefix || path.StartsWith(prefix + "/", StringComparison.Ordinal);
}

/// <summary>
/// Where an action lives in a profile: page, control, slot and, inside a sequence, the chain of steps.
/// <c>/pages/0/keys/1,2/onPress/steps/1</c> is the second step of a key's press action.
/// A <see cref="PageIndex"/> of <see cref="CommonIndex"/> names a control shared by every page, which lives in the
/// profile itself: <c>/knobs/1/onPress</c>.
/// </summary>
public sealed record ActionPointer(int PageIndex, ControlRef Control, string Slot, IReadOnlyList<int> Steps)
{
    public int? StateIndex { get; init; }

    public const int CommonIndex = -1;

    public bool IsCommon => PageIndex == CommonIndex;

    public static ActionPointer Of(int pageIndex, ControlRef control, string slot) => new(pageIndex, control, slot, []);

    public bool IsRoot => Steps.Count == 0;

    public ActionPointer Step(int index) => this with { Steps = [.. Steps, index] };

    public ActionPointer Root() => this with { Steps = [] };

    public ActionPointer Parent() => IsRoot ? this : this with { Steps = Steps.Take(Steps.Count - 1).ToArray() };

    /// <summary>The pointer to this step's list, for example <c>.../onPress/steps</c>.</summary>
    public string StepsPointer => ToString() + "/steps";

    public string Pointer(string field) => ToString() + "/" + field;

    public override string ToString()
    {
        var segments = IsCommon ? [] : new List<string> { "pages", PageIndex.ToString(CultureInfo.InvariantCulture) };
        segments.AddRange(Control.Path.Split('/'));
        if (StateIndex is { } index)
        {
            segments.Add("states");
            segments.Add(index.ToString(CultureInfo.InvariantCulture));
        }
        segments.Add(Slot);
        foreach (var step in Steps)
        {
            segments.Add("steps");
            segments.Add(step.ToString(CultureInfo.InvariantCulture));
        }

        return Pointers.Join(segments);
    }

    public static bool TryParse(string? pointer, [NotNullWhen(true)] out ActionPointer? result)
    {
        result = null;
        if (string.IsNullOrEmpty(pointer) || pointer[0] != '/') return false;
        var parts = Pointers.Split(pointer);
        var page = CommonIndex;
        var start = 0;
        if (parts.Length > 0 && parts[0] == "pages")
        {
            if (parts.Length < 4 || !TryIndex(parts[1], out page)) return false;
            start = 2;
        }
        else if (parts.Length < 2 || parts[0] is not ("knobs" or "strip"))
        {
            return false;
        }

        string controlPath;
        int next;
        if (parts[start] == "strip" && parts.Length >= start + 3 && parts[start + 1] == "zones")
        {
            controlPath = $"strip/zones/{parts[start + 2]}";
            next = start + 3;
        }
        else if (parts[start] == "strip")
        {
            controlPath = "strip";
            next = start + 1;
        }
        else
        {
            if (start + 1 >= parts.Length) return false;
            controlPath = $"{parts[start]}/{parts[start + 1]}";
            next = start + 2;
        }

        if (!ControlRef.TryParse(controlPath, out var control) || next >= parts.Length) return false;
        if (page == CommonIndex && control.Kind == ControlKind.Key) return false;
        int? state = null;
        if (parts[next] == "states")
        {
            if (control.Kind is not (ControlKind.Key or ControlKind.Knob) || next + 2 >= parts.Length
                || !TryIndex(parts[next + 1], out var index) || parts[next + 2] != "onPress") return false;
            state = index;
            next += 2;
        }
        var slot = parts[next++];
        if (!control.Slots.Any(s => s.Name == slot)) return false;

        var steps = new List<int>();
        while (next < parts.Length)
        {
            if (next + 1 >= parts.Length || parts[next] != "steps" || !TryIndex(parts[next + 1], out var step)) return false;
            steps.Add(step);
            next += 2;
        }

        result = new ActionPointer(page, control, slot, steps) { StateIndex = state };
        return true;
    }

    private static bool TryIndex(string text, out int index) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out index);
}

/// <summary>The part of a profile an issue or pointer refers to, as far as the editor can show it.</summary>
/// <param name="IsCommon">The pointer is to a control shared by every page, so there is no page.</param>
public sealed record PointerLocation(int? PageIndex, ControlRef? Control, string? Slot, bool IsCommon = false, int? StateIndex = null)
{
    public static PointerLocation Parse(string? pointer)
    {
        if (string.IsNullOrEmpty(pointer)) return new(null, null, null);
        var parts = Pointers.Split(pointer);
        int? page = null;
        var start = 0;
        if (parts[0] == "pages")
        {
            if (parts.Length < 2 || !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var number))
            {
                return new(null, null, null);
            }

            page = number;
            start = 2;
            if (parts.Length < 3) return new(page, null, null);
        }
        else if (parts[0] is not ("knobs" or "strip"))
        {
            return new(null, null, null);
        }

        var common = page is null;
        ControlRef? control = null;
        var next = 0;
        if (parts[start] == "strip")
        {
            if (parts.Length >= start + 3 && parts[start + 1] == "zones" && ControlRef.TryParse($"strip/zones/{parts[start + 2]}", out var zone))
            {
                control = zone;
                next = start + 3;
            }
            else if (parts.Length < start + 2 || parts[start + 1] != "zones")
            {
                control = ControlRef.Strip;
                next = start + 1;
            }
        }
        else if (parts.Length >= start + 2 && ControlRef.TryParse($"{parts[start]}/{parts[start + 1]}", out var other))
        {
            control = other;
            next = start + 2;
        }

        if (control is null) return new(page, null, null, common);
        int? state = null;
        if (next + 1 < parts.Length && parts[next] == "states"
            && int.TryParse(parts[next + 1], NumberStyles.None, CultureInfo.InvariantCulture, out var position))
        {
            state = position;
            next += 2;
        }
        var slot = next < parts.Length && control.Value.Slots.Any(s => s.Name == parts[next]) ? parts[next] : null;
        return new(page, control, slot, common, state);
    }
}
