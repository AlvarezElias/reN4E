namespace ReN4.Web.Editing;

public static class IconQuery
{
    // Translate only whole, common queries. Keep app names and arbitrary searches intact.
    public static string Translate(string query) => query.Trim().ToLowerInvariant() switch
    {
        "micrófono" or "microfono" or "micro" => "microphone",
        "silencio" or "silenciar" => "mute",
        "brillo" => "brightness",
        "volumen" or "sonido" => "volume",
        "anillo" or "aro" => "ring",
        "cargando" or "carga" => "loading",
        "pantalla" or "monitor" => "monitor",
        "cámara" or "camara" => "camera",
        "música" or "musica" => "music",
        "auriculares" => "headphones",
        "altavoz" or "parlante" => "speaker",
        "casa" or "inicio" => "home",
        "ajustes" or "configuración" or "configuracion" => "settings",
        "carpeta" => "folder",
        "correo" => "mail",
        "teclado" => "keyboard",
        "reproducir" => "play",
        "pausa" => "pause",
        "siguiente" => "skip-next",
        "anterior" => "skip-previous",
        "apagar" => "power",
        "reloj" => "clock",
        "teléfono" or "telefono" => "phone",
        _ => query.Trim(),
    };
}
