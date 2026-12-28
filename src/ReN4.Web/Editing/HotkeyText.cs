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

    /// <summary>The way macOS menus show it: <c>⇧⌘4</c>.</summary>
    public IReadOnlyList<string> Symbols()
    {
        var parts = new List<string>();
        if (Fn) parts.Add("fn");
        if (Ctrl) parts.Add("⌃");
        if (Alt) parts.Add("⌥");
        if (Shift) parts.Add("⇧");
        if (Cmd) parts.Add("⌘");
        if (Key.Length > 0) parts.Add(KeyLabel(Key.Trim().ToLowerInvariant()));
        return parts;
    }

    private static string KeyLabel(string key) => key switch
    {
        "space" => "Espacio",
        "return" or "enter" => "↩",
        "esc" or "escape" => "Esc",
        "tab" => "⇥",
        "delete" or "backspace" => "⌫",
        "forwarddelete" => "⌦",
        "left" => "←",
        "right" => "→",
        "up" => "↑",
        "down" => "↓",
        "home" => "Inicio",
        "end" => "Fin",
        "pageup" => "Re Pág",
        "pagedown" => "Av Pág",
        // macOS menus name these keys by the sign people look for.
        "=" or "equal" or "plus" => "+",
        "minus" => "-",
        _ => key.ToUpperInvariant(),
    };

    /// <summary>
    /// Reads a shortcut typed by a person: <c>cmd shift m</c>, <c>⌘⇧M</c>, <c>Control + Espacio</c>. Every word has to be
    /// part of the shortcut and it needs a modifier, so ordinary searches never look like one.
    /// </summary>
    public static HotkeyParts? FromTyping(string? text)
    {
        var typed = (text ?? "").Trim().Replace('−', '-');
        // A trailing "+" is the key to zoom in, not a separator.
        if (typed.EndsWith('+')) typed = typed[..^1] + " =";
        var spaced = typed.Replace("⌘", " cmd ").Replace("⇧", " shift ").Replace("⌥", " alt ").Replace("⌃", " ctrl ").Replace("+", " ");
        var result = new HotkeyParts(false, false, false, false, false, "");
        foreach (var raw in spaced.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var word = SearchText.Normalize(raw) is { Length: > 0 } plain ? plain : raw;
            switch (word)
            {
                case "cmd" or "command" or "comando": result = result with { Cmd = true }; break;
                case "ctrl" or "control": result = result with { Ctrl = true }; break;
                case "alt" or "option" or "opt" or "opcion": result = result with { Alt = true }; break;
                case "shift" or "mayus" or "mayuscula" or "mayusculas": result = result with { Shift = true }; break;
                case "atajo" or "apretar" or "presionar" or "tecla" when result.Key.Length == 0: break;
                default:
                    if (result.Key.Length > 0 || KeyName(word) is not { } key) return null;
                    result = result with { Key = key };
                    break;
            }
        }

        return result.Key.Length > 0 && (result.Cmd || result.Ctrl || result.Alt || result.Shift) ? result : null;
    }

    private static string? KeyName(string word) => word switch
    {
        [var c] when char.IsAsciiLetterOrDigit(c) || "-=[]\\;',./`".Contains(c) => word,
        "plus" => "=",
        "espacio" or "space" => "space",
        "enter" or "return" or "intro" => "return",
        "esc" or "escape" => "esc",
        "tab" => "tab",
        "borrar" or "delete" or "backspace" => "delete",
        "izquierda" or "left" => "left",
        "derecha" or "right" => "right",
        "arriba" or "up" => "up",
        "abajo" or "down" => "down",
        ['f', .. var number] when int.TryParse(number, out var n) && n is >= 1 and <= 20 => word,
        _ => null,
    };
}
