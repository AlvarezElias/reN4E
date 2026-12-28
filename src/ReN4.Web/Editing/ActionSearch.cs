using System.Text.RegularExpressions;
using ReN4.Core.Actions;
using ReN4.Core.Model;
using ReN4.Core.Runtime;

namespace ReN4.Web.Editing;

/// <summary>Something the user can pick to make a control do it, complete unless <see cref="Unfinished"/>.</summary>
public sealed record ActionSuggestion(string Title, string Detail)
{
    public ProfileAction? Action { get; init; }

    /// <summary>For the turn of a knob: what each side does.</summary>
    public (ProfileAction Left, ProfileAction Right)? Turn { get; init; }

    /// <summary>The text for a control that has neither text nor image.</summary>
    public string? Label { get; init; }

    /// <summary>The app whose icon goes with <see cref="Label"/>.</summary>
    public string? AppId { get; init; }

    /// <summary>The action needs something else, such as an address, before it works.</summary>
    public bool Unfinished { get; init; }
}

/// <summary>What the knob being edited already does with each gesture that a combination fills.</summary>
public sealed record KnobUse(ProfileAction? Left, ProfileAction? Right, ProfileAction? Press)
{
    /// <summary>Some look of the knob does its own thing when pressed, whatever the knob does.</summary>
    public bool StatesOwnPress { get; init; }
}

/// <param name="Slot">Where the action goes, or <see cref="ControlParts.Turn"/> for both sides of a knob.</param>
/// <param name="Apps">The installed apps, or null when the user has not let reN4 read them.</param>
public sealed record ActionSearchScope(string Slot, IReadOnlyList<InstalledApp>? Apps, Profile Profile, IReadOnlyList<ProfileSummary> Profiles)
{
    /// <summary>Set on any part of a knob outside its states, where one choice can fill turning and pressing.</summary>
    public KnobUse? Knob { get; init; }
}

/// <summary>A titled list of suggestions to pick from without typing.</summary>
public sealed record SuggestionGroup(string Title, IReadOnlyList<ActionSuggestion> Items);

/// <summary>
/// Finds actions by what people want to do ("subir volumen", "abrir finder", "⌘⇧M"), without a network or an AI.
/// Filler words are dropped, so a whole sentence works too: "quiero que este botón abra la carpeta download usando finder".
/// </summary>
public static partial class ActionSearch
{
    public const int MaxResults = 8;

    /// <summary>A suggestion and the words that find it. One of the <see cref="Names"/> has to match; the rest only add up.</summary>
    private sealed record Entry(ActionSuggestion Suggestion, string[] Names, string[] Hints, int Priority = 0);

    private static readonly HashSet<string> Filler = new(StringComparer.Ordinal)
    {
        "quiero", "queres", "quisiera", "necesito", "que", "este", "esta", "esto", "boton", "tecla", "perilla", "haga", "hace", "hacer", "haz",
        "abra", "abre", "abrir", "abri", "abrime", "open", "launch", "lanzar", "lanza", "lance", "iniciar", "inicie", "ejecute", "mostrar", "muestre",
        "usando", "usa", "usar", "con", "el", "la", "lo", "los", "las", "un", "una", "unos", "unas", "de", "del", "en", "mi", "mis", "a", "al",
        "por", "para", "favor", "me", "app", "aplicacion", "programa", "y", "o", "ir", "vaya", "ve", "se", "cuando", "toque", "toco", "presione",
        "presiono", "apriete", "aprieto", "gire", "giro", "the", "to",
    };

    private static readonly (string Path, string Name, string[] Names)[] Folders =
    [
        ("~/Downloads", "Descargas", ["descargas", "downloads", "bajadas"]),
        ("~/Documents", "Documentos", ["documentos", "documents"]),
        ("~/Desktop", "Escritorio", ["escritorio", "desktop"]),
        ("~/Pictures", "Imágenes", ["imagenes", "fotos", "pictures"]),
        ("~/Music", "Música", ["musica", "music"]),
        ("~/Movies", "Películas", ["peliculas", "videos", "movies"]),
        ("/Applications", "Aplicaciones", ["aplicaciones", "applications", "apps"]),
        ("~", "Carpeta de inicio", ["inicio", "home", "usuario"]),
    ];

    /// <summary>Apps every Mac has, for when the list of installed apps is off. Finder is never in that list.</summary>
    private static readonly InstalledApp[] MacApps =
    [
        new("Finder", "com.apple.finder"), new("Safari", "com.apple.Safari"), new("Mail", "com.apple.mail"),
        new("Calendario", "com.apple.iCal"), new("Notas", "com.apple.Notes"), new("Recordatorios", "com.apple.reminders"),
        new("Mensajes", "com.apple.MobileSMS"), new("FaceTime", "com.apple.FaceTime"), new("Música", "com.apple.Music"),
        new("Fotos", "com.apple.Photos"), new("Mapas", "com.apple.Maps"), new("Terminal", "com.apple.Terminal"),
        new("Calculadora", "com.apple.calculator"), new("Vista Previa", "com.apple.Preview"),
        new("Ajustes del Sistema", "com.apple.systempreferences"), new("Monitor de Actividad", "com.apple.ActivityMonitor"),
        new("App Store", "com.apple.AppStore"), new("Atajos", "com.apple.shortcuts"),
    ];

    private static readonly (string Name, string Url)[] Sites =
    [
        ("YouTube", "https://www.youtube.com"), ("Gmail", "https://mail.google.com"), ("Google", "https://www.google.com"),
        ("Google Calendar", "https://calendar.google.com"), ("Google Drive", "https://drive.google.com"), ("Google Meet", "https://meet.google.com"),
        ("GitHub", "https://github.com"), ("ChatGPT", "https://chatgpt.com"), ("Claude", "https://claude.ai"),
        ("WhatsApp", "https://web.whatsapp.com"), ("Netflix", "https://www.netflix.com"), ("LinkedIn", "https://www.linkedin.com"),
    ];

    private static readonly HashSet<string> NeedMore =
    [
        ActionTypes.AppOpen, ActionTypes.UrlOpen, ActionTypes.FileOpen, ActionTypes.ProcessRun, ActionTypes.TerminalRun, ActionTypes.Hotkey,
        ActionTypes.TextType, ActionTypes.PageGoto, ActionTypes.ProfileSwitch, ActionTypes.Sequence, ActionTypes.Delay, ActionTypes.ShortcutRun,
        ActionTypes.AppleScript,
    ];

    public static string? FolderName(string? path) => Folders.FirstOrDefault(f => f.Path == path?.TrimEnd('/')).Name;

    public static ActionSuggestion Generic(ActionKind kind) => new(kind.Label, kind.Help) { Action = kind.Create(), Unfinished = NeedMore.Contains(kind.Type) };

    /// <summary>What to offer before anything is typed.</summary>
    public static IReadOnlyList<ActionSuggestion> Ideas(ActionSearchScope scope)
    {
        if (scope.Slot == ControlParts.Turn) return Turns().Select(e => e.Suggestion).ToList();
        if (IsSideOfTurn(scope.Slot) || scope.Slot.StartsWith("onSwipe", StringComparison.Ordinal))
        {
            return Levels(scope.Slot).Concat(Navigation(scope)).Select(e => e.Suggestion).Take(6).ToList();
        }

        return
        [
            Generic(ActionKinds.Find(ActionTypes.AppOpen)!) with { Title = "Abrir una app" },
            Generic(ActionKinds.Find(ActionTypes.UrlOpen)!) with { Title = "Abrir una página web" },
            Generic(ActionKinds.Find(ActionTypes.Hotkey)!) with { Title = "Apretar un atajo de teclado" },
            .. new[] { "silenciar sonido", "play", "captura" }.Select(query => Find(query, scope)[0]),
        ];
    }

    public static IReadOnlyList<ActionSuggestion> Find(string? query, ActionSearchScope scope)
    {
        var text = (query ?? "").Trim();
        if (text.Length == 0) return Ideas(scope);
        var turn = scope.Slot == ControlParts.Turn;
        var typed = HotkeyParts.FromTyping(text)?.Format();
        var literal = turn ? [] : Literal(text).ToList();

        var all = SearchText.Words(text);
        var words = all.Where(word => !Filler.Contains(word)).Distinct(StringComparer.Ordinal).ToArray();
        // "abrir" on its own is a fair question: nothing is filler when there is nothing else.
        if (words.Length == 0) words = all;

        var found = Rank(words, turn ? Turns() : Entries(scope));
        var combos = scope.Knob is null ? [] : Rank(words, ComboEntries(scope.Knob));
        if (scope.Knob is { } knob && typed is not null)
        {
            combos = [.. ShortcutIndex.Combos.Where(c => Presses(c, typed)).Select(c => (Suggest(c, knob), 4.0)), .. combos];
        }

        var results = literal.Concat(found.Select(x => x.Suggestion)).ToList();
        if (combos.Count > 0)
        {
            // Enter takes the first one, and a combination rewrites three gestures: it only leads when there is
            // nothing else or it was asked for by its name.
            var named = words.Length < 2 ? null
                : combos.Select(x => x.Suggestion).FirstOrDefault(c => words.All(SearchText.Words(c.Title).Contains));
            if (named is not null) results.Insert(0, named);
            results.InsertRange(Math.Min(1, results.Count), combos.Select(x => x.Suggestion).Where(c => c != named));
        }

        return results.DistinctBy(s => (s.Title, s.Action, s.Turn)).Take(MaxResults).ToList();
    }

    private static List<(ActionSuggestion Suggestion, double Score)> Rank(string[] words, IEnumerable<Entry> entries) =>
        words.Length == 0 ? [] : entries
            .Select(entry => (Entry: entry, Score: Score(words, entry)))
            .Where(x => x.Score > 0)
            .OrderByDescending(x => x.Score).ThenByDescending(x => x.Entry.Priority)
            .Select(x => (x.Entry.Suggestion, x.Score))
            .ToList();

    /// <summary>Everything that can be picked without typing, besides the kinds of action.</summary>
    public static IReadOnlyList<SuggestionGroup> Browse(ActionSearchScope scope)
    {
        var turn = scope.Slot == ControlParts.Turn;
        var groups = new List<SuggestionGroup>();
        if (turn) groups.Add(new("Girar a cada lado", Turns().Select(e => e.Suggestion).ToList()));
        if (scope.Knob is { } knob) groups.Add(new("Combinaciones: girar y presionar", ShortcutIndex.Combos.Select(c => Suggest(c, knob)).ToList()));
        if (!turn)
        {
            groups.AddRange(ShortcutIndex.All.GroupBy(s => s.Category)
                .Select(g => new SuggestionGroup("Atajos: " + g.Key, g.Select(s => s.Suggestion).ToList())));
        }

        return groups;
    }

    // ---- turning and pressing at once ----

    private static IEnumerable<Entry> ComboEntries(KnobUse knob) =>
        ShortcutIndex.Combos.Select(c => new Entry(Suggest(c, knob), c.Names, c.Hints, c.Priority));

    private static bool Presses(KnobCombo combo, string keys) =>
        new[] { combo.Left, combo.Right, combo.Press }.Any(a => a is HotkeyAction h && HotkeyParts.Parse(h.Keys).Format() == keys);

    private static ActionSuggestion Suggest(KnobCombo combo, KnobUse knob)
    {
        var detail = $"Al girar: {combo.LeftPhrase} y {combo.RightPhrase}. Al presionar: {combo.PressPhrase}.";
        var replaced = new List<string>();
        var left = knob.Left is not null && knob.Left != combo.Left;
        var right = knob.Right is not null && knob.Right != combo.Right;
        if (left && right) replaced.Add("al girar");
        else if (left) replaced.Add("al girar a la izquierda");
        else if (right) replaced.Add("al girar a la derecha");
        if (knob.Press is not null && knob.Press != combo.Press) replaced.Add("al presionar");
        if (replaced.Count > 0) detail += $" Reemplaza lo que ya hace {string.Join(" y ", replaced)}.";

        if (knob.StatesOwnPress) detail += " En los aspectos con acción propia, presionar seguirá haciendo lo suyo.";

        return new(combo.Title, detail) { Turn = (combo.Left, combo.Right), Action = combo.Press, Label = combo.Label };
    }

    private static double Score(string[] words, Entry entry)
    {
        double total = 0;
        int matched = 0, named = 0;
        foreach (var word in words)
        {
            var name = entry.Names.Select(w => SearchText.Match(word, w)).DefaultIfEmpty().Max();
            var hint = entry.Hints.Select(w => SearchText.Match(word, w)).DefaultIfEmpty().Max();
            if (Math.Max(name, hint) == 0) continue;
            matched++;
            if (name > 0) named++;
            total += Math.Max(name, hint * 0.75);
        }

        // Without its own name, a suggestion only fits when it explains every word.
        if (matched * 2 < words.Length || named == 0 && matched < words.Length) return 0;
        // Between two apps that match the same, the shorter name is closer: "Notas" before "Notas de voz".
        return total / words.Length - (entry.Suggestion.AppId is null ? 0 : entry.Suggestion.Title.Length * 0.001);
    }

    // ---- what the text says literally ----

    private static IEnumerable<ActionSuggestion> Literal(string text)
    {
        if (HotkeyParts.FromTyping(text) is { } hotkey)
        {
            if (ShortcutIndex.All.FirstOrDefault(s => HotkeyParts.Parse(s.Keys).Format() == hotkey.Format()) is { } known)
            {
                yield return known.Suggestion;
                yield break;
            }

            var symbols = string.Concat(hotkey.Symbols());
            yield return new($"Apretar {symbols}", "Atajo de teclado") { Action = new HotkeyAction { Keys = hotkey.Format() }, Label = symbols };
        }

        foreach (var word in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (Address().IsMatch(word))
            {
                var url = word.Contains("://") ? word : (word.StartsWith("localhost", StringComparison.OrdinalIgnoreCase) ? "http://" : "https://") + word;
                var site = url[(url.IndexOf("://", StringComparison.Ordinal) + 3)..].Split('/')[0];
                yield return new($"Abrir {word}", "Página web") { Action = new UrlOpenAction { Url = url }, Label = site.StartsWith("www.", StringComparison.Ordinal) ? site[4..] : site };
                yield break;
            }
        }

        if (text.StartsWith("~/", StringComparison.Ordinal) || text is ['/', not '/', ..])
        {
            var name = text.TrimEnd('/').Split('/')[^1];
            yield return new($"Abrir {name}", text) { Action = new FileOpenAction { Path = text }, Label = name };
        }

        var space = text.IndexOf(' ');
        if (space < 0) yield break;
        var rest = text[(space + 1)..].Trim();
        switch (SearchText.Normalize(text[..space]))
        {
            case "escribir" or "escribi" or "escribe" or "tipear":
                yield return new($"Escribir «{rest}»", "Lo teclea en la app que esté al frente") { Action = new TextTypeAction { Text = rest }, Label = rest };
                break;
            case "ejecutar" or "correr" or "corre" or "run":
                yield return new($"Correr «{rest}»", "En una ventana de Terminal") { Action = new TerminalRunAction { Command = rest }, Label = rest.Split(' ')[0] };
                break;
        }
    }

    [GeneratedRegex(@"^(https?://\S+|localhost(:\d+)?(/\S*)?|([\p{L}\d-]+\.)+(?!app$|txt$|pdf$|png$|jpg$|sh$)\p{L}{2,}(:\d+)?(/\S*)?)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Address();

    // ---- what the editor knows how to do ----

    private static IEnumerable<Entry> Entries(ActionSearchScope scope) =>
    [
        .. Apps(scope), .. Levels(scope.Slot), .. Sound(), .. Navigation(scope), .. FolderEntries(), .. HotkeyEntries(scope), .. SiteEntries(), .. Kinds(),
    ];

    private static IEnumerable<Entry> Apps(ActionSearchScope scope) =>
        (scope.Apps is { } installed ? installed.Append(MacApps[0]) : MacApps).DistinctBy(app => app.BundleId, StringComparer.OrdinalIgnoreCase)
            .Select(app => new Entry(new($"Abrir {app.Name}", "App")
            {
                Action = new AppOpenAction { BundleId = app.BundleId }, Label = app.Name, AppId = app.BundleId,
            }, [.. SearchText.Words(app.Name), .. MacNames(app.BundleId)], [], 5));

    /// <summary>The system lists its apps in one language, and people ask for them in either.</summary>
    private static string[] MacNames(string id) => id switch
    {
        "com.apple.iCal" => ["calendario", "calendar"],
        "com.apple.Notes" => ["notas", "notes"],
        "com.apple.reminders" => ["recordatorios", "reminders"],
        "com.apple.MobileSMS" => ["mensajes", "messages"],
        "com.apple.Music" => ["musica", "music"],
        "com.apple.Photos" => ["fotos", "photos"],
        "com.apple.Maps" => ["mapas", "maps"],
        "com.apple.calculator" => ["calculadora", "calculator"],
        "com.apple.Preview" => ["preview", "previa"],
        "com.apple.mail" => ["mail", "correo"],
        "com.apple.systempreferences" => ["ajustes", "settings", "configuracion", "preferencias"],
        "com.apple.shortcuts" => ["atajos", "shortcuts"],
        "com.apple.ActivityMonitor" => ["monitor", "actividad", "activity"],
        _ => [],
    };

    private static bool IsSideOfTurn(string slot) => slot.StartsWith("onRotate", StringComparison.Ordinal);

    /// <summary>Up and down of everything with a level. The side of the knob decides which one comes first.</summary>
    private static IEnumerable<Entry> Levels(string slot)
    {
        var down = slot == "onRotateLeft";
        string[] more = ["subir", "sube", "suba", "subi", "aumentar", "mas"];
        string[] less = ["bajar", "baja", "baje", "disminuir", "menos"];
        string[] volume = ["volumen", "volume"];
        string[] bright = ["brillo", "brightness"];
        string[] screen = [.. bright, "display"];
        yield return new(new("Subir el volumen", "Del Mac") { Action = new AudioVolumeAction { Step = 5 }, Label = "Subir" }, [.. volume, "fuerte"], [.. more, "sonido", "audio", "mac"], down ? 8 : 9);
        yield return new(new("Bajar el volumen", "Del Mac") { Action = new AudioVolumeAction { Step = -5 }, Label = "Bajar" }, [.. volume, "despacio", "bajito"], [.. less, "sonido", "audio", "mac"], down ? 9 : 8);
        yield return new(new("Subir el brillo del Mac", "De la pantalla") { Action = new ScreenBrightnessAction { Step = 10 }, Label = "Brillo +" }, screen, [.. more, "pantalla", "monitor", "mac"], down ? 6 : 7);
        yield return new(new("Bajar el brillo del Mac", "De la pantalla") { Action = new ScreenBrightnessAction { Step = -10 }, Label = "Brillo -" }, screen, [.. less, "pantalla", "monitor", "mac"], down ? 7 : 6);
        yield return new(new("Subir el brillo del N4E", "De sus teclas") { Action = new DeviceBrightnessAction { Step = 10 }, Label = "Brillo +" }, bright, [.. more, "n4e", "equipo", "teclas"], down ? 2 : 3);
        yield return new(new("Bajar el brillo del N4E", "De sus teclas") { Action = new DeviceBrightnessAction { Step = -10 }, Label = "Brillo -" }, bright, [.. less, "n4e", "equipo", "teclas"], down ? 3 : 2);
    }

    private static IEnumerable<Entry> Sound() =>
    [
        new(new("Silenciar o activar el sonido", "Del Mac") { Action = new AudioMuteAction { Mode = "toggle" }, Label = "Silencio" },
            ["silenciar", "silencio", "mute", "mutear"], ["sonido", "audio", "volumen", "mac"], 9),
        new(new("Silenciar o activar el micrófono", "Del Mac, para todas las apps") { Action = new AudioMuteAction { Mode = "toggle", Microphone = true }, Label = "Micrófono" },
            ["microfono", "mic", "micro", "mute", "mutear"], ["silenciar", "silencio", "apagar", "mac"], 8),
        new(new("Reproducir o pausar", "Lo que esté sonando") { Action = new MediaAction { Command = "playpause" }, Label = "Play" },
            ["play", "pausa", "pausar", "reproducir", "pause"], ["musica", "cancion", "video", "spotify"], 7),
        new(new("Canción siguiente", "De lo que esté sonando") { Action = new MediaAction { Command = "next" }, Label = "Siguiente" },
            ["siguiente", "next", "proxima"], ["musica", "cancion", "tema", "video", "saltar"], 7),
        new(new("Canción anterior", "De lo que esté sonando") { Action = new MediaAction { Command = "previous" }, Label = "Anterior" },
            ["anterior", "previous"], ["musica", "cancion", "tema", "video", "volver"], 7),
    ];

    private static IEnumerable<Entry> Navigation(ActionSearchScope scope)
    {
        yield return new(new("Página siguiente", "Del N4E") { Action = new PageNextAction(), Label = "Siguiente" }, ["pagina", "page"], ["siguiente", "proxima", "cambiar", "n4e"], 6);
        yield return new(new("Página anterior", "Del N4E") { Action = new PagePreviousAction(), Label = "Anterior" }, ["pagina", "page"], ["anterior", "volver", "cambiar", "n4e"], 5);
        foreach (var page in scope.Profile.Pages)
        {
            var name = page.Name ?? page.Id;
            yield return new(new($"Ir a la página {name}", "Del N4E") { Action = new PageGotoAction { Page = page.Id }, Label = name }, SearchText.Words(name), ["pagina", "page"], 4);
        }

        foreach (var profile in scope.Profiles.Where(p => p.Id != scope.Profile.Id))
        {
            yield return new(new($"Cambiar al perfil {profile.Name}", "Todas las teclas y perillas") { Action = new ProfileSwitchAction { Profile = profile.Id }, Label = profile.Name },
                SearchText.Words(profile.Name), ["perfil", "profile", "cambiar"], 3);
        }

        yield return new(new("Perfil siguiente", "Todas las teclas y perillas") { Action = new ProfileNextAction(), Label = "Perfil" }, ["perfil", "profile"], ["siguiente", "cambiar"], 2);
        yield return new(new("Perfil anterior", "Todas las teclas y perillas") { Action = new ProfilePreviousAction(), Label = "Perfil" }, ["perfil", "profile"], ["anterior", "volver"], 1);
    }

    private static IEnumerable<Entry> FolderEntries() => Folders.Select((folder, index) => new Entry(
        new(folder.Path == "~" ? "Abrir tu carpeta de inicio" : $"Abrir {folder.Name}", "Carpeta, en Finder") { Action = new FileOpenAction { Path = folder.Path }, Label = folder.Name },
        folder.Names, ["carpeta", "folder", "finder", "archivos"], -index));

    private static IEnumerable<Entry> HotkeyEntries(ActionSearchScope scope)
    {
        // Touching the screen of a knob does the same as pressing it unless told otherwise.
        var gesture = scope.Knob is not null && scope.Slot == "onTap" ? "onPress"
            : scope.Knob is not null || IsSideOfTurn(scope.Slot) ? scope.Slot : null;
        return ShortcutIndex.All.Select(s => new Entry(s.Suggestion, s.Names, s.Hints, s.Gesture == gesture && gesture is not null ? s.Priority + 10 : s.Priority));
    }

    private static IEnumerable<Entry> SiteEntries() => Sites.Select(s => new Entry(
        new($"Abrir {s.Name} en la web", new Uri(s.Url).Host) { Action = new UrlOpenAction { Url = s.Url }, Label = s.Name },
        SearchText.Words(s.Name), ["web", "sitio", "pagina"], -5));

    private static IEnumerable<Entry> Kinds() => ActionKinds.All.Where(kind => NeedMore.Contains(kind.Type)).Select(kind => new Entry(
        Generic(kind), [.. SearchText.Words(kind.Label).Where(w => !Filler.Contains(w)), .. KindNames(kind.Type)], SearchText.Words(kind.Group), -10));

    private static string[] KindNames(string type) => type switch
    {
        ActionTypes.AppOpen => ["abrir", "app", "aplicacion"],
        ActionTypes.UrlOpen => ["abrir", "pagina", "sitio", "link", "enlace", "url", "navegador"],
        ActionTypes.FileOpen => ["abrir", "carpeta", "documento"],
        ActionTypes.TextType => ["frase", "firma", "tipear"],
        ActionTypes.Sequence => ["varias", "macro", "seguidas"],
        ActionTypes.TerminalRun => ["consola", "shell", "script", "comando"],
        ActionTypes.ShortcutRun => ["shortcut", "automatizacion"],
        _ => [],
    };

    // ---- both sides of a knob at once ----

    private static IEnumerable<Entry> Turns() =>
    [
        Pair("Volumen del Mac", "Volumen", new AudioVolumeAction { Step = -5 }, new AudioVolumeAction { Step = 5 }, "Baja y sube",
            ["volumen", "volume", "fuerte"], ["sonido", "audio", "subir", "bajar", "mas", "menos", "mac"], 9),
        Pair("Brillo del Mac", "Brillo", new ScreenBrightnessAction { Step = -10 }, new ScreenBrightnessAction { Step = 10 }, "Baja y sube",
            ["brillo", "brightness", "display"], ["pantalla", "monitor", "subir", "bajar", "mas", "menos", "mac"], 8),
        Pair("Cambiar de página", "Página", new PagePreviousAction(), new PageNextAction(), "Anterior y siguiente, en el N4E",
            ["pagina", "paginas", "page"], ["cambiar", "siguiente", "anterior", "n4e"], 7),
        Pair("Cambiar de canción", "Música", new MediaAction { Command = "previous" }, new MediaAction { Command = "next" }, "Anterior y siguiente",
            ["cancion", "musica", "tema"], ["cambiar", "siguiente", "anterior", "spotify"], 6),
        Pair("Zoom", "Zoom", new HotkeyAction { Keys = "cmd+-" }, new HotkeyAction { Keys = "cmd+=" }, "Alejar y acercar, con ⌘- y ⌘+",
            ["zoom", "acercar", "alejar"], ["agrandar", "achicar", "subir", "bajar"], 5),
        Pair("Deshacer y rehacer", "Deshacer", new HotkeyAction { Keys = "cmd+z" }, new HotkeyAction { Keys = "shift+cmd+z" }, "Con ⌘Z y ⇧⌘Z",
            ["deshacer", "rehacer", "undo", "redo"], [], 4),
        Pair("Brillo del N4E", "Brillo N4E", new DeviceBrightnessAction { Step = -10 }, new DeviceBrightnessAction { Step = 10 }, "Baja y sube",
            ["brillo", "brightness"], ["n4e", "equipo", "teclas", "subir", "bajar"], 3),
        Pair("Cambiar de perfil", "Perfil", new ProfilePreviousAction(), new ProfileNextAction(), "Anterior y siguiente",
            ["perfil", "perfiles", "profile"], ["cambiar", "siguiente", "anterior"], 2),
    ];

    private static Entry Pair(string title, string label, ProfileAction left, ProfileAction right, string detail, string[] names, string[] hints, int priority) =>
        new(new(title, detail) { Turn = (left, right), Label = label }, names, hints, priority);
}
