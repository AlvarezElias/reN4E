namespace ReN4.Web.Editing;

/// <summary>Arrow-key movement over the grid of icons: left and right move one, up and down move a row.</summary>
public static class IconGridNavigation
{
    /// <summary>The index to focus after <paramref name="key"/>, or null when the key is not a movement. Never leaves the grid.</summary>
    public static int? Move(int current, string key, int columns, int count)
    {
        if (count <= 0 || columns <= 0) return null;
        var target = key switch
        {
            "ArrowLeft" => current - 1,
            "ArrowRight" => current + 1,
            "ArrowUp" => current - columns,
            "ArrowDown" => current + columns,
            "Home" => 0,
            "End" => count - 1,
            _ => (int?)null,
        };
        if (target is null) return null;
        // Down from the last row goes to the last icon instead of doing nothing.
        if (key == "ArrowDown" && target >= count && current < count - 1) target = count - 1;
        return Math.Clamp(target.Value, 0, count - 1);
    }
}
