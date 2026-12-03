namespace ReN4.Web.Editing;

/// <summary>The pieces of a <c>"cmd+shift+4"</c> shortcut, so the editor can offer checkboxes for the modifiers.</summary>
public sealed record HotkeyParts(bool Cmd, bool Ctrl, bool Alt, bool Shift, bool Fn, string Key)
{
    public static HotkeyParts Parse(string? text)
    {
        bool cmd = false, ctrl = false, alt = false, shift = false, fn = false;
        var key = "";
        foreach (var part in (text ?? "").Split('+', StringSplitOptions.TrimEntries))
        {
            switch (part.ToLowerInvariant())
            {
                case "cmd" or "command": cmd = true; break;
                case "ctrl" or "control": ctrl = true; break;
                case "alt" or "option" or "opt": alt = true; break;
                case "shift": shift = true; break;
                case "fn": fn = true; break;
                case "": break;
                default: key = part; break;
            }
        }

        return new HotkeyParts(cmd, ctrl, alt, shift, fn, key);
    }

    /// <summary>Modifiers in the order macOS menus show them, then the key. Empty when nothing is set.</summary>
    public string Format()
    {
        var parts = new List<string>();
        if (Ctrl) parts.Add("ctrl");
        if (Alt) parts.Add("alt");
        if (Shift) parts.Add("shift");
        if (Cmd) parts.Add("cmd");
        if (Fn) parts.Add("fn");
        if (Key.Length > 0) parts.Add(Key.Trim().ToLowerInvariant());
        return string.Join('+', parts);
    }
}
