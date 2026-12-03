using System.Diagnostics.CodeAnalysis;

namespace ReN4.Platform.MacOS;

[Flags]
public enum KeyModifiers
{
    None = 0,
    Command = 1,
    Control = 2,
    Option = 4,
    Shift = 8,
}

/// <summary>A key plus modifiers, such as <c>cmd+shift+4</c>. The key code is a hardware (ANSI) position, not a character.</summary>
public sealed record KeyShortcut(ushort KeyCode, KeyModifiers Modifiers)
{
    /// <summary>Modifiers in the order they are pressed.</summary>
    public static readonly IReadOnlyList<KeyModifiers> ModifierOrder =
        [KeyModifiers.Control, KeyModifiers.Option, KeyModifiers.Shift, KeyModifiers.Command];

    public static bool TryParse(string? text, [NotNullWhen(true)] out KeyShortcut? shortcut, [NotNullWhen(false)] out string? error)
    {
        shortcut = null;
        if (string.IsNullOrWhiteSpace(text))
        {
            error = "Falta el atajo, por ejemplo cmd+shift+4.";
            return false;
        }

        var modifiers = KeyModifiers.None;
        ushort? keyCode = null;
        foreach (var raw in text.Split('+'))
        {
            var token = raw.Trim();
            if (token.Length == 0)
            {
                error = $"El atajo '{text.Trim()}' tiene una parte vacía. Para la tecla + escribe 'plus'.";
                return false;
            }

            if (KeyCodes.TryGetModifier(token, out var modifier))
            {
                if (modifiers.HasFlag(modifier))
                {
                    error = $"El modificador '{token}' está repetido en '{text.Trim()}'.";
                    return false;
                }

                modifiers |= modifier;
            }
            else if (KeyCodes.TryGetKey(token, out var code))
            {
                if (keyCode is not null)
                {
                    error = $"El atajo '{text.Trim()}' tiene más de una tecla. Usa modificadores (cmd, ctrl, alt, shift) más una sola tecla.";
                    return false;
                }

                keyCode = code;
            }
            else
            {
                error = $"No se reconoce '{token}' en el atajo '{text.Trim()}'.";
                return false;
            }
        }

        if (keyCode is not { } key)
        {
            error = $"El atajo '{text.Trim()}' solo tiene modificadores: falta la tecla.";
            return false;
        }

        shortcut = new KeyShortcut(key, modifiers);
        error = null;
        return true;
    }
}
