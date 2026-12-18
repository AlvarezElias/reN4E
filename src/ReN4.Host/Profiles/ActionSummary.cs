using ReN4.Core.Actions;

namespace ReN4.Host.Profiles;

/// <summary>Short Spanish description of a sensitive action, shown when asking for approval.</summary>
public static class ActionSummary
{
    private const int MaxLength = 160;

    public static string Describe(ProfileAction action)
    {
        var text = action switch
        {
            ProcessRunAction p => $"Ejecuta el programa \"{p.Executable}\" con {p.Args?.Count ?? 0} argumento(s)",
            TerminalRunAction t => $"Ejecuta en Terminal: {t.Command}",
            HotkeyAction h => $"Envía el atajo de teclado {h.Keys}",
            TextTypeAction t => $"Escribe con el teclado un texto de {t.Text?.Length ?? 0} caracteres",
            ShortcutRunAction s => $"Ejecuta el Atajo de macOS \"{s.Name}\"",
            AppleScriptAction a => $"Ejecuta un AppleScript de {CountLines(a.Script)} línea(s)",
            AudioMuteAction { Microphone: true } mic => mic.Mode switch
            {
                "on" => "Silencia el micrófono predeterminado",
                "off" => "Reactiva el micrófono predeterminado",
                _ => "Silencia o reactiva el micrófono predeterminado",
            },
            UrlOpenAction u => $"Abre la dirección {u.Url}",
            SequenceAction s => $"Secuencia de {s.Steps?.Count ?? 0} paso(s) que incluye acciones sensibles: " +
                string.Join(", ", (s.Steps ?? []).Where(x => x.IsSensitive).Select(x => x.Type).Distinct()),
            UnknownAction u => $"Acción de tipo desconocido \"{u.Type}\" (no se puede ejecutar)",
            _ => $"Acción {action.Type}",
        };

        text = text.ReplaceLineEndings(" ");
        return text.Length <= MaxLength ? text : text[..(MaxLength - 1)] + "…";
    }

    private static int CountLines(string? script) =>
        string.IsNullOrEmpty(script) ? 0 : script.Split('\n').Length;
}
