namespace ReN4.Web.Editing;

/// <summary>One thing a person may want on a key, however they call it.</summary>
/// <param name="Title">Name in Spanish, as the results of this idea are headed.</param>
/// <param name="Symbol">A drawing next to the title, for ideas whose names are easy to confuse.</param>
/// <param name="Words">Words and phrases, in Spanish or English, that ask for it.</param>
/// <param name="Names">Names Iconify knows it by. The first one is what the editor says it understood.</param>
/// <param name="Related">Ids of close ideas, closest first.</param>
public sealed record IconIdea(
    string Id, string Title, string? Symbol, IReadOnlyList<string> Words, IReadOnlyList<string> Names, IReadOnlyList<string> Related);

/// <summary>
/// Spanish and English words to the names of the icon sets, for a board of keys. Written by hand for reN4: nothing in it
/// comes from another dictionary.
/// </summary>
public static class IconDictionary
{
    private static IconIdea I(string id, string title, string words, string names, string related = "", string? symbol = null) =>
        new(id, title, symbol,
            words.Split('|', StringSplitOptions.RemoveEmptyEntries),
            names.Split(' ', StringSplitOptions.RemoveEmptyEntries),
            related.Split(' ', StringSplitOptions.RemoveEmptyEntries));

    /// <summary>The order matters: with a typo that fits two words, the one listed first wins.</summary>
    public static IReadOnlyList<IconIdea> Ideas { get; } =
    [
        // Playback and audio
        I("play", "Reproducir", "reproducir|reproduccion|play|iniciar video|darle play", "play play-arrow player-play", "pause play-pause stop", "▶"),
        I("pause", "Pausa", "pausa|pausar|pause", "pause player-pause pause-circle", "play play-pause stop", "⏸"),
        I("play-pause", "Reproducir o pausar", "reproducir o pausar|play pausa|reproducir pausa|play pause|alternar reproduccion", "play-pause play-pause-outline player-play", "play pause", "⏯"),
        I("stop", "Detener", "detener|parar|stop|frenar", "stop player-stop stop-circle", "pause play record", "⏹"),
        I("record", "Grabar", "grabar|grabacion|record|rec|grabando", "record fiber-manual-record player-record", "stop mic camera-video", "⏺"),
        I("fast-forward", "Adelantar", "adelantar|avanzar|avance rapido|fast forward|fastforward|adelanto|avance|rapido adelante|acelerar", "fast-forward player-track-next", "skip-next double-right forward-10", "▸▸"),
        I("skip-next", "Siguiente", "siguiente|next|proximo|proxima|proxima cancion|siguiente cancion|siguiente pista|pista siguiente|cancion siguiente|saltar adelante|skip|skip next|next track", "skip-next skip-forward player-skip-forward", "fast-forward double-right", "▸|"),
        I("rewind", "Retroceder", "retroceder|rebobinar|rewind|atrasar|retroceso rapido", "rewind fast-rewind player-track-prev", "skip-previous double-left replay-10", "◂◂"),
        I("skip-previous", "Anterior", "anterior|previous|prev|previo|cancion anterior|pista anterior|skip previous|skip back|previous track", "skip-previous skip-back player-skip-back", "rewind double-left", "|◂"),
        I("forward-10", "Saltar 10 segundos", "saltar 10 segundos|adelantar 10 segundos|adelantar 10|forward 10", "forward-10 fast-forward-10 rewind-forward-10", "fast-forward replay-10"),
        I("replay-10", "Volver 10 segundos", "volver 10 segundos|retroceder 10 segundos|retroceder 10|replay 10", "replay-10 rewind-10 rewind-backward-10", "rewind forward-10"),
        I("replay", "Repetir", "repetir|repeticion|repeat|bucle|loop|en bucle", "repeat loop player-repeat", "shuffle reload"),
        I("shuffle", "Aleatorio", "aleatorio|mezclar|mezcla|shuffle|al azar|random", "shuffle arrows-shuffle", "replay dice"),
        I("eject", "Expulsar", "expulsar|eject|sacar disco", "eject player-eject", "usb disk", "⏏"),
        I("volume", "Volumen", "volumen|sonido|volume|sound|audio", "volume volume-up volume-high", "volume-up volume-down mute"),
        I("volume-up", "Subir volumen", "subir volumen|subir el sonido|mas volumen|volumen arriba|aumentar volumen|volume up|louder", "volume-up volume-plus volume-high", "volume-down mute"),
        I("volume-down", "Bajar volumen", "bajar volumen|bajar sonido|menos volumen|volumen abajo|reducir volumen|volume down|quieter", "volume-down volume-minus volume-low", "volume-up mute"),
        I("mute", "Silenciar", "silencio|silenciar|mute|mutear|enmudecer|sin sonido|silenciar volumen|callar", "mute volume-off volume-mute", "volume mic-off"),
        I("music", "Música", "musica|music|cancion|canciones|song|tema musical|nota musical", "music music-note", "playlist headphones"),
        I("playlist", "Lista de reproducción", "lista de reproduccion|playlist|lista de canciones|cola de reproduccion|queue", "playlist queue-music playlist-play", "music shuffle"),
        I("headphones", "Auriculares", "auriculares|audifonos|cascos|headphones|headset|vincha", "headphones headset", "speaker mic"),
        I("speaker", "Parlante", "altavoz|parlante|parlantes|bocina|speaker|speakers|salida de audio", "speaker speakers volume-up", "headphones volume"),
        I("equalizer", "Ecualizador", "ecualizador|equalizer|mezclador|mixer|faders", "equalizer tune adjustments", "volume soundwave"),
        I("soundwave", "Onda de sonido", "onda|onda de sonido|soundwave|waveform|forma de onda|voz", "waveform graphic-eq audio-waveform", "mic equalizer"),
        I("radio", "Radio", "radio|emisora|fm", "radio broadcast", "podcast music"),
        I("podcast", "Pódcast", "podcast|podcasts|emision de audio", "podcast podcasts microphone-settings", "mic radio"),

        // Microphone and camera
        I("mic", "Micrófono", "microfono|micro|microphone|mic", "microphone mic", "mic-off headphones"),
        I("mic-off", "Micrófono apagado", "silenciar microfono|apagar microfono|microfono apagado|mutear microfono|sin microfono|microfono silenciado|mic off|mute mic|mute microphone|microphone off", "microphone-off mic-off", "mic mute"),
        I("camera", "Cámara", "camara|camera|camara de fotos", "camera photo-camera", "camera-video screenshot photo"),
        I("camera-off", "Cámara apagada", "apagar camara|camara apagada|sin camara|camera off|desactivar camara", "camera-off videocam-off video-off", "camera-video camera"),
        I("camera-video", "Video", "video|videocamara|filmar|webcam|camara web|video camara|camara de video", "video videocam webcam", "camera-off record"),
        I("photo", "Foto", "foto|fotos|imagen|imagenes|photo|picture|galeria|gallery|image", "photo image picture", "camera folder"),
        I("movie", "Película", "pelicula|peliculas|cine|movie|film|claqueta", "movie film clapperboard", "camera-video tv play"),
        I("live", "En vivo", "en vivo|en directo|directo|live|transmitir|transmision|stream|streaming", "live broadcast live-tv", "record camera-video"),
        I("scene", "Escena", "escena|escenas|scene|capas|layers", "layers scene stack", "live camera-video"),
        I("flash", "Flash", "flash|destello|relampago de camara", "flash flash-on bolt", "camera light-bulb"),

        // Screen and brightness
        I("brightness", "Brillo", "brillo|brightness|luminosidad", "brightness brightness-medium sun", "brightness-up brightness-down monitor"),
        I("brightness-up", "Subir brillo", "subir brillo|mas brillo|aumentar brillo|brightness up", "brightness-up brightness-high sun-high", "brightness-down brightness"),
        I("brightness-down", "Bajar brillo", "bajar brillo|menos brillo|reducir brillo|atenuar|brightness down|dim", "brightness-down brightness-low sun-low", "brightness-up brightness"),
        I("monitor", "Pantalla", "pantalla|monitor|screen|display", "monitor desktop device-desktop", "laptop tv second-screen"),
        I("second-screen", "Segunda pantalla", "segunda pantalla|dos pantallas|dos monitores|duplicar pantalla|extender pantalla|multipantalla", "monitor-multiple devices screen-share", "monitor cast"),
        I("screen-share", "Compartir pantalla", "compartir pantalla|compartir mi pantalla|screen share|share screen|presentar pantalla", "screen-share screen-share-outline device-desktop-share", "cast monitor presentation"),
        I("screenshot", "Captura de pantalla", "captura|captura de pantalla|screenshot|screen shot|recortar pantalla|capturar pantalla|foto de pantalla", "screenshot screenshot-monitor capture", "crop camera record"),
        I("fullscreen", "Pantalla completa", "pantalla completa|fullscreen|full screen|maximizar pantalla|ver en grande", "fullscreen maximize arrows-maximize", "fullscreen-exit window-maximize"),
        I("fullscreen-exit", "Salir de pantalla completa", "salir de pantalla completa|exit fullscreen|salir pantalla completa", "fullscreen-exit minimize arrows-minimize", "fullscreen window-minimize"),
        I("cast", "Transmitir a pantalla", "enviar a pantalla|proyectar|cast|airplay|chromecast|duplicar en tv", "cast airplay cast-connected", "screen-share tv projector"),
        I("presentation", "Presentación", "presentacion|presentar|diapositivas|diapositiva|slides|slideshow|presentation", "presentation slideshow", "screen-share projector"),
        I("projector", "Proyector", "proyector|projector", "projector videobeam", "presentation cast"),
        I("zoom-in", "Acercar", "acercar|zoom|zoom in|ampliar|aumentar zoom|agrandar", "zoom-in magnify-plus", "zoom-out search fullscreen"),
        I("zoom-out", "Alejar", "alejar|zoom out|reducir zoom|achicar|disminuir zoom", "zoom-out magnify-minus", "zoom-in search"),
        I("night-mode", "Modo noche", "modo noche|modo nocturno|modo oscuro|dark mode|night mode|tema oscuro|luz nocturna", "moon dark-mode night", "light-mode brightness"),
        I("light-mode", "Modo claro", "modo claro|modo dia|light mode|tema claro", "light-mode sun brightness-auto", "night-mode brightness"),
        I("theme", "Apariencia", "tema|temas|apariencia|colores|color|paleta|palette|pintar", "palette color color-swatch", "night-mode brush"),
        I("eye", "Ver", "ver|mostrar|visible|vista|ojo|eye|view|show", "eye visibility", "eye-off search"),
        I("eye-off", "Ocultar", "ocultar|esconder|invisible|hide|ojo cerrado", "eye-off visibility-off", "eye window-minimize"),

        // Windows and system
        I("window", "Ventana", "ventana|ventanas|window|windows", "window app-window web-asset", "window-maximize window-minimize tabs"),
        I("window-minimize", "Minimizar", "minimizar|minimize|minimizar ventana", "window-minimize minimize", "window-maximize window-close"),
        I("window-maximize", "Maximizar", "maximizar|maximize|maximizar ventana|agrandar ventana", "window-maximize maximize", "window-minimize fullscreen"),
        I("window-close", "Cerrar", "cerrar|close|cerrar ventana|cruz|equis|salir de la app|quit", "close window-close x", "power trash"),
        I("split", "Dividir ventana", "dividir pantalla|dividir ventana|split|mitad de pantalla|columnas|lado a lado", "layout-columns split-screen columns", "grid window"),
        I("grid", "Cuadrícula", "cuadricula|grilla|grid|mosaico|tiles", "grid grid-view layout-grid", "apps split"),
        I("apps", "Aplicaciones", "aplicaciones|apps|app|aplicacion|programas|launchpad|lanzador", "apps grid-view layout-dashboard", "grid window"),
        I("desktop", "Escritorio", "escritorio|desktop|ir al escritorio|mostrar escritorio", "desktop computer device-desktop", "window-minimize monitor"),
        I("laptop", "Portátil", "portatil|laptop|notebook|macbook|computadora|ordenador|compu|pc|computer", "laptop device-laptop computer", "monitor keyboard"),
        I("keyboard", "Teclado", "teclado|keyboard|teclas", "keyboard keyboard-outline", "mouse shortcut"),
        I("mouse", "Mouse", "mouse|raton|puntero|cursor|pointer", "mouse cursor pointer", "keyboard touch"),
        I("touch", "Tocar", "tocar|touch|dedo|clic|click|hacer clic", "touch-app hand-click cursor-default-click", "mouse"),
        I("shortcut", "Atajo", "atajo|atajos|shortcut|hotkey|comando|command|tecla rapida", "command keyboard-command shortcut", "keyboard bolt"),
        I("settings", "Ajustes", "ajustes|configuracion|configurar|settings|preferencias|opciones|preferences|engranaje|gear", "settings cog gear", "tune tools"),
        I("tune", "Controles", "controles|control|deslizadores|sliders|perillas|tune|adjust", "tune sliders adjustments", "settings equalizer"),
        I("tools", "Herramientas", "herramientas|herramienta|tools|llave inglesa|reparar|wrench", "tools wrench build", "settings bug"),
        I("power", "Apagar", "apagar|encender|power|on off|encendido|apagado|shutdown|shut down|prender", "power power-settings-new", "restart sleep lock"),
        I("restart", "Reiniciar", "reiniciar|restart|reboot|reinicio", "restart restart-alt rotate-clockwise", "power reload"),
        I("sleep", "Suspender", "suspender|dormir|reposo|sleep|hibernar|suspension", "sleep zzz bedtime", "power night-mode lock"),
        I("lock", "Bloquear", "bloquear|candado|lock|bloqueo|bloquear pantalla|trabar|seguro", "lock lock-closed", "unlock key shield"),
        I("unlock", "Desbloquear", "desbloquear|unlock|candado abierto|destrabar", "lock-open unlock", "lock key"),
        I("key", "Llave", "llave|clave|key|contrasena|password|credenciales", "key key-round password", "lock shield user"),
        I("shield", "Seguridad", "seguridad|proteccion|escudo|shield|security|antivirus|privacidad", "shield shield-check security", "lock vpn"),
        I("vpn", "VPN", "vpn|red privada", "vpn vpn-key shield-lock", "shield network"),
        I("user", "Usuario", "usuario|persona|perfil|cuenta|user|account|person|profile", "user person account-circle", "users login"),
        I("users", "Grupo", "grupo|equipo|gente|usuarios|personas|group|team|people|users", "users group people", "user chat"),
        I("login", "Iniciar sesión", "iniciar sesion|entrar|login|log in|sign in|ingresar", "login log-in", "logout user"),
        I("logout", "Cerrar sesión", "cerrar sesion|salir|logout|log out|sign out", "logout log-out", "login power"),
        I("wifi", "Wifi", "wifi|wi fi|red inalambrica|internet|conexion|wireless", "wifi wifi-off network", "bluetooth network"),
        I("bluetooth", "Bluetooth", "bluetooth|bt", "bluetooth bluetooth-connected", "wifi headphones"),
        I("network", "Red", "red|network|ethernet|lan", "network lan sitemap", "wifi server"),
        I("battery", "Batería", "bateria|battery|pila|carga de bateria|cargar bateria", "battery battery-charging battery-full", "plug power"),
        I("plug", "Enchufe", "enchufe|enchufar|plug|corriente|cable|adaptador", "plug power-plug outlet", "battery bolt"),
        I("usb", "USB", "usb|pendrive|memoria externa|dispositivo externo", "usb usb-drive", "disk eject"),
        I("disk", "Disco", "disco|disco duro|almacenamiento|drive|storage|hard disk|ssd", "hard-drive device-floppy database", "usb database"),
        I("cpu", "Procesador", "procesador|cpu|chip|memoria|ram|rendimiento|performance", "cpu memory chip", "activity gauge"),
        I("activity", "Monitor de actividad", "monitor de actividad|actividad|activity|uso del sistema|recursos|pulso", "activity monitoring pulse", "cpu chart"),
        I("printer", "Imprimir", "imprimir|impresora|print|printer|impresion", "printer print", "scanner file"),
        I("scanner", "Escanear", "escanear|escaner|scan|scanner|codigo qr|qr", "scan scanner qrcode", "printer camera"),
        I("bell", "Notificaciones", "notificaciones|notificacion|campana|alerta|aviso|bell|notification|alert", "bell notifications", "bell-off dnd alarm"),
        I("bell-off", "Sin notificaciones", "silenciar notificaciones|sin notificaciones|notificaciones apagadas|bell off", "bell-off notifications-off", "bell dnd"),
        I("dnd", "No molestar", "no molestar|do not disturb|dnd|concentracion|modo concentracion|focus", "do-not-disturb moon bell-off", "bell-off night-mode"),
        I("bolt", "Rayo", "rayo|bolt|energia|lightning|accion rapida|automatizar|automatizacion", "bolt flash zap", "plug flash shortcut"),

        // Files
        I("folder", "Carpeta", "carpeta|carpetas|folder|directorio", "folder folder-open", "file folder-new archive"),
        I("folder-new", "Carpeta nueva", "nueva carpeta|crear carpeta|carpeta nueva|new folder", "folder-plus create-new-folder folder-add", "folder file-new"),
        I("file", "Archivo", "archivo|archivos|documento|documentos|file|files|document|fichero", "file file-text description", "folder file-new pdf"),
        I("file-new", "Nuevo archivo", "nuevo archivo|nuevo documento|crear archivo|new file", "file-plus note-add file-add", "file folder-new add"),
        I("pdf", "PDF", "pdf", "file-pdf file-type-pdf picture-as-pdf", "file printer"),
        I("save", "Guardar", "guardar|save|grabar archivo|disquete", "save content-save device-floppy", "download file"),
        I("copy", "Copiar", "copiar|copy|duplicar|duplicate", "copy content-copy clipboard-copy", "paste cut"),
        I("paste", "Pegar", "pegar|paste|portapapeles|clipboard", "paste content-paste clipboard", "copy cut"),
        I("cut", "Cortar", "cortar|cut|tijeras|tijera|scissors|recortar", "cut content-cut scissors", "copy paste crop"),
        I("crop", "Recorte", "recorte|crop|encuadrar", "crop crop-free", "cut screenshot"),
        I("undo", "Deshacer", "deshacer|undo|ctrl z|revertir", "undo arrow-back-up arrow-undo", "redo history"),
        I("redo", "Rehacer", "rehacer|redo", "redo arrow-forward-up arrow-redo", "undo reload"),
        I("trash", "Borrar", "borrar|eliminar|basura|papelera|tacho|trash|delete|remove|quitar", "trash delete trash-can", "window-close archive"),
        I("archive", "Comprimidos", "comprimir|comprimido|zip|archivar|archive|descomprimir", "archive file-zip folder-zip", "folder trash"),
        I("download", "Descargar", "descargar|descarga|descargas|download|downloads|bajar archivo", "download file-download", "upload folder cloud"),
        I("upload", "Subir", "subir|subir archivo|upload|cargar archivo", "upload file-upload", "download cloud"),
        I("cloud", "Nube", "nube|cloud|icloud|en la nube", "cloud cloud-queue", "upload download sync"),
        I("sync", "Sincronizar", "sincronizar|sincronizacion|sync|synchronize", "sync refresh-cw arrows-exchange", "reload cloud"),
        I("attach", "Adjuntar", "adjuntar|adjunto|attach|attachment|clip|paperclip", "paperclip attach-file", "file link"),
        I("edit", "Editar", "editar|edit|lapiz|pencil|escribir|modificar|renombrar|rename", "edit pencil pen", "note brush"),
        I("brush", "Pincel", "pincel|brocha|brush|dibujar|dibujo|draw|paint", "brush paintbrush format-paint", "edit theme"),
        I("note", "Nota", "nota|notas|note|notes|apunte|apuntes|anotar|bloc de notas", "note sticky-note notebook", "edit file"),
        I("list", "Lista", "lista|list|tareas|tarea|pendientes|checklist|todo list|tasks", "list checklist format-list-bulleted", "check note"),
        I("check", "Listo", "listo|hecho|ok|aceptar|confirmar|check|done|tilde|verificado|aprobar", "check check-circle done", "window-close list"),
        I("add", "Agregar", "agregar|anadir|sumar|nuevo|crear|add|new|plus|mas", "plus add add-circle", "minus file-new"),
        I("minus", "Restar", "restar|menos|minus|quitar uno", "minus remove remove-circle", "add trash"),
        I("search", "Buscar", "buscar|busqueda|search|find|lupa|encontrar", "search magnify", "zoom-in filter spotlight"),
        I("spotlight", "Buscador del sistema", "spotlight|raycast|alfred|buscador del sistema", "search-circle manage-search command", "search apps"),
        I("filter", "Filtrar", "filtrar|filtro|filtros|filter|embudo|ordenar|sort", "filter filter-alt funnel", "search list"),
        I("database", "Base de datos", "base de datos|database|bd|sql", "database database-outline storage", "server disk"),
        I("book", "Libro", "libro|libros|book|manual|documentacion|leer|docs", "book book-open menu-book", "bookmark note"),

        // Browser
        I("browser", "Navegador", "navegador|browser|pagina web|sitio web|web|sitio", "world-www web browser", "globe tabs link"),
        I("globe", "Mundo", "mundo|globo|planeta|globe|world|idioma|idiomas|language|traducir|translate", "globe earth language", "browser location"),
        I("link", "Enlace", "enlace|link|vinculo|url|direccion web|hipervinculo", "link link-variant", "external browser"),
        I("external", "Abrir fuera", "abrir en otra ventana|abrir fuera|external link|open external|abrir enlace", "external-link open-in-new", "link browser"),
        I("tabs", "Pestañas", "pestana|pestanas|tab|tabs|solapa|solapas", "tab tabs tab-group", "tab-new window"),
        I("tab-new", "Pestaña nueva", "nueva pestana|pestana nueva|abrir pestana|new tab", "tab-plus new-tab add-to-queue", "tabs add"),
        I("tab-close", "Cerrar pestaña", "cerrar pestana|close tab", "tab-remove tab-minus tab-x", "tabs window-close"),
        I("reload", "Recargar", "recargar|actualizar|refrescar|reload|refresh|volver a cargar", "refresh reload rotate-clockwise", "sync restart"),
        I("nav-back", "Volver", "volver|atras|back|regresar|volver atras|go back", "arrow-back arrow-left arrow-narrow-left", "nav-forward home"),
        I("nav-forward", "Adelante", "adelante|forward|ir adelante|go forward", "arrow-forward arrow-right arrow-narrow-right", "nav-back fast-forward"),
        I("bookmark", "Marcador", "marcador|marcadores|bookmark|bookmarks|guardar pagina|senalador", "bookmark bookmarks", "star heart"),
        I("star", "Favorito", "favorito|favoritos|estrella|star|destacado|favorite", "star star-rate", "heart bookmark"),
        I("heart", "Me gusta", "me gusta|corazon|heart|like|love|amor", "heart favorite", "star thumb-up"),
        I("thumb-up", "Pulgar arriba", "pulgar arriba|thumbs up|pulgar|bien|aprobado", "thumb-up thumbs-up", "thumb-down heart"),
        I("thumb-down", "Pulgar abajo", "pulgar abajo|thumbs down|no me gusta|dislike|mal", "thumb-down thumbs-down", "thumb-up window-close"),
        I("history", "Historial", "historial|history|recientes|reciente", "history clock-history", "undo clock"),
        I("page", "Página", "pagina|paginas|page|pages|hoja|hojas", "page file page-layout-body", "page-next page-previous"),
        I("page-next", "Página siguiente", "siguiente pagina|pasar pagina|next page", "chevron-right navigate-next arrow-right", "page-previous page"),
        I("page-previous", "Página anterior", "anterior pagina|previous page|pagina previa", "chevron-left navigate-before arrow-left", "page-next page"),

        // Communication
        I("mail", "Correo", "correo|mail|email|e mail|correo electronico|carta|sobre", "mail email envelope", "inbox send"),
        I("inbox", "Bandeja de entrada", "bandeja|bandeja de entrada|inbox|recibidos", "inbox mail-open", "mail archive"),
        I("send", "Enviar", "enviar|mandar|send|avion de papel", "send send-horizontal paper-plane", "mail reply"),
        I("reply", "Responder", "responder|reply|contestar|respuesta", "reply arrow-back-up corner-up-left", "send forward-mail"),
        I("forward-mail", "Reenviar", "reenviar|reenvio|forward mail|compartir mensaje", "forward corner-up-right mail-forward", "reply send"),
        I("share", "Compartir", "compartir|share", "share share-2 ios-share", "send link"),
        I("chat", "Chat", "chat|mensaje|mensajes|message|messages|conversacion|comentario|comentarios|comment", "chat message message-circle", "mail emoji users"),
        I("phone", "Teléfono", "telefono|phone|llamar|llamada|call|celular|movil|smartphone", "phone call device-mobile", "phone-off contacts"),
        I("phone-off", "Colgar", "colgar|cortar llamada|terminar llamada|hang up|end call|finalizar llamada|salir de la reunion", "phone-off call-end phone-hangup", "phone mic-off"),
        I("meeting", "Reunión", "reunion|reuniones|meeting|videollamada|video llamada|conferencia", "video-call meeting-room users-group", "camera-video mic phone-off"),
        I("hand", "Levantar la mano", "levantar la mano|levantar mano|raise hand|mano|hand|pedir la palabra", "hand-raised front-hand hand", "meeting chat"),
        I("emoji", "Emoji", "emoji|emojis|carita|cara|sonrisa|smile|emoticon|reaccion|reacciones", "mood-smile emoji-emotions smile", "chat heart"),
        I("contacts", "Contactos", "contactos|contacto|agenda de contactos|contacts|libreta de direcciones", "address-book contacts", "user phone"),
        I("calendar", "Calendario", "calendario|calendar|agenda|fecha|evento|eventos|date", "calendar calendar-today event", "clock bell"),
        I("clock", "Reloj", "reloj|hora|horario|clock|time", "clock schedule access-time", "timer alarm stopwatch"),
        I("timer", "Temporizador", "temporizador|cuenta regresiva|timer|reloj de arena|hourglass|pomodoro", "timer hourglass timer-sand", "stopwatch alarm clock"),
        I("stopwatch", "Cronómetro", "cronometro|stopwatch|chronometer", "stopwatch timer-outline av-timer", "timer clock"),
        I("alarm", "Alarma", "alarma|despertador|alarm|alarm clock", "alarm alarm-on clock-alarm", "bell clock"),
        I("megaphone", "Anuncio", "megafono|anuncio|anunciar|megaphone|announcement", "megaphone campaign speakerphone", "bell speaker"),
        I("rss", "Noticias", "noticias|news|rss|diario|periodico", "rss newspaper news", "book globe"),

        // Arrows
        I("arrow-up", "Flecha arriba", "arriba|flecha arriba|up|arrow up|subida", "arrow-up arrow-upward", "arrow-down chevron-up", "↑"),
        I("arrow-down", "Flecha abajo", "abajo|flecha abajo|down|arrow down|bajada", "arrow-down arrow-downward", "arrow-up chevron-down", "↓"),
        I("arrow-left", "Flecha izquierda", "izquierda|flecha izquierda|left|arrow left|flecha a la izquierda", "arrow-left arrow-back", "arrow-right chevron-left", "←"),
        I("arrow-right", "Flecha derecha", "derecha|flecha derecha|right|arrow right|flecha a la derecha|flecha|arrow", "arrow-right arrow-forward", "arrow-left chevron-right", "→"),
        I("chevron-up", "Punta arriba", "chevron arriba|chevron up|punta arriba|angulo arriba", "chevron-up keyboard-arrow-up caret-up", "arrow-up chevron-down", "⌃"),
        I("chevron-down", "Punta abajo", "chevron abajo|chevron down|punta abajo", "chevron-down keyboard-arrow-down caret-down", "arrow-down chevron-up", "⌄"),
        I("chevron-left", "Punta izquierda", "chevron izquierda|chevron left|punta izquierda", "chevron-left keyboard-arrow-left caret-left", "arrow-left chevron-right", "‹"),
        I("chevron-right", "Punta derecha", "chevron|chevron derecha|chevron right|punta derecha", "chevron-right keyboard-arrow-right caret-right", "arrow-right chevron-left", "›"),
        I("double-right", "Flechas dobles", "flechas dobles|doble flecha|double arrow|doble chevron|flecha doble", "chevrons-right keyboard-double-arrow-right chevron-double-right", "fast-forward double-left", "»"),
        I("double-left", "Flechas dobles atrás", "flechas dobles atras|doble flecha atras|double arrow left|flechas dobles izquierda", "chevrons-left keyboard-double-arrow-left chevron-double-left", "rewind double-right", "«"),
        I("swap", "Intercambiar", "intercambiar|alternar|cambiar|swap|toggle|switch|conmutar", "switch-horizontal swap-horiz arrows-exchange", "sync shuffle"),
        I("move", "Mover", "mover|move|desplazar|arrastrar|drag|cruz de flechas", "arrows-move open-with move", "swap fullscreen"),
        I("rotate", "Girar", "girar|rotar|rotate|giro|vuelta", "rotate rotate-clockwise rotate-right", "reload restart"),

        // Home
        I("home", "Casa", "casa|inicio|home|hogar|house|pagina de inicio|principal", "home house", "door light-bulb nav-back"),
        I("light-bulb", "Luz", "luz|luces|lampara|foco|bombilla|light|lights|lamp|bulb|lightbulb|iluminacion", "lightbulb bulb lamp", "brightness plug home"),
        I("door", "Puerta", "puerta|door|timbre|portero", "door door-open doorbell", "home lock"),
        I("fan", "Ventilador", "ventilador|fan|aire|ventilacion", "fan propeller mode-fan", "thermometer snow"),
        I("thermometer", "Temperatura", "temperatura|termometro|temperature|thermometer|calefaccion|termostato|thermostat|grados", "thermometer temperature device-thermostat", "fire snow fan"),
        I("coffee", "Café", "cafe|coffee|cafetera|te|taza|mate|descanso|break|pausa para cafe", "coffee mug local-cafe", "food sleep"),
        I("food", "Comida", "comida|comer|almuerzo|cena|food|lunch|restaurante|cocina|kitchen", "tools-kitchen restaurant food", "coffee timer"),
        I("tv", "Televisor", "televisor|television|tele|tv", "tv television device-tv", "cast remote monitor"),
        I("remote", "Control remoto", "control remoto|remote|mando a distancia", "remote remote-tv device-remote", "tv power"),
        I("bed", "Dormitorio", "cama|dormitorio|habitacion|bed|bedroom", "bed bed-double hotel", "sleep home"),
        I("car", "Auto", "auto|coche|carro|car|vehiculo", "car directions-car", "location"),
        I("location", "Ubicación", "ubicacion|mapa|lugar|location|map|gps|direccion|pin", "map-pin location-on map", "globe car"),
        I("cart", "Compras", "compras|carrito|tienda|shop|shopping|cart|store", "shopping-cart cart", "money gift"),
        I("money", "Dinero", "dinero|plata|money|pago|pagar|banco|finanzas|dolar", "cash currency-dollar wallet", "cart chart"),
        I("gift", "Regalo", "regalo|gift|present|cumpleanos|fiesta|party", "gift card-giftcard", "star cart"),

        // Weather
        I("weather", "Clima", "clima|tiempo|weather|pronostico|meteorologia", "partly-cloudy-day weather-partly-cloudy cloud-sun", "sun rain cloud"),
        I("sun", "Sol", "sol|sun|soleado|dia|despejado", "sun sunny", "moon weather brightness"),
        I("moon", "Luna", "luna|moon|noche|night", "moon crescent bedtime", "sun night-mode"),
        I("rain", "Lluvia", "lluvia|llueve|lloviendo|rain|paraguas|umbrella", "cloud-rain rainy umbrella", "weather storm"),
        I("storm", "Tormenta", "tormenta|storm|trueno|relampago|thunder", "cloud-storm thunderstorm cloud-lightning", "rain bolt"),
        I("snow", "Nieve", "nieve|snow|frio|copo|snowflake|invierno|aire acondicionado", "snowflake ac-unit weather-snowy", "thermometer fan"),
        I("wind", "Viento", "viento|wind|ventoso", "wind air weather-windy", "fan weather"),
        I("fire", "Fuego", "fuego|fire|llama|flame|caliente|hot|incendio", "flame fire local-fire-department", "thermometer bolt"),
        I("water", "Agua", "agua|water|gota|drop|humedad|riego", "droplet water-drop drop", "rain coffee"),
        I("leaf", "Naturaleza", "naturaleza|planta|plantas|hoja verde|leaf|eco|jardin|arbol|tree", "leaf plant tree", "water sun"),

        // Development
        I("terminal", "Terminal", "terminal|consola|console|shell|linea de comandos|command line|prompt|bash", "terminal console-line prompt", "code server"),
        I("code", "Código", "codigo|code|programar|programacion|coding|script|editor de codigo|developer|desarrollo", "code code-braces code-slash", "terminal bug git-branch"),
        I("bug", "Depurar", "bug|bugs|error|errores|depurar|depuracion|debug|debugger|insecto", "bug bug-report", "code warning tools"),
        I("git-branch", "Rama", "rama|branch|git|git branch|ramas", "git-branch source-branch", "git-commit git-merge git-pull"),
        I("git-commit", "Commit", "commit|confirmacion de cambios|git commit", "git-commit source-commit commit", "git-branch git-push check"),
        I("git-merge", "Fusionar", "fusionar|merge|git merge|combinar|unir", "git-merge source-merge merge", "git-branch git-pull"),
        I("git-pull", "Pull request", "pull request|git pull|pr|solicitud de cambios", "git-pull-request source-pull", "git-merge git-branch"),
        I("git-push", "Enviar cambios", "push|git push|publicar cambios", "git-push repo-push upload", "git-commit upload"),
        I("build", "Compilar", "compilar|build|construir|compilacion|martillo|hammer", "hammer build construction", "run-tests deploy tools"),
        I("run-tests", "Pruebas", "pruebas|tests|test|testing|probar|laboratorio|experimento|matraz", "flask test-tube science", "bug check build"),
        I("deploy", "Desplegar", "desplegar|deploy|despliegue|lanzar|lanzamiento|publicar|release|cohete|rocket", "rocket rocket-launch", "cloud upload server"),
        I("server", "Servidor", "servidor|server|servidores|backend|hosting", "server dns server-network", "database cloud"),
        I("api", "API", "api|endpoint|integracion|webhook", "api webhook plug-connected", "code server link"),
        I("warning", "Advertencia", "advertencia|warning|peligro|cuidado|atencion|precaucion", "alert-triangle warning triangle-alert", "bug info"),
        I("info", "Información", "informacion|info|acerca de|about|detalles", "info info-circle information", "help warning"),
        I("help", "Ayuda", "ayuda|help|pregunta|duda|soporte|support|interrogacion", "help help-circle question-mark", "info chat"),
        I("chart", "Gráfico", "grafico|graficos|estadisticas|chart|charts|graph|analytics|metricas|reporte|report", "chart-bar bar-chart chart-line", "activity money"),
        I("gauge", "Velocímetro", "velocimetro|medidor|gauge|dashboard|velocidad|speed|panel de control", "gauge speedometer speed", "activity chart"),
        I("robot", "Robot", "robot|bot|ia|inteligencia artificial|ai|asistente|assistant|claude|chatgpt", "robot smart-toy sparkles", "magic chat cpu"),
        I("magic", "Magia", "magia|magic|varita|wand|sparkles|brillitos|automatico", "wand sparkles auto-awesome", "robot bolt star"),

        // Games
        I("gamepad", "Juegos", "juego|juegos|game|games|jugar|gaming|gamepad|control de juego|joystick|mando|consola de juegos", "device-gamepad gamepad sports-esports", "dice trophy target"),
        I("dice", "Dado", "dado|dados|dice|die|azar", "dice casino dice-5", "gamepad shuffle"),
        I("trophy", "Trofeo", "trofeo|copa|trophy|ganar|premio|campeon|logro", "trophy emoji-events", "medal star gamepad"),
        I("medal", "Medalla", "medalla|medal|insignia|badge", "medal award military-tech", "trophy star"),
        I("target", "Objetivo", "objetivo|diana|target|apuntar|mira|goal|crosshair", "target crosshair my-location", "gamepad trophy"),
        I("sword", "Espada", "espada|espadas|sword|combate|pelea|atacar|ataque", "sword swords sword-cross", "shield gamepad"),
        I("map-flag", "Bandera", "bandera|flag|meta|marcar", "flag flag-2 outlined-flag", "location target"),
        I("skull", "Calavera", "calavera|skull|muerte|peligro de muerte", "skull skull-crossbones", "warning sword"),
        I("puzzle", "Extensiones", "rompecabezas|puzzle|extension|extensiones|plugin|plugins|complemento|complementos", "puzzle extension puzzle-2", "tools apps"),
        I("ring", "Anillo", "anillo|aro|ring|circulo|circle|redondel", "ring circle circle-outline", "loading dot"),
        I("loading", "Cargando", "cargando|carga|loading|espera|esperar|spinner|progreso", "loading loader spinner", "ring reload timer"),
        I("dot", "Punto", "punto|dot|puntito|bolita", "point circle-small fiber-manual-record", "ring record"),
        I("square", "Cuadrado", "cuadrado|square|cuadro|caja|box", "square crop-square square-rounded", "ring grid"),
        I("menu", "Menú", "menu|hamburguesa|hamburger|mas opciones|tres puntos|more", "menu menu-2 dots-vertical", "list settings"),
    ];

    /// <summary>
    /// Words that are spelled right although no idea needs them: names of apps and everyday words that are one letter away
    /// from one of the dictionary. A known word is never «corrected».
    /// </summary>
    public static IReadOnlyList<string> OtherWords { get; } =
        ("spotify slack discord zoom teams chrome safari firefox brave opera github gitlab figma notion obsidian docker twitch " +
         "youtube whatsapp telegram signal steam xcode vscode finder gmail outlook linear jira trello asana skype meet netflix " +
         "twitter reddit instagram facebook tiktok linkedin openai apple google amazon adobe blender unity godot arduino " +
         "linux android windows ubuntu canva miro loom dropbox onedrive paypal shopify wordpress vercel netlify sentry " +
         "postman iterm warp cursor raycast alfred notes photos preview keynote pages numbers calculator weather maps " +
         "piano horse mouse house later layer lower tower power paint point print sport spark stack stake stick store story " +
         "start stair chair chain china plane plant planet place plate pilot phone photo frame flame flash float floor flower " +
         "light night right fight sight might eight tight board beard bread break brain train trail trial table cable fable " +
         "sable touch torch teach peach beach reach water wafer waves money honey monkey donkey " +
         "perro gato gatos perros pelota pelos palos plato plata plaza playa carta cartas corte corta costa casco cascos caso " +
         "cosas copas ropa sopa boca foca roca toro loro lobo globo libre libra fibra letra metro monte mente menta renta " +
         "venta ventana manta santa canto tanto banco barco marco arco parque porque puerto puerta huerta cuerda cuenta " +
         "cuento cuarto carne verde negro blanco rojo azul amarillo grande chico nuevo viejo gente mundo fondo forma norma " +
         "punta pinta tinta cinta lista pista vista costo gusto justo busto " +
         // Everyday words that would otherwise be taken for their neighbour.
         "precio marca marcas cambio compra correr mirar clase curso cursos junta lunes clear black stone spell spend towel " +
         "pasta caste taste waste pastel soldado collar")
        .Split(' ', StringSplitOptions.RemoveEmptyEntries);
}
