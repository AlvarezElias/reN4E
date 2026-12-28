using ReN4.Core.Actions;

namespace ReN4.Web.Editing;

/// <summary>A shortcut that works everywhere on a Mac, or in almost any app, and the words that find it.</summary>
public sealed record CommonShortcut(string Category, string Title, string Label, string Keys, string[] Names, string[] Hints)
{
    /// <summary>Breaks ties between suggestions that match the words equally well.</summary>
    public int Priority { get; init; }

    /// <summary>The knob gesture this shortcut belongs to, when it is one of a set. It comes first there.</summary>
    public string? Gesture { get; init; }

    public string Symbols => string.Concat(HotkeyParts.Parse(Keys).Symbols());

    // The Finder ones do something else elsewhere, such as ⌘⌫ in a text editor.
    public ActionSuggestion Suggestion => new(Title, (Category == ShortcutIndex.Finder ? "En Finder · " : "") + "Aprieta " + Symbols)
    {
        Action = new HotkeyAction { Keys = Keys }, Label = Label,
    };
}

/// <summary>Turning both ways and pressing, configured at once. The phrases complete "al … " for each gesture.</summary>
public sealed record KnobCombo(string Title, string Label, ProfileAction Left, ProfileAction Right, ProfileAction Press,
    string LeftPhrase, string RightPhrase, string PressPhrase, string[] Names, string[] Hints)
{
    public int Priority { get; init; }
}

/// <summary>The one place that lists the common shortcuts of macOS. Nothing that belongs to a single app.</summary>
public static class ShortcutIndex
{
    private const string Zoom = "Zoom", Edit = "Edición", Browser = "Navegador", Windows = "Ventanas y escritorios",
        Capture = "Captura", System = "Sistema";

    internal const string Finder = "Finder";

    private const string Left = "onRotateLeft", Right = "onRotateRight", Press = "onPress";

    public static readonly IReadOnlyList<CommonShortcut> All =
    [
        new(Zoom, "Acercar", "Acercar", "cmd+=", ["zoom", "acercar", "agrandar"], ["alejar", "ampliar"]) { Priority = 3, Gesture = Right },
        new(Zoom, "Alejar", "Alejar", "cmd+-", ["zoom", "alejar", "achicar"], ["acercar", "reducir"]) { Priority = 2, Gesture = Left },
        new(Zoom, "Tamaño real (restablecer zoom)", "Zoom 100%", "cmd+0",
            ["zoom", "restablecer", "reestablecer", "resetear", "reset", "original", "100"], ["tamano", "real", "normal"]) { Priority = 1, Gesture = Press },

        new(Edit, "Copiar", "Copiar", "cmd+c", ["copiar", "copy"], ["texto"]) { Priority = 1 },
        new(Edit, "Pegar", "Pegar", "cmd+v", ["pegar", "paste"], ["texto"]) { Priority = 1 },
        new(Edit, "Cortar", "Cortar", "cmd+x", ["cortar", "cut"], ["texto"]),
        new(Edit, "Pegar sin formato", "Pegar solo", "alt+shift+cmd+v", ["pegar", "paste"], ["sin", "formato", "texto", "plano"]),
        new(Edit, "Seleccionar todo", "Todo", "cmd+a", ["seleccionar", "select"], ["todo", "texto"]),
        new(Edit, "Deshacer", "Deshacer", "cmd+z", ["deshacer", "undo"], ["atras", "rehacer"]) { Priority = 1, Gesture = Left },
        new(Edit, "Rehacer", "Rehacer", "shift+cmd+z", ["rehacer", "redo"], ["deshacer"]) { Gesture = Right },
        new(Edit, "Guardar", "Guardar", "cmd+s", ["guardar", "save"], ["archivo"]),
        new(Edit, "Buscar en la página o documento", "Buscar", "cmd+f", ["buscar", "find"], ["pagina", "documento", "texto"]),
        new(Edit, "Imprimir", "Imprimir", "cmd+p", ["imprimir", "print"], ["documento"]),
        new(Edit, "Emojis", "Emojis", "ctrl+cmd+space", ["emoji", "emojis", "emoticon"], ["simbolos"]),

        new(Browser, "Nueva pestaña", "Pestaña", "cmd+t", ["pestana", "tab"], ["nueva", "navegador"]) { Priority = 3, Gesture = Press },
        new(Browser, "Pestaña siguiente", "Pestaña +", "ctrl+tab", ["pestana", "tab"], ["siguiente", "proxima", "navegador"]) { Priority = 2, Gesture = Right },
        new(Browser, "Pestaña anterior", "Pestaña -", "ctrl+shift+tab", ["pestana", "tab"], ["anterior", "navegador"]) { Priority = 1, Gesture = Left },
        new(Browser, "Reabrir la pestaña cerrada", "Reabrir", "shift+cmd+t", ["reabrir", "recuperar"], ["pestana", "tab", "cerrada", "navegador"]),
        new(Browser, "Recargar la página", "Recargar", "cmd+r", ["recargar", "reload", "actualizar", "refrescar"], ["pagina", "navegador"]),
        new(Browser, "Volver atrás", "Atrás", "cmd+[", ["retroceder", "historial", "back"], ["atras", "navegador"]) { Priority = -1, Gesture = Left },
        new(Browser, "Ir adelante", "Adelante", "cmd+]", ["adelante", "historial", "forward"], ["navegador"]) { Priority = -1, Gesture = Right },
        new(Browser, "Ir a la barra de direcciones", "Dirección", "cmd+l", ["direccion", "direcciones"], ["barra", "url", "navegador"]),

        new(Windows, "Cerrar la ventana", "Cerrar", "cmd+w", ["cerrar", "close"], ["ventana", "pestana"]) { Priority = 1 },
        new(Windows, "Nueva ventana", "Ventana", "cmd+n", [], ["nueva", "ventana"]),
        new(Windows, "Minimizar la ventana", "Minimizar", "cmd+m", ["minimizar", "minimize"], ["ventana"]),
        new(Windows, "Ocultar la app", "Ocultar", "cmd+h", ["ocultar", "esconder", "hide"], ["ventana"]),
        new(Windows, "Salir de la app", "Salir", "cmd+q", ["salir", "quit"], ["cerrar"]),
        new(Windows, "Pantalla completa", "Completa", "ctrl+cmd+f", ["fullscreen", "maximizar", "completa"], ["pantalla", "ventana"]),
        new(Windows, "Cambiar de app", "Apps", "cmd+tab", ["alternar", "switcher"], ["cambiar", "siguiente"]),
        new(Windows, "Siguiente ventana de la misma app", "Ventana +", "cmd+`", [], ["siguiente", "cambiar", "otra", "ventana"]),
        new(Windows, "Ver todas las ventanas", "Ventanas", "ctrl+up", ["ventanas", "mission"], ["todas", "ver", "control"]) { Priority = 1 },
        new(Windows, "Ver las ventanas de la app", "De la app", "ctrl+down", ["ventanas", "expose"], ["ver"]),
        new(Windows, "Escritorio de la izquierda", "Escritorio -", "ctrl+left", ["escritorios", "spaces"], ["izquierda", "anterior", "escritorio"]) { Gesture = Left },
        new(Windows, "Escritorio de la derecha", "Escritorio +", "ctrl+right", ["escritorios", "spaces"], ["derecha", "siguiente", "escritorio"]) { Gesture = Right },

        new(Finder, "Nueva carpeta", "Carpeta", "shift+cmd+n", [], ["nueva", "carpeta", "finder"]),
        new(Finder, "Ir a una carpeta", "Ir a…", "shift+cmd+g", [], ["ir", "carpeta", "ruta", "finder"]),
        new(Finder, "Mover a la papelera", "Papelera", "cmd+delete", ["papelera", "trash"], ["borrar", "eliminar", "finder"]),
        new(Finder, "Obtener información", "Info", "cmd+i", ["informacion", "info"], ["obtener", "finder"]),
        new(Finder, "Duplicar", "Duplicar", "cmd+d", ["duplicar", "duplicate"], ["finder"]),
        new(Finder, "Mostrar u ocultar archivos ocultos", "Ocultos", "shift+cmd+.", ["ocultos", "invisibles"], ["archivos", "mostrar", "finder"]),

        new(Capture, "Capturar una parte de la pantalla", "Captura", "shift+cmd+4", ["captura", "capturar", "screenshot", "recorte"], ["pantalla", "imagen", "foto", "parte"]) { Priority = 4 },
        new(Capture, "Capturar toda la pantalla", "Captura", "shift+cmd+3", ["captura", "capturar", "screenshot"], ["pantalla", "toda", "imagen", "foto"]) { Priority = 1 },
        new(Capture, "Opciones de captura y grabación", "Capturar", "shift+cmd+5", ["captura", "grabar", "grabacion"], ["pantalla", "video", "opciones"]) { Priority = 2 },

        new(System, "Buscar en el Mac con Spotlight", "Buscar", "cmd+space", ["spotlight", "buscar"], ["mac"]) { Priority = 2 },
        new(System, "Bloquear la pantalla", "Bloquear", "ctrl+cmd+q", ["bloquear", "lock"], ["pantalla", "mac", "sesion"]),
        new(System, "Forzar la salida de una app", "Forzar", "alt+cmd+esc", ["forzar"], ["salida", "salir", "colgada", "cerrar"]),
        new(System, "Ajustes de la app al frente", "Ajustes", "cmd+,", [], ["ajustes", "preferencias", "configuracion"]),
    ];

    private static readonly string[] ZoomWords =
        ["zoom", "acercar", "alejar", "agrandar", "achicar", "restablecer", "reestablecer", "resetear", "reset", "original", "100"];

    public static readonly IReadOnlyList<KnobCombo> Combos =
    [
        new("Zoom completo", "Zoom", Keys("cmd+-"), Keys("cmd+="), Keys("cmd+0"), "alejar", "acercar", "volver al tamaño real",
            ZoomWords, ["completo", "tamano", "real", "normal"]) { Priority = 4 },
        new("Volumen completo", "Volumen", new AudioVolumeAction { Step = -5 }, new AudioVolumeAction { Step = 5 }, new AudioMuteAction { Mode = "toggle" },
            "bajar el volumen", "subirlo", "silenciar o activar el sonido",
            ["volumen", "volume"], ["sonido", "audio", "silenciar", "silencio", "mute", "subir", "bajar", "completo"]) { Priority = 3 },
        new("Música completa", "Música", new MediaAction { Command = "previous" }, new MediaAction { Command = "next" }, new MediaAction { Command = "playpause" },
            "ir a la canción anterior", "pasar a la siguiente", "reproducir o pausar",
            ["musica", "cancion", "tema"], ["play", "pausa", "reproducir", "siguiente", "anterior", "spotify", "completa"]) { Priority = 2 },
        new("Pestañas del navegador", "Pestañas", Keys("ctrl+shift+tab"), Keys("ctrl+tab"), Keys("cmd+t"),
            "ir a la pestaña anterior", "pasar a la siguiente", "abrir una nueva",
            ["pestana", "pestanas", "tab", "tabs"], ["navegador", "nueva", "siguiente", "anterior"]) { Priority = 1 },
    ];

    private static HotkeyAction Keys(string keys) => new() { Keys = keys };
}
