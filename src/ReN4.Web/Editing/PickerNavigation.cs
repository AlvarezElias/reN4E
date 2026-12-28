namespace ReN4.Web.Editing;

/// <summary>An image of the picker, or the search field when <see cref="Section"/> is negative.</summary>
public readonly record struct PickerCell(int Section, int Index)
{
    public static PickerCell Field { get; } = new(-1, 0);
}

/// <summary>
/// Arrow keys over the sections of the picker: down from the search field into the results, around each grid, and from the edge of
/// one section into the next one.
/// </summary>
public static class PickerNavigation
{
    public static PickerCell? First(IReadOnlyList<int> counts)
    {
        for (var section = 0; section < counts.Count; section++)
        {
            if (counts[section] > 0) return new PickerCell(section, 0);
        }

        return null;
    }

    /// <summary>Null when the key is not a movement.</summary>
    public static PickerCell? Move(IReadOnlyList<int> counts, PickerCell cell, string key, int columns) =>
        Move(counts, cell, key, [.. Enumerable.Repeat(columns, counts.Count)]);

    /// <param name="sectionColumns">How many cells wide each section is on screen.</param>
    public static PickerCell? Move(IReadOnlyList<int> counts, PickerCell cell, string key, IReadOnlyList<int> sectionColumns)
    {
        if (cell.Section < 0 || cell.Section >= counts.Count) return null;
        var (section, index) = (cell.Section, cell.Index);
        var count = counts[section];
        var columns = sectionColumns[section];
        var column = index % columns;
        switch (key)
        {
            case "ArrowDown":
                // Within the section first; a shorter last row takes its last image.
                if (index / columns < (count - 1) / columns) return cell with { Index = Math.Min(index + columns, count - 1) };
                for (var next = section + 1; next < counts.Count; next++)
                {
                    if (counts[next] > 0) return new PickerCell(next, Math.Min(column, Math.Min(sectionColumns[next], counts[next]) - 1));
                }

                return cell;
            case "ArrowUp":
                if (index >= columns) return cell with { Index = index - columns };
                for (var previous = section - 1; previous >= 0; previous--)
                {
                    if (counts[previous] <= 0) continue;
                    var width = sectionColumns[previous];
                    var lastRow = (counts[previous] - 1) / width * width;
                    return new PickerCell(previous, Math.Min(lastRow + Math.Min(column, width - 1), counts[previous] - 1));
                }

                return PickerCell.Field;
            default:
                return IconGridNavigation.Move(index, key, columns, count) is { } target ? cell with { Index = target } : null;
        }
    }
}
