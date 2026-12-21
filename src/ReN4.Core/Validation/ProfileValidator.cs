using ReN4.Core.Actions;
using ReN4.Core.Model;
using ReN4.Core.Variables;

namespace ReN4.Core.Validation;

public sealed record ValidationOptions
{
    public PanelLayout Layout { get; init; } = PanelLayout.N4;

    /// <summary>Checks that a relative asset exists. Null skips the check (the loader provides it).</summary>
    public Func<string, bool>? AssetExists { get; init; }

    /// <summary>Ids of existing profiles, for <c>profile.switch</c>. Null skips the check.</summary>
    public IReadOnlySet<string>? KnownProfileIds { get; init; }
}

public static class ProfileValidator
{
    public const int MaxDelayMilliseconds = 300_000;
    public const int MaxTimeoutSeconds = 3_600;
    public const int MaxSequenceDepth = 8;

    private static readonly string[] MediaCommands = ["playpause", "next", "previous"];
    private static readonly string[] MuteModes = ["toggle", "on", "off"];
    private static readonly string[] FeedbackModes = ["silent", "system"];
    private static readonly string[] ErrorModes = ["stop", "continue"];
    private static readonly string[] Fits = ["contain", "cover"];
    private static readonly string[] Positions = ["top", "middle", "bottom"];
    private static readonly string[] Modifiers = ["cmd", "command", "shift", "alt", "option", "opt", "ctrl", "control", "fn"];

    public static IReadOnlyList<ValidationIssue> Validate(Profile profile, ValidationOptions? options = null) =>
        new Run(profile, options ?? new ValidationOptions()).Execute();

    public static bool IsValidId(string? id)
    {
        if (string.IsNullOrEmpty(id) || id.Length > 64) return false;
        if (!(char.IsAsciiLetterLower(id[0]) || char.IsAsciiDigit(id[0]))) return false;
        return id.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c is '-' or '_');
    }

    /// <summary>True for relative paths that stay inside the profile folder.</summary>
    public static bool IsSafeRelativePath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return false;
        if (path[0] is '/' or '\\' or '~') return false;
        if (path.Length >= 2 && path[1] == ':') return false;
        if (path.Contains('\0')) return false;
        return !path.Split('/', '\\').Any(s => s == "..");
    }

    private sealed class Run(Profile profile, ValidationOptions options)
    {
        private readonly List<ValidationIssue> _issues = [];
        private readonly HashSet<string> _pageIds = [.. profile.Pages.Select(p => p.Id)];

        public IReadOnlyList<ValidationIssue> Execute()
        {
            if (profile.SchemaVersion != ProfileSchema.CurrentVersion)
            {
                Error("/schemaVersion", IssueCodes.SchemaUnsupported,
                    $"La versión {profile.SchemaVersion} del formato no está soportada; se espera la {ProfileSchema.CurrentVersion}.");
            }

            if (!IsValidId(profile.Id))
            {
                Error("/id", IssueCodes.IdInvalid, "El id debe usar solo minúsculas, números, guion y guion bajo (máximo 64 caracteres).");
            }

            if (string.IsNullOrWhiteSpace(profile.Name)) Error("/name", IssueCodes.NameMissing, "El perfil necesita un nombre.");

            if (profile.ActivateWhen?.Apps is { } apps)
            {
                for (var i = 0; i < apps.Count; i++)
                {
                    if (string.IsNullOrWhiteSpace(apps[i]))
                    {
                        Error($"/activateWhen/apps/{i}", IssueCodes.ValueInvalid, "El identificador de la app no puede estar vacío.");
                    }
                }
            }

            if (profile.Variables is { } vars)
            {
                foreach (var name in vars.Keys.Where(n => !VariableExpander.IsValidName(n)))
                {
                    Error(JsonPointer.Append("/variables", name), IssueCodes.VariableInvalid,
                        $"El nombre de variable \"{name}\" no es válido: usa letras, números y guion bajo, sin empezar por número.");
                }
            }

            if (profile.Pages.Count == 0) Error("/pages", IssueCodes.PagesEmpty, "El perfil necesita al menos una página.");

            ValidateControls(profile.Knobs, profile.Strip, "");

            var seen = new HashSet<string>();
            for (var i = 0; i < profile.Pages.Count; i++)
            {
                var page = profile.Pages[i];
                var path = JsonPointer.Append("/pages", i);
                if (!IsValidId(page.Id))
                {
                    Error(path + "/id", IssueCodes.IdInvalid, "El id de la página debe usar solo minúsculas, números, guion y guion bajo (máximo 64 caracteres).");
                }
                else if (!seen.Add(page.Id))
                {
                    Error(path + "/id", IssueCodes.IdDuplicate, $"Ya existe otra página con el id \"{page.Id}\".");
                }

                ValidatePage(page, path);
            }

            return _issues;
        }

        private void ValidatePage(Page page, string path)
        {
            foreach (var (coord, key) in page.Keys.OrEmpty())
            {
                var keyPath = JsonPointer.Append(path + "/keys", coord);
                ValidateKeyCoordinate(coord, keyPath);
                ValidateStates(key.States, key.StateSource, keyPath);
                ValidateIcon(key.Icon, keyPath + "/icon");
                ValidateStyle(key.Style, keyPath + "/style");
                Action(key.OnPress, keyPath + "/onPress");
                Action(key.OnRelease, keyPath + "/onRelease");
                Action(key.OnLongPress, keyPath + "/onLongPress");
            }

            ValidateControls(page.Knobs, page.Strip, path);
        }

        private void ValidateControls(IReadOnlyDictionary<string, KnobSpec>? knobs, StripSpec? strip, string path)
        {
            foreach (var (id, knob) in knobs.OrEmpty())
            {
                var knobPath = JsonPointer.Append(path + "/knobs", id);
                if (!int.TryParse(id, out var n) || n < 1 || n > options.Layout.Knobs || n.ToString() != id)
                {
                    Error(knobPath, IssueCodes.KnobOutOfRange, $"La perilla \"{id}\" no existe: usa un número del 1 al {options.Layout.Knobs}.");
                }

                ValidateStates(knob.States, knob.StateSource, knobPath);
                ValidateIcon(knob.Icon, knobPath + "/icon");
                Action(knob.OnRotateLeft, knobPath + "/onRotateLeft");
                Action(knob.OnRotateRight, knobPath + "/onRotateRight");
                Action(knob.OnPress, knobPath + "/onPress");
            }

            if (strip is not null)
            {
                var stripPath = path + "/strip";
                foreach (var (id, zone) in strip.Zones.OrEmpty())
                {
                    var zonePath = JsonPointer.Append(stripPath + "/zones", id);
                    if (!int.TryParse(id, out var n) || n < 1 || n > options.Layout.Zones || n.ToString() != id)
                    {
                        Error(zonePath, IssueCodes.ZoneOutOfRange, $"La zona \"{id}\" no existe: usa un número del 1 al {options.Layout.Zones}.");
                    }

                    Action(zone.OnTap, zonePath + "/onTap");
                }

                Action(strip.OnSwipeLeft, stripPath + "/onSwipeLeft");
                Action(strip.OnSwipeRight, stripPath + "/onSwipeRight");
            }
        }

        private void ValidateKeyCoordinate(string coord, string path)
        {
            var parts = coord.Split(',');
            if (parts.Length != 2
                || !int.TryParse(parts[0], out var row) || row.ToString() != parts[0]
                || !int.TryParse(parts[1], out var col) || col.ToString() != parts[1])
            {
                Error(path, IssueCodes.KeyInvalid, $"La coordenada \"{coord}\" no es válida: usa \"fila,columna\", por ejemplo \"1,2\".");
                return;
            }

            if (row < 1 || row > options.Layout.Rows || col < 1 || col > options.Layout.Columns)
            {
                Error(path, IssueCodes.KeyOutOfRange,
                    $"La tecla \"{coord}\" está fuera del panel: filas 1 a {options.Layout.Rows}, columnas 1 a {options.Layout.Columns}.");
            }
        }

        private void ValidateStates(IReadOnlyList<ControlState>? states, StateSource? source, string path)
        {
            if (source is not null)
            {
                if (states?.Count != 2)
                    Error(path + "/states", IssueCodes.StatesInvalid, "Según el sistema requiere dos estados, inactivo y activo.");
                var valid = source.Type switch
                {
                    "audio.muted" or "microphone.muted" => source.BundleId is null,
                    "app.frontmost" or "app.running" => !string.IsNullOrWhiteSpace(source.BundleId)
                        && !source.BundleId.Any(char.IsControl),
                    "media.playing" => source.BundleId is "com.apple.Music" or "com.spotify.client",
                    _ => false,
                };
                if (!valid)
                    Error(path + "/stateSource", IssueCodes.StatesInvalid, "Elige una fuente de estado válida y, si corresponde, una app.");
            }
            if (states is null) return;
            if (source is null && states.Count < 2)
            {
                Error(path + "/states", IssueCodes.StatesInvalid, "Añade al menos dos estados o elige un solo aspecto.");
            }

            for (var i = 0; i < states.Count; i++)
            {
                var prefix = $"{path}/states/{i}";
                ValidateIcon(states[i].Icon, prefix + "/icon");
                ValidateStyle(states[i].Style, prefix + "/style");
                Action(states[i].OnPress, prefix + "/onPress");
            }
        }

        private void ValidateIcon(IconSpec? icon, string path)
        {
            if (icon is null) return;
            if (icon.GiphyId is { } id && (!IconSpec.ValidGiphyId(id) || icon.File is not null))
                Error(path + "/giphyId", IssueCodes.ValueInvalid, "Usa solo un identificador de GIPHY de hasta 64 letras y números, sin archivo.");
            if (icon.File is { } file)
            {
                if (!IsSafeRelativePath(file))
                {
                    Error(path + "/file", IssueCodes.PathNotRelative,
                        "La ruta del icono debe ser relativa y quedarse dentro de la carpeta del perfil (sin ruta absoluta, \"~\" ni \"..\").");
                }
                else if (options.AssetExists is { } exists && !exists(file))
                {
                    Error(path + "/file", IssueCodes.AssetMissing, $"No se encontró el archivo \"{file}\".");
                }
            }

            if (icon.Fit is { } fit && !Fits.Contains(fit))
            {
                Error(path + "/fit", IssueCodes.ValueInvalid, "El ajuste del icono debe ser \"contain\" o \"cover\".");
            }

            if (icon.MaxFps is { } fps && fps is < 1 or > 30)
            {
                Error(path + "/maxFps", IssueCodes.OutOfRange, "maxFps debe estar entre 1 y 30.");
            }
        }

        private void ValidateStyle(KeyStyle? style, string path)
        {
            if (style is null) return;
            if (style.Background is { } bg)
            {
                if (bg.IsGradient)
                {
                    CheckColor(bg.From, path + "/background/from");
                    CheckColor(bg.To, path + "/background/to");
                }
                else
                {
                    CheckColor(bg.Color, path + "/background");
                }
            }

            if (style.TitleColor is not null) CheckColor(style.TitleColor, path + "/titleColor");
            if (style.TitleSize is { } size && size is < 6 or > 72)
            {
                Error(path + "/titleSize", IssueCodes.OutOfRange, "titleSize debe estar entre 6 y 72.");
            }

            if (style.TitlePosition is { } pos && !Positions.Contains(pos))
            {
                Error(path + "/titlePosition", IssueCodes.ValueInvalid, "titlePosition debe ser \"top\", \"middle\" o \"bottom\".");
            }
        }

        private void CheckColor(string? color, string path)
        {
            if (!IsColor(color))
            {
                Error(path, IssueCodes.ValueInvalid, "El color debe tener el formato #RRGGBB.");
            }
        }

        private static bool IsColor(string? c) =>
            c is { Length: 7 } && c[0] == '#' && c.Skip(1).All(char.IsAsciiHexDigit);

        private void Action(ProfileAction? action, string path, int depth = 1)
        {
            if (action is null) return;
            switch (action)
            {
                case UnknownAction u:
                    Warn(path, IssueCodes.ActionUnknown,
                        $"El tipo de acción \"{u.Type}\" no se reconoce en esta versión; se conserva en el archivo pero no se ejecutará.");
                    break;
                case AppOpenAction a:
                    if (string.IsNullOrWhiteSpace(a.BundleId) && string.IsNullOrWhiteSpace(a.Path))
                    {
                        Error(path + "/bundleId", IssueCodes.FieldMissing, "Falta el campo obligatorio «Aplicación». Elige una app de la lista o indica su identificador o ruta.");
                    }

                    if (a.CycleWindows == true && a.Toggle == true)
                        Error(path + "/cycleWindows", IssueCodes.ValueInvalid, "Elige entre recorrer ventanas y ocultar la app.");
                    Vars(a.BundleId, path + "/bundleId");
                    Vars(a.Path, path + "/path");
                    break;
                case UrlOpenAction u:
                    Required(u.Url, path + "/url");
                    Vars(u.Url, path + "/url");
                    break;
                case FileOpenAction f:
                    Required(f.Path, path + "/path");
                    Vars(f.Path, path + "/path");
                    break;
                case ProcessRunAction p:
                    Required(p.Executable, path + "/executable");
                    Vars(p.Executable, path + "/executable");
                    for (var i = 0; i < (p.Args?.Count ?? 0); i++) Vars(p.Args![i], $"{path}/args/{i}");
                    Vars(p.WorkingDirectory, path + "/workingDirectory");
                    foreach (var (k, v) in p.Env.OrEmpty()) Vars(v, JsonPointer.Append(path + "/env", k));
                    Range(p.TimeoutSeconds, 1, MaxTimeoutSeconds, path + "/timeoutSeconds", "timeoutSeconds");
                    break;
                case TerminalRunAction t:
                    Required(t.Command, path + "/command");
                    Vars(t.Command, path + "/command");
                    Vars(t.WorkingDirectory, path + "/workingDirectory");
                    break;
                case HotkeyAction h:
                    if (Required(h.Keys, path + "/keys") && !IsHotkey(h.Keys!))
                    {
                        Error(path + "/keys", IssueCodes.ValueInvalid,
                            "El atajo no es válido: usa modificadores y una tecla separados por \"+\", por ejemplo \"cmd+shift+4\".");
                    }

                    break;
                case TextTypeAction t:
                    Required(t.Text, path + "/text");
                    Vars(t.Text, path + "/text");
                    break;
                case MediaAction m:
                    OneOf(m.Command, MediaCommands, path + "/command", "command");
                    break;
                case AudioVolumeAction v:
                    if (v.Step is null) Missing(path + "/step", "step");
                    else if (v.Step == 0 || v.Step is < -100 or > 100)
                    {
                        Error(path + "/step", IssueCodes.OutOfRange, "step debe estar entre -100 y 100 y no puede ser 0.");
                    }

                    if (v.Feedback is not null) OneOf(v.Feedback, FeedbackModes, path + "/feedback", "feedback");
                    break;
                case AudioMuteAction m:
                    if (m.Microphone == true && m.Feedback == "system")
                        Error(path + "/feedback", IssueCodes.ValueInvalid, "El indicador de sonido de macOS solo corresponde a la salida.");
                    OneOf(m.Mode, MuteModes, path + "/mode", "mode");
                    if (m.Feedback is not null) OneOf(m.Feedback, FeedbackModes, path + "/feedback", "feedback");
                    break;
                case ScreenBrightnessAction sb:
                    if ((sb.Step is null) == (sb.Value is null))
                    {
                        Error(path, IssueCodes.ValueInvalid, "Indica exactamente uno de los dos: step o value.");
                    }

                    if (sb.Step == 0) Error(path + "/step", IssueCodes.OutOfRange, "El cambio de brillo no puede ser 0.");
                    Range(sb.Step, -100, 100, path + "/step", "step");
                    Range(sb.Value, 0, 100, path + "/value", "value");
                    break;
                case DeviceBrightnessAction b:
                    if ((b.Step is null) == (b.Value is null))
                    {
                        Error(path, IssueCodes.ValueInvalid, "Indica exactamente uno de los dos: step o value.");
                    }

                    Range(b.Step, -100, 100, path + "/step", "step");
                    Range(b.Value, 0, 100, path + "/value", "value");
                    break;
                case PageGotoAction g:
                    if (Required(g.Page, path + "/page") && !_pageIds.Contains(g.Page!))
                    {
                        Error(path + "/page", IssueCodes.PageNotFound, $"La página \"{g.Page}\" no existe en este perfil.");
                    }

                    break;
                case ProfileSwitchAction s:
                    if (Required(s.Profile, path + "/profile") && options.KnownProfileIds is { } known && !known.Contains(s.Profile!))
                    {
                        Error(path + "/profile", IssueCodes.ProfileNotFound, $"El perfil \"{s.Profile}\" no existe.");
                    }

                    break;
                case SequenceAction q:
                    if (q.OnError is not null) OneOf(q.OnError, ErrorModes, path + "/onError", "onError");
                    if (depth > MaxSequenceDepth)
                    {
                        Error(path, IssueCodes.ActionTooDeep, $"Las secuencias no pueden anidarse más de {MaxSequenceDepth} niveles.");
                        break;
                    }

                    if (q.Steps is not { Count: > 0 })
                    {
                        Error(path + "/steps", IssueCodes.FieldMissing, "La secuencia necesita al menos un paso.");
                        break;
                    }

                    for (var i = 0; i < q.Steps.Count; i++) Action(q.Steps[i], $"{path}/steps/{i}", depth + 1);
                    break;
                case DelayAction d:
                    if (d.Milliseconds is null) Missing(path + "/milliseconds", "milliseconds");
                    Range(d.Milliseconds, 0, MaxDelayMilliseconds, path + "/milliseconds", "milliseconds");
                    break;
                case ShortcutRunAction s:
                    Required(s.Name, path + "/name");
                    break;
                case AppleScriptAction s:
                    Required(s.Script, path + "/script");
                    break;
                case PageNextAction or PagePreviousAction or ProfileNextAction or ProfilePreviousAction:
                    break;
            }
        }

        private static bool IsHotkey(string keys)
        {
            var parts = keys.Split('+', StringSplitOptions.TrimEntries);
            if (parts.Length == 0 || parts.Any(p => p.Length == 0)) return false;
            // Exactly one non-modifier key, always last.
            return parts[..^1].All(p => Modifiers.Contains(p, StringComparer.OrdinalIgnoreCase))
                   && !Modifiers.Contains(parts[^1], StringComparer.OrdinalIgnoreCase);
        }

        private bool Required(string? value, string path)
        {
            if (!string.IsNullOrWhiteSpace(value)) return true;
            Missing(path, path[(path.LastIndexOf('/') + 1)..]);
            return false;
        }

        private void Missing(string path, string field) =>
            Error(path, IssueCodes.FieldMissing, $"Falta el campo obligatorio \"{field}\".");

        private void OneOf(string? value, string[] allowed, string path, string field)
        {
            if (value is null) Missing(path, field);
            else if (!allowed.Contains(value))
            {
                Error(path, IssueCodes.ValueInvalid, $"\"{field}\" debe ser uno de: {string.Join(", ", allowed)}.");
            }
        }

        private void Range(int? value, int min, int max, string path, string field)
        {
            if (value is { } v && (v < min || v > max))
            {
                Error(path, IssueCodes.OutOfRange, $"\"{field}\" debe estar entre {min} y {max}.");
            }
        }

        private void Vars(string? text, string path)
        {
            foreach (var name in VariableExpander.FindReferences(text).Distinct())
            {
                if (profile.Variables?.ContainsKey(name) != true)
                {
                    Error(path, IssueCodes.VariableUndefined, $"La variable \"${{{name}}}\" no está definida en el perfil.");
                }
            }
        }

        private void Error(string path, string code, string message) =>
            _issues.Add(new ValidationIssue(IssueSeverity.Error, path, code, message));

        private void Warn(string path, string code, string message) =>
            _issues.Add(new ValidationIssue(IssueSeverity.Warning, path, code, message));
    }
}
