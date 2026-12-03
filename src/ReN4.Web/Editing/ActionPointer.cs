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
/// </summary>
public sealed record ActionPointer(int PageIndex, ControlRef Control, string Slot, IReadOnlyList<int> Steps)
{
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
        var segments = new List<string> { "pages", PageIndex.ToString(CultureInfo.InvariantCulture) };
        segments.AddRange(Control.Path.Split('/'));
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
        if (parts.Length < 4 || parts[0] != "pages" || !TryIndex(parts[1], out var page)) return false;

        string controlPath;
        int next;
        if (parts[2] == "strip" && parts.Length >= 5 && parts[3] == "zones")
        {
            controlPath = $"strip/zones/{parts[4]}";
            next = 5;
        }
        else if (parts[2] == "strip")
        {
            controlPath = "strip";
            next = 3;
        }
        else
        {
            controlPath = $"{parts[2]}/{parts[3]}";
            next = 4;
        }

        if (!ControlRef.TryParse(controlPath, out var control) || next >= parts.Length) return false;
        var slot = parts[next++];
        if (!control.Slots.Any(s => s.Name == slot)) return false;

        var steps = new List<int>();
        while (next < parts.Length)
        {
            if (next + 1 >= parts.Length || parts[next] != "steps" || !TryIndex(parts[next + 1], out var step)) return false;
            steps.Add(step);
            next += 2;
        }

        result = new ActionPointer(page, control, slot, steps);
        return true;
    }

    private static bool TryIndex(string text, out int index) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out index);
}

/// <summary>The part of a profile an issue or pointer refers to, as far as the editor can show it.</summary>
public sealed record PointerLocation(int? PageIndex, ControlRef? Control, string? Slot)
{
    public static PointerLocation Parse(string? pointer)
    {
        if (string.IsNullOrEmpty(pointer)) return new(null, null, null);
        var parts = Pointers.Split(pointer);
        if (parts.Length < 2 || parts[0] != "pages" || !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var page))
        {
            return new(null, null, null);
        }

        if (parts.Length < 3) return new(page, null, null);

        ControlRef? control = null;
        var next = 0;
        if (parts[2] == "strip")
        {
            if (parts.Length >= 5 && parts[3] == "zones" && ControlRef.TryParse($"strip/zones/{parts[4]}", out var zone))
            {
                control = zone;
                next = 5;
            }
            else if (parts.Length < 4 || parts[3] != "zones")
            {
                control = ControlRef.Strip;
                next = 3;
            }
        }
        else if (parts.Length >= 4 && ControlRef.TryParse($"{parts[2]}/{parts[3]}", out var other))
        {
            control = other;
            next = 4;
        }

        if (control is null) return new(page, null, null);
        var slot = next < parts.Length && control.Value.Slots.Any(s => s.Name == parts[next]) ? parts[next] : null;
        return new(page, control, slot);
    }
}
