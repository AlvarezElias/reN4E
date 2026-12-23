using ReN4.Core.Actions;
using ReN4.Core.Variables;

namespace ReN4.Web.Editing;

/// <summary>A labelled line of an action's detail, for the approval screen.</summary>
public sealed record ActionDetail(string Label, string Value);

/// <summary>
/// Spanish description of what an action does, used on the approval list and in tooltips. For approval it must
/// answer three questions: what runs, with which arguments and in which folder, with variables already expanded.
/// </summary>
public static class ActionDescriber
{
    public static string Title(ProfileAction? action) => action switch
    {
        null => "Sin acción",
        ProcessRunAction p => "Ejecutar " + Short(p.Executable),
        TerminalRunAction t => "Terminal: " + Short(t.Command),
        HotkeyAction h => "Atajo " + (h.Keys ?? "(sin definir)"),
        TextTypeAction => "Escribir texto",
        UrlOpenAction u => "Abrir " + Short(u.Url),
        AudioMuteAction { Microphone: true } m => ActionKinds.MuteLabel(m.Mode ?? "toggle") + " · micrófono",
        AppOpenAction { CycleWindows: true } a => "Recorrer ventanas de " + Short(a.BundleId ?? a.Path),
        AppOpenAction a => (a.Toggle == true ? "Mostrar u ocultar " : "Abrir ") + Short(a.BundleId ?? a.Path),
        FileOpenAction f => "Abrir " + Short(f.Path),
        PageGotoAction g => "Ir a la página " + (g.Page ?? "?"),
        ProfileSwitchAction s => "Cambiar al perfil " + (s.Profile ?? "?"),
        SequenceAction s => $"Secuencia de {s.Steps?.Count ?? 0} paso(s)",
        AudioVolumeAction v => Level(v, v.Step, null),
        DeviceBrightnessAction b => Level(b, b.Step, b.Value),
        ScreenBrightnessAction b => Level(b, b.Step, b.Value),
        DelayAction d => $"Esperar {d.Milliseconds ?? 0} ms",
        _ => ActionKinds.LabelOf(action),
    };

    /// <summary>Says which way it goes, or both directions of a knob would read the same.</summary>
    private static string Level(ProfileAction action, int? step, int? set) => ActionKinds.LabelOf(action) + (step, set) switch
    {
        (_, { } value) => $": {value} %",
        ( > 0, _) => $": subir {step} %",
        ( < 0, _) => $": bajar {-step} %",
        _ => "",
    };

    private static string Short(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return "(sin definir)";
        var line = text.ReplaceLineEndings(" ");
        return line.Length <= 48 ? line : line[..47] + "…";
    }

    /// <summary>The full detail, with <c>${variables}</c> shown next to their current value.</summary>
    public static IReadOnlyList<ActionDetail> Details(ProfileAction action, IReadOnlyDictionary<string, string>? variables)
    {
        var details = new List<ActionDetail>();
        Collect(action, variables, details, 0);
        return details;
    }

    private static void Collect(ProfileAction action, IReadOnlyDictionary<string, string>? vars, List<ActionDetail> output, int depth)
    {
        var indent = depth == 0 ? "" : new string(' ', depth * 2);
        void Add(string label, string? value)
        {
            if (!string.IsNullOrEmpty(value)) output.Add(new ActionDetail(indent + label, Expand(value, vars)));
        }

        switch (action)
        {
            case ProcessRunAction p:
                Add("Programa", p.Executable);
                Add("Argumentos", p.Args is { Count: > 0 } ? string.Join("  ", p.Args.Select(a => Quote(Expand(a, vars)))) : "(ninguno)");
                Add("Carpeta de trabajo", p.WorkingDirectory ?? "(la predeterminada)");
                if (p.Env is { Count: > 0 }) Add("Variables de entorno", string.Join(", ", p.Env.Keys));
                Add("Tiempo límite", p.TimeoutSeconds is { } seconds ? $"{seconds} s" : "(el predeterminado)");
                break;
            case TerminalRunAction t:
                Add("Comando en Terminal", t.Command);
                Add("Carpeta de trabajo", t.WorkingDirectory ?? "(la predeterminada)");
                break;
            case HotkeyAction h:
                Add("Atajo", h.Keys);
                break;
            case TextTypeAction t:
                Add("Texto", t.Text);
                break;
            case ShortcutRunAction s:
                Add("Atajo de macOS", s.Name);
                break;
            case AppleScriptAction a:
                Add("Script", a.Script);
                break;
            case AudioMuteAction { Microphone: true } m:
                Add("Micrófono predeterminado de macOS", ActionKinds.MuteLabel(m.Mode ?? "toggle"));
                break;
            case UrlOpenAction u:
                Add("Dirección", u.Url);
                break;
            case SequenceAction q:
                for (var i = 0; i < (q.Steps?.Count ?? 0); i++)
                {
                    var step = q.Steps![i];
                    output.Add(new ActionDetail($"{indent}Paso {i + 1}", ActionKinds.LabelOf(step)));
                    Collect(step, vars, output, depth + 1);
                }

                break;
            case UnknownAction u:
                Add("Tipo", u.Type);
                break;
            default:
                Add("Acción", ActionKinds.LabelOf(action));
                break;
        }
    }

    /// <summary>Appends the value of each variable the text uses: <c>${repo}</c> becomes <c>${repo} = ~/api</c>.</summary>
    private static string Expand(string text, IReadOnlyDictionary<string, string>? vars)
    {
        var names = VariableExpander.FindReferences(text).Distinct().ToList();
        if (names.Count == 0) return text;
        var values = names.Select(n => vars is not null && vars.TryGetValue(n, out var v) ? $"${{{n}}} = {v}" : $"${{{n}}} (sin definir)");
        return text + "  [" + string.Join("; ", values) + "]";
    }

    private static string Quote(string text) => text.Contains(' ') ? $"\"{text}\"" : text;
}
