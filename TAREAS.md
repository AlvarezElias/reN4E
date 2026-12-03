# Tablero de tareas

**Solo lo edita el coordinador.** Los agentes leen su tarea aquí e informan al terminar (ver [CLAUDE.md](CLAUDE.md)).

Objetivo de esta etapa: **una app funcional con lo básico de la app oficial**. Teclas con icono y título, páginas y perfiles, acciones habituales (atajos, webs, apps, multiacción, volumen, multimedia y brillo), perillas, franja, GIF e importación de StreamDock, todo configurable desde el navegador.

Estados: `pendiente` · `en curso` · `en revisión` · `integrada` · `bloqueada`

## Resumen

| ID | Tarea | Agente | Depende de | Estado |
|---|---|---|---|---|
| T00 | Fase 0: protocolo verificado, sonda y respaldo | Coordinador (Opus) | — | integrada |
| T01 | `ReN4.Core`: modelo de perfiles, JSON y validación | Sonnet · medium | — | en curso |
| T02 | `ReN4.Storage`: SQLite, usuarios y preferencias | Sonnet · medium | — | integrada |
| T03 | `ReN4.Rendering`: imágenes de teclas y GIF | Sonnet · medium | — | integrada |
| T04 | `ReN4.Platform.MacOS`: acciones del sistema | Sonnet · **high** | — | en curso |
| T05 | `ReN4.Engine`: motor de ejecución | Sonnet · **high** | T01–T04 | pendiente |
| T06 | `ReN4.Host`: API local segura y CLI | Sonnet · medium | T01, T02 | pendiente |
| T07 | Importar y exportar: `.ren4` y StreamDock | Sonnet · medium | T01 | pendiente |
| T08 | `ReN4.Web`: editor Blazor | Sonnet · medium | T01, T06 | pendiente |
| T09 | App de macOS, inicio con sesión y documentación de uso | Sonnet · low | T05, T06, T08 | pendiente |
| T10 | Verificar deslizamiento, suspensión y regreso a StreamDock | Coordinador + usuario | T00 | pendiente |

Olas: **1** = T01–T04 en paralelo · **2** = T05–T07 · **3** = T08–T09.

## Registro

| Fecha | Evento |
|---|---|
| 2026-12-03 | T00 integrada: N4E verificado, 63 cuadros/s y 20 de 20 reconexiones. Paquetes aprobados descargados en la caché. |
| 2026-12-03 | Ola 1 lanzada: T01–T04 en paralelo, cada agente en su propio worktree. |
| 2026-12-03 | T03 integrada (`857f681`): 46 tests. Pendiente del coordinador: verificar a la vista la fuente del sistema en el N4E. |
| 2026-12-03 | T02 integrada (`2afad92`): 49 tests. Nota para T05/T06: llamar `EnsureOwner` antes de `UserContext.Resolve`; en tests, `Ren4Database.ReleaseConnections()` antes de borrar carpetas. |

---

## T01 · `ReN4.Core`: modelo de perfiles, JSON y validación

**Alcance:** `src/ReN4.Core/`, `tests/ReN4.Core.Tests/`, `schemas/profile.v1.json`, `examples/`.
Core se usa también en el navegador (Blazor WebAssembly): **sin APIs del sistema operativo, sin reflexión en runtime** y con System.Text.Json por generación de código.

Entregables:

1. **Modelo** según `docs/plan.md` §4 y §5: `Profile` (`schemaVersion`, `id`, `name`, `activateWhen.apps`, `variables`, `pages`), `Page` (`id`, `name`, `keys` por `"fila,columna"` desde `1,1`, `knobs` `"1"`–`"4"`, `strip`), `KeySpec` (`title`, `icon`, `style`, `onPress`, `onRelease`, `onLongPress`), `KnobSpec` (`onRotateLeft`, `onRotateRight`, `onPress`, `title`, `icon`), `StripSpec` (`zones` `"1"`–`"4"` con `onTap`, más `onSwipeLeft` y `onSwipeRight`).
   - `style`: `background` (color `#RRGGBB` o degradado de dos colores), `titleColor`, `titleSize`, `titlePosition` (`top|middle|bottom`) y `showTitle`.
   - `icon`: `file` (ruta relativa dentro del perfil), `fit` (`contain|cover`) y `maxFps` para GIF.
2. **Acciones** con discriminador `type`: `app.open`, `url.open`, `file.open`, `process.run`, `terminal.run`, `hotkey` (`"cmd+shift+4"`), `text.type`, `media` (`playpause|next|previous`), `audio.volume` (`step`), `audio.mute` (`toggle|on|off`), `device.brightness` (`step` o `value`), `page.goto`, `page.next`, `page.previous`, `profile.switch`, `sequence` (`steps`, `onError: stop|continue`), `delay`, `shortcut.run` (Atajos de Apple) y `applescript`.
   - Un `type` desconocido **no rompe la carga**: se conserva el JSON original como `UnknownAction` y la validación lo marca.
   - `IsSensitive`: `process.run`, `terminal.run`, `hotkey`, `text.type`, `shortcut.run`, `applescript`, `url.open` con esquema distinto de http o https, y toda `sequence` que contenga alguna de ellas.
3. **Validación:** lista de problemas con severidad, ruta JSON Pointer (por ejemplo `/pages/0/keys/1,2/onPress/args`), código y mensaje en español. Debe detectar:
   - coordenadas fuera del panel (2×5 teclas, 4 perillas y 4 zonas; el tamaño viene de un `PanelLayout` con valor por defecto N4);
   - ids duplicados, páginas o perfiles referenciados que no existen;
   - rutas absolutas o con `..`, o archivos inexistentes (la comprobación de existencia la hace el que carga);
   - variables `${nombre}` no definidas, tiempos fuera de rango y `schemaVersion` no soportada.
4. **Carga y guardado** (`ProfileStore`):
   - carga desde una carpeta con `profile.json`, devolviendo perfil, problemas y **revisión** (SHA-256 del archivo);
   - guarda de forma atómica (archivo temporal, flush y rename) y rechaza el guardado si la revisión en disco cambió (conflicto);
   - conserva la **última versión válida**: si el archivo nuevo tiene errores, sigue la anterior y se informa por qué.
   - Para que funcione también en el navegador, el acceso a archivos pasa por una interfaz con implementación en disco.
5. **Variables:** expansión de `${nombre}` y de `~` al inicio de rutas.
6. **Migraciones:** mecanismo por `schemaVersion` (hoy solo la versión 1). Una versión mayor se rechaza sin modificar el archivo.
7. **Esquema:** `schemas/profile.v1.json` (JSON Schema 2020-12) escrito a mano, con descripciones en español. Un test verifica que todos los `type` de acción del código figuren en el esquema y viceversa.
8. **Ejemplos:** `examples/profiles/desarrollo/profile.json` (el del plan) y `examples/profiles/multimedia/profile.json`, sin datos personales. Un test los carga y espera **cero** problemas.

**Aceptación:** compila sin warnings, al menos 30 tests significativos pasan, y redondear JSON → modelo → JSON conserva el contenido, incluidas las acciones desconocidas.

## T02 · `ReN4.Storage`: SQLite, usuarios y preferencias

**Alcance:** `src/ReN4.Storage/`, `tests/ReN4.Storage.Tests/`. Paquete: `Microsoft.Data.Sqlite` (ya referenciado). **Sin Entity Framework y sin depender de `ReN4.Core`**: los perfiles se guardan como texto JSON.

Diseño en [docs/datos-y-usuarios.md](docs/datos-y-usuarios.md).

1. **`DataPaths`:** raíz `~/Library/Application Support/reN4`, o la variable `REN4_HOME` si está definida. Carpetas `users/<id>/profiles`, `backups` y `logs`, creadas con permisos solo para el dueño (`0700`).
2. **Base `ren4.db`:** WAL, claves foráneas y tiempo de espera ante bloqueo. Migraciones en código, ordenadas, transaccionales y registradas en `schema_migrations`. Si la base tiene una versión más nueva que el programa, se informa sin tocarla.
3. **Tablas y repositorios**, según el documento:
   - `users`: `EnsureOwner(displayName)` crea `owner` la primera vez; también crear, listar, obtener y marcar último uso. Ids válidos: `[a-z0-9-]{1,32}`.
   - `app_state`: usuario activo, que por defecto es `owner`.
   - `preferences`: valor JSON por usuario y clave, con lectura y escritura tipadas.
   - `device_state`: perfil y página activos por usuario y número de serie.
   - `approvals`: aprobar, revocar, consultar y listar por usuario y hash de contenido.
   - `profile_history`: agregar una revisión, listar, obtener y conservar las últimas 50 por perfil.
   - `action_runs`: registrar, consultar y purgar registros de más de 30 días.
4. Seguro para hilos y procesos: una conexión por operación, con el pool de Microsoft.Data.Sqlite.
5. `UserContext`: resuelve el usuario activo (argumento explícito, luego `app_state` y por último `owner`) y sus carpetas.

**Aceptación:** al menos 25 tests con carpetas temporales. Cubren migración desde cero, reapertura, retención del historial, aislamiento entre usuarios, hashes de aprobación y una base con versión futura.

## T03 · `ReN4.Rendering`: imágenes de teclas y GIF

**Alcance:** `src/ReN4.Rendering/`, `tests/ReN4.Rendering.Tests/`. Paquete: SkiaSharp 4.159 (ya referenciado). **No depende de los otros módulos**: define sus propios tipos de entrada.

1. **`KeyRenderer`:** a partir de tamaño, rotación (0 o 180), fondo (color o degradado de dos colores), icono (bytes, con `contain` o `cover` y margen) y título (texto, color, tamaño, posición, hasta 2 líneas, achicado automático y puntos suspensivos):
   - produce un JPEG de **10 240 bytes como máximo**: baja la calidad de 90 a 40 en pasos; si aún no entra, reduce detalle;
   - informa la calidad usada;
   - usa la fuente del sistema de macOS y, si no está, la predeterminada de Skia.
2. **Imágenes:** PNG, JPEG, WebP, BMP y GIF. **SVG no**: debe devolver el error "SVG todavía no está soportado".
3. **`AnimatedImage`:** decodifica GIF y WebP animados con `SKCodec`, respetando la composición entre cuadros. Devuelve cuadros, demoras y repeticiones.
   - Demoras menores a 20 ms se tratan como 100 ms, como hacen los navegadores.
   - Límites contra archivos maliciosos: 300 cuadros, 4096×4096 píxeles por cuadro y 64 MB decodificados.
   - `ToKeyFrames(...)` genera los JPEG ya rotados de todos los cuadros, con un límite de FPS (por defecto 15) que fusiona cuadros más rápidos.
4. **Zonas de la franja:** el mismo renderizador a 176×112.

**Aceptación:** al menos 20 tests que cubren tamaño final, límite de 10 KB con una foto ruidosa, rotación (comprobar un píxel de una esquina), título que no cabe, GIF de 2 cuadros escrito a mano en el test con sus demoras, límites contra archivos maliciosos y SVG rechazado.

## T04 · `ReN4.Platform.MacOS`: acciones del sistema · *high*

**Alcance:** `src/ReN4.Platform.MacOS/`, `tests/ReN4.Platform.MacOS.Tests/`. Sin paquetes: P/Invoke a frameworks de Apple, como en `src/ReN4.Device/Platform/MacOS/Native.cs`. **No depende de `ReN4.Core`**: define sus propios tipos y el motor los adaptará.

Cada servicio tiene una interfaz, para que el motor y los tests usen dobles.

1. **`AppLauncher`:** abrir app por bundle id o ruta, URL (con lista de esquemas permitidos como parámetro) y archivo, con `/usr/bin/open` y `ArgumentList`, **nunca con un shell**.
2. **`ProcessRunner`:** ejecutable, argumentos, carpeta, variables de entorno, tiempo límite, cancelación y salida truncada. En el tiempo límite o la cancelación, matar el árbol de procesos.
   - `LoginShellPath`: obtiene una vez el `PATH` del shell de inicio, con tiempo límite, porque las apps de macOS no heredan el de la terminal.
3. **`TerminalLauncher`:** ejecuta un comando en Terminal.app con `osascript`. El comando y la carpeta se pasan como `argv` del script (`on run argv`), **nunca interpolados en el texto de AppleScript**. Helper de comillas de shell con tests.
4. **`Keyboard`:**
   - interpreta `"cmd+shift+4"` (modificadores `cmd`, `ctrl`, `alt`/`option` y `shift`; letras, números, F1–F20, flechas, `space`, `return`, `tab`, `esc` y `delete`) y lo envía con `CGEventCreateKeyboardEvent` y `CGEventPost`;
   - escribe texto Unicode con `CGEventKeyboardSetUnicodeString` en bloques;
   - `AccessibilityPermission`: `AXIsProcessTrusted` y la variante que muestra el diálogo del sistema.
5. **`MediaKeys`:** reproducir/pausar, siguiente y anterior, como eventos de sistema `NX_KEYTYPE_*` a través del runtime de Objective-C (`objc_msgSend`) o el método equivalente que funcione. Documenta el elegido.
6. **`AudioControl`:** leer, fijar y variar el volumen, y silenciar, con `osascript` por `argv`. Si no es fiable, CoreAudio.
7. **`FrontmostApp`:** bundle id de la app activa y aviso cuando cambia, con sondeo de 500 ms. **Debe funcionar en un proceso sin AppKit ni bucle principal.** Compara `NSWorkspace.frontmostApplication` (puede quedar desactualizado fuera de AppKit), `CGWindowListCopyWindowInfo` + `NSRunningApplication` y `lsappinfo`. Elige uno, documenta por qué y pruébalo de verdad en esta Mac cambiando de app.
8. **`ShortcutsRunner`:** `/usr/bin/shortcuts run <nombre>` con tiempo límite.
9. **`PermissionsReport`:** estado de Accesibilidad y una explicación por permiso faltante, para `ren4 doctor`.

**Aceptación:**
- Tests automáticos para todo lo que no afecta la máquina: interpretar atajos y su tabla de códigos, comillas, construcción de `argv`, `ProcessRunner` con `/bin/echo`, tiempo límite con `/bin/sleep`, matar el árbol de procesos y la caché del `PATH`.
- Lo que toca el sistema (teclas, volumen y multimedia) va como tests `Manual` y se omite por defecto.
- `docs/macos-integracion.md` explica cada mecanismo, sus permisos y lo que verificaste a mano: incluye que `FrontmostApp` detectó al menos dos apps distintas.

---

## Próximas olas (se detallan antes de lanzarlas)

- **T05 · Motor** (*high*):
  - reconexión automática y elección del equipo;
  - estado de perfil y página por usuario;
  - eventos a acciones, sin bloquear la lectura, con límite de tiempo y agrupando giros rápidos;
  - pintado y planificador de GIF;
  - recarga en caliente con última versión válida;
  - aprobación de acciones sensibles y cambio de perfil según la app activa;
  - simulador del N4E para tests.
- **T06 · Host:**
  - ASP.NET Core mínimo, solo en loopback;
  - `Host` y `Origin` validados, código de un solo uso, cookie de sesión y protección CSRF;
  - WebSocket con eventos en vivo;
  - CLI `run | validate | doctor | approve | open | --user`;
  - sirve el editor.
- **T07 · Importar/exportar:**
  - paquete `.ren4` (ZIP seguro: sin rutas fuera del paquete, enlaces simbólicos ni bombas de compresión);
  - importador de `.sdProfile` de StreamDock basado en FreeDock (MIT) con informe por acción, probado sobre la **copia** de respaldo y sin incluir datos personales en el repo.
- **T08 · Editor Blazor:**
  - réplica del N4E, edición de teclas, perillas y franja;
  - formularios de acciones e imágenes;
  - páginas, perfiles y selector de usuario;
  - vista previa en vivo.
- **T09 · Empaquetado:**
  - `.app` autocontenida con su propio .NET;
  - LaunchAgent, firma local y guía de uso.
