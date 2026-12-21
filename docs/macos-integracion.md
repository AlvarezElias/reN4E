# Integración con macOS (`ReN4.Platform.MacOS`)

Este documento explica cómo ejecuta reN4 cada acción del sistema, qué permiso necesita y qué se comprobó de verdad en un Mac. Lo escribió la tarea T04. El motor (T05) usa las interfaces `IAppLauncher`, `IProcessRunner`, `ITerminalLauncher`, `IKeyboard`, `IMediaKeys`, `IAudioControl`, `IShortcutsRunner`, `IFrontmostApp` y `PermissionsReport`.

Entorno de las pruebas: macOS 27.2.1, Apple Silicon (arm64), .NET 11, proceso lanzado con `dotnet ...dll` desde la app Claude.

## 1. Resumen

| Servicio | Mecanismo | Permiso de macOS |
|---|---|---|
| `AppLauncher` | `/usr/bin/open` con `ArgumentList` | ninguno |
| `ProcessRunner` | `Process` sin shell; mata el árbol con `Kill(entireProcessTree)` | ninguno |
| `LoginShellPath` | `$SHELL -l -i -c` con texto fijo, una vez, con tiempo límite | ninguno |
| `TerminalLauncher` | `/usr/bin/osascript` con `on run argv` | **Automatización** (reN4 controla Terminal) |
| `Keyboard` | `CGEventCreateKeyboardEvent` + `CGEventPost` (CoreGraphics) | **Accesibilidad** |
| `MediaKeys` | `NSEvent` de sistema por `objc_msgSend` + `CGEventPost` | **Accesibilidad** |
| `AudioControl` | `osascript` con `on run argv` y Standard Additions | ninguno |
| `FrontmostApp` | `lsappinfo` cada 500 ms | ninguno |
| `ShortcutsRunner` | `/usr/bin/shortcuts run -- <nombre>` | ninguno propio; el atajo puede pedir los suyos |
| `PermissionsReport` | `AXIsProcessTrusted` y `AEDeterminePermissionToAutomateTarget` sin preguntar | ninguno |

Todo el P/Invoke vive en `src/ReN4.Platform.MacOS/Native/` (CoreFoundation, CoreGraphics, ApplicationServices y el runtime de Objective-C), con el mismo estilo que `ReN4.Device`: `LibraryImport` con rutas de framework, `NativeLibrary.GetExport` para constantes y punteros a función `unmanaged` para `objc_msgSend`. No hay paquetes.

## 2. Reglas de seguridad que cumple el código

- **Ningún texto del usuario se interpola en un shell ni en AppleScript.**
  - Los programas se lanzan con `ProcessStartInfo.ArgumentList`.
  - Los dos AppleScripts (`TerminalLauncher` y `AudioControl`) son constantes. Cada línea va con su `-e`; los datos van después de `--` y el script los lee con `on run argv`. El `--` evita que un valor que empiece con `-` se lea como opción de `osascript` (comprobado a mano).
  - Los tests comprueban que el comando nunca aparece en ninguna línea del script.
- `TerminalLauncher` es la excepción deliberada en cuanto al **contenido**: el comando es código de shell (admite `|`, `&&`, redirecciones). Por eso el motor debe tratarlo como acción sensible. Lo que el código sí garantiza es que ese texto llega a Terminal tal cual y que carpeta y variables van entre comillas (`ShellQuote`).
- `AppLauncher`:
  - URL: solo esquemas de la lista que recibe como parámetro (`AppLauncher.SafeSchemes` = `http`, `https`, `mailto`). Se pasa con `-u`.
  - App: identificador de bundle con formato válido (`-b`) o ruta absoluta a un `.app` que exista (`-a`). Un valor como `-b evil` se rechaza.
  - Archivo: ruta absoluta que exista. Se **rechazan** los archivos que `open` ejecutaría (`.command`, `.tool`, `.terminal`, `.sh`, `.pkg`, `.workflow`, `.scpt`, y cualquier archivo con permiso de ejecución), para que "abrir archivo" no sirva de atajo para saltarse la aprobación de las acciones de programa y Terminal.
- `ShortcutsRunner`: el nombre va como un solo argumento, tras `--`.
- `Keyboard` y `MediaKeys` comprueban Accesibilidad **antes** de enviar. Sin ese permiso `CGEventPost` no hace nada y no avisa, así que se devuelve un error claro en vez de fingir éxito.
- Si falla un atajo a mitad de camino, `finally` suelta todos los modificadores que se habían pulsado (nada de Cmd atascado).
- `PermissionsReport` solo lee: nunca pide permisos ni lanza apps. Los permisos solo los concede el usuario en Ajustes del Sistema.

## 3. Mecanismos

### 3.1 `AppLauncher`

`open -b <id>`, `open -a <ruta.app>`, `open -u <url>` y `open <archivo>`. Tiempo límite de 10 s. Si `open` falla se omite su salida para evitar registrar datos privados.

`app.open` abre o activa la instancia existente. No se usa `open -n`. Los perfiles de StreamDock conservan este comportamiento, incluso si se eligió una app de un catálogo.

Con `"cycleWindows": true`, la primera pulsación abre o enfoca la aplicación. Si ya está al frente, `WindowCycle` consulta las ventanas estándar no minimizadas por Accesibilidad y usa `AXRaise`. Conserva su orden entre pulsaciones, aunque macOS reordene las ventanas por foco. Requiere Accesibilidad. No se puede combinar con `toggle`.

Con `"toggle": true`, reN4 consulta el proceso en primer plano en el momento de pulsar mediante `GetFrontProcess` y `GetProcessPID`. Compara el identificador o la ruta completa de `NSRunningApplication.bundleURL` y comprueba otra vez el PID antes de llamar a `hide`. Oculta todas las ventanas de la app sin cerrarla. No se enumeran las apps instaladas ni se envían atajos. Si el sistema no identifica el proceso, se usa la apertura normal. Una ruta alternativa, por ejemplo un enlace simbólico, puede no coincidir. En ese caso conviene usar el identificador. La API de Process Manager es obsoleta y el comportamiento en el equipo real requiere prueba manual.

### 3.2 `ProcessRunner` y `LoginShellPath`

- Argumentos separados, carpeta, variables (valor `null` borra la variable), tiempo límite y `CancellationToken`.
- La salida de cada flujo se trunca (64 K caracteres por defecto); el resto se lee y se descarta para que el hijo no se bloquee con la tubería llena. `OutputTruncated` lo indica.
- `stdin` se cierra de inmediato: un programa que lee la entrada termina en vez de esperar para siempre.
- Al vencer el tiempo o cancelar se llama a `Process.Kill(entireProcessTree: true)`. .NET detiene el proceso con `SIGSTOP`, busca sus hijos por PID padre y los mata de abajo hacia arriba. **Limitación:** un nieto que ya se separó (doble `fork`, `setsid`) pasa a ser hijo de `launchd` y no se encuentra. Es raro en acciones de teclado.
- Si un hijo en segundo plano hereda las tuberías y sigue vivo cuando el programa principal ya terminó, se espera 2 s por la salida y se devuelve lo leído.
- `UseLoginShellPath`: las apps lanzadas desde Finder o un LaunchAgent no heredan el `PATH` de la terminal. `LoginShellPath` pregunta una sola vez al shell del usuario (`$SHELL -l -i -c 'printf ...$PATH...'`, solo zsh, bash, sh, dash, ksh o fish; otro cualquiera se sustituye por `/bin/zsh`) y cachea el resultado, también si falló. Los marcadores `__REN4_PATH_START__` y `__REN4_PATH_END__` separan el `PATH` del ruido de `.zshrc`. Si el shell no responde en 5 s se usa el `PATH` del proceso más `/opt/homebrew/bin`, `/usr/local/bin` y los de sistema.
- `FindExecutableAsync(nombre)` indica qué ejecutable se encontraría, para `ren4 doctor`.
- Observación en este Mac: el `PATH` de inicio trae `~/.dotnet/tools` con la tilde sin expandir. Es inofensivo (nadie lo resuelve) y se deja tal cual.

### 3.3 `TerminalLauncher`

```applescript
on run argv
tell application "Terminal"
activate
do script (item 1 of argv)
end tell
end run
```

C# construye la línea `cd '<carpeta>' && export NOMBRE='valor' && <comando>` y la entrega como único elemento de `argv`. Los nombres de variable deben cumplir `[A-Za-z_][A-Za-z0-9_]*`. Si macOS responde `-1743` se explica el permiso de Automatización.

**Permiso:** la primera vez macOS pregunta si reN4 puede controlar Terminal. Hasta que el usuario responde, `osascript` espera (tiempo límite de 30 s).

### 3.4 `Keyboard`

- **Atajos.** `KeyShortcut.TryParse("cmd+shift+4")`:
  - Modificadores: `cmd`/`command`, `ctrl`/`control`, `alt`/`option`/`opt`, `shift`.
  - Teclas: letras, números, `f1`–`f20`, flechas, `space`, `return`/`enter`, `tab`, `esc`/`escape`, `delete`/`backspace`, y además `forwarddelete`, `home`, `end`, `pageup`, `pagedown` y la puntuación ANSI (`-` `=` `[` `]` `\` `;` `'` `,` `.` `/` `` ` ``). Para la tecla `+` se escribe `plus` (la misma tecla que `=`).
  - Se ignoran mayúsculas, espacios y orden de los modificadores. Los errores explican qué falta (en español).
  - Los códigos son los `kVK_*` de `Carbon/HIToolbox/Events.h`. **Nombran posiciones físicas ANSI**, no caracteres: `z` es la tecla que escribe z en un teclado estadounidense.
- **Envío.** Pulsa los modificadores uno por uno (Control, Option, Shift, Command) con los *flags* acumulados, pulsa y suelta la tecla, y suelta los modificadores en orden inverso. Fuente `kCGEventSourceStateHIDSystemState`, destino `kCGHIDEventTap`.
- **Texto.** `CGEventKeyboardSetUnicodeString` admite 20 unidades UTF-16 por evento. `TextChunker` parte el texto en bloques de hasta 20 sin cortar un par sustituto (emoji) y manda `\n` y `\t` como las teclas Return y Tab, porque muchas apps ignoran esos caracteres dentro de la cadena Unicode. Máximo 10 000 caracteres por acción.
- **Accesibilidad.** `AccessibilityPermission.IsTrusted()` usa `AXIsProcessTrusted` y `RequestWithPrompt()` usa `AXIsProcessTrustedWithOptions` con `kAXTrustedCheckOptionPrompt`, que muestra el diálogo del sistema. macOS atribuye el permiso a la app que inició el proceso (Terminal, la app de Claude o la futura `ren4.app`), no a `dotnet`.

### 3.5 `MediaKeys`

Las teclas multimedia no son códigos de tecla normales. macOS las entrega como eventos `NSSystemDefined` (tipo 14, subtipo 8) con `data1 = (NX_KEYTYPE << 16) | (estado << 8)`; el estado es `0xA` al pulsar y `0xB` al soltar. La única forma pública de construir uno es `+[NSEvent otherEventWithType:location:modifierFlags:timestamp:windowNumber:context:subtype:data1:data2:]`.

**Mecanismo elegido:** `objc_msgSend` (puntero a función tipado, con `CGPoint` como estructura de dos `double`) → `-[NSEvent CGEvent]` → `CGEventPost` en `kCGHIDEventTap`. Se carga AppKit con `NativeLibrary.Load` (las clases viven ahí) **sin** crear una `NSApplication` ni un bucle principal, y se envuelve todo en un `NSAutoreleasePool` (`objc_autoreleasePoolPush/Pop`).

Teclas: `NX_KEYTYPE_PLAY` = 16, `NEXT` = 17 y `PREVIOUS` = 18, de `IOKit/hidsystem/ev_keymap.h`. También las teclas de sistema `SOUND_UP` = 0, `SOUND_DOWN` = 1, `BRIGHTNESS_UP` = 2, `BRIGHTNESS_DOWN` = 3 y `MUTE` = 7, por el mismo camino. No se usó `IOHIDPostEvent` (API antigua de IOKit): el camino de `NSEvent` es el que usan las apps actuales y necesita el mismo permiso que el teclado.

**Teclas de sistema y su paso.** Con ellas macOS muestra su propio indicador (y el sonido de volumen) y decide el paso: 1/16 por pulsación (6,25 puntos). `SystemKeySteps.PressesFor(step)` traduce un `step` en pulsaciones: `round(|step| / 6.25)`, mínimo 1 y máximo 16 (1 → 1, 6 → 1, 7 → 1, 12 → 2, 100 → 16; el signo elige subir o bajar). Necesitan el permiso de Accesibilidad ("Device Control and Data Access" en el aviso del sistema), que ya se pide para el teclado; sin él, el mismo mensaje claro.

- `audio.volume` y `audio.mute` con `feedback: "system"` usan `SOUND_UP`/`SOUND_DOWN`/`MUTE` y después leen el estado con `AudioControl.GetAsync`, para que la zona siga mostrando el nivel. `mute` con `on` u `off` mira antes el estado, porque la tecla solo alterna. Sin `feedback` (o `"silent"`) se mantiene el AppleScript de §3.6.
- `screen.brightness` con `step` usa `BRIGHTNESS_UP`/`BRIGHTNESS_DOWN`: funciona con la pantalla integrada y con los monitores de Apple. Los monitores externos que no son de Apple (DDC) no se controlan.

### 3.5.1 `ScreenBrightness` (interfaz privada)

Para leer y fijar un valor exacto (`screen.brightness` con `value`, y el nivel que se muestra en la zona) se usa el framework **privado** `DisplayServices` (`/System/Library/PrivateFrameworks/DisplayServices.framework`): `DisplayServicesGetBrightness(displayID, float*)` y `DisplayServicesSetBrightness(displayID, float)` sobre `CGMainDisplayID()`, con el brillo de 0 a 1. Se carga con `NativeLibrary.TryLoad` y cada símbolo con `TryGetExport`: si el framework, un símbolo o la pantalla no responden, la función queda deshabilitada **sin excepción**.

- Con `value` y sin `DisplayServices`: "Este Mac no permite fijar el brillo exacto; usa un paso".
- Con `step` sin `DisplayServices`: las teclas funcionan igual, pero la zona no muestra el nivel.
- **Riesgo:** al ser privada, Apple puede cambiarla o quitarla sin aviso; por eso nada depende de ella salvo `value` y el nivel. Los tests nunca la cargan (interfaz falsa); la prueba contra el Mac real es manual.

### 3.6 `AudioControl`

Para `audio.mute` con `microphone: true`, reN4 controla el silencio de la entrada predeterminada por CoreAudio (`kAudioHardwarePropertyDefaultInputDevice`, `kAudioDevicePropertyMute`, ámbito de entrada y elemento principal). La acción requiere aprobación porque puede reactivar la entrada. Si el dispositivo carece del control se informa el error y se conserva el nivel de ganancia. La lectura de estado no graba audio. El indicador `feedback: "system"` corresponde solo a la salida.

`osascript` con un script fijo que despacha por `argv`: `get`, `set N`, `change D`, `mute`, `unmute` y `toggle`. Cada operación devuelve el estado final (`"19 false"`), que se interpreta como `VolumeState(Percent, Muted)`. `set` limita a 0–100 y `change` a ±100; `change` limita el resultado a 0–100 y, al subir, quita el silencio, como las teclas del teclado.

**Por qué no CoreAudio:** `get/set volume` de Standard Additions no necesita permisos, responde por el dispositivo de salida predeterminado y fue fiable aquí. **Límite conocido:** algunas salidas (ciertas HDMI y USB) no tienen volumen por software; entonces `output volume` es `missing value`. Se informa con un mensaje claro (`Percent` es `null` al leer y `change` falla) en lugar de rodearlo. Si en el futuro hiciera falta controlarlas, el camino sería CoreAudio (`kAudioDevicePropertyVolumeScalar`).

### 3.7 `FrontmostApp`

Interfaz: `Current` (bundle id), evento `Changed` con `Previous` y `Current`, `StartAsync`/`StopAsync`. Sondeo cada 500 ms con `PeriodicTimer`.

- No lanza el evento en la primera lectura (no es un cambio); `StartAsync` la hace antes de devolver, así que `Current` ya tiene valor.
- Si una lectura falla o no sabe responder (`null`), se conserva la última app conocida.
- Un suscriptor que lanza una excepción no detiene el sondeo ni a los demás.
- Una app sin bundle id (programa suelto) no se distingue: se conserva la anterior.

**Comparación de mecanismos** (todos implementados en `FrontmostSources.cs`):

| Mecanismo | Resultado en este Mac | Coste por lectura |
|---|---|---|
| `lsappinfo front` + `lsappinfo info -only bundleid` | correcto en todas las muestras | ≈ 16–20 ms (2 procesos) |
| `NSWorkspace.frontmostApplication` (`objc_msgSend`) | coincidió con `lsappinfo` en todas las muestras | < 1 ms |
| `GetFrontProcess` + `NSRunningApplication` | coincidió con `lsappinfo` en todas las muestras | < 1 ms |
| `CGWindowListCopyWindowInfo` + `NSRunningApplication` | **incorrecto**: devolvió `com.apple.Music` el 100 % de las muestras (463 de 463) mientras la app activa era Claude | ≈ 2–6 ms |

**Elegido: `lsappinfo`.**

- Es la misma fuente de LaunchServices que usa el sistema, y cada llamada es un proceso nuevo: no hay caché que pueda quedar desactualizada. `NSWorkspace.frontmostApplication` se mantiene al día con notificaciones que se entregan por el bucle principal; en un proceso sin AppKit ni bucle esa propiedad puede quedar vieja. `GetFrontProcess` está **obsoleta** desde macOS 10.9 (aún existe; no hay garantía de que siga).
- 16–20 ms cada 500 ms es un 3–4 % de un núcleo como máximo; aceptable para un sondeo.
- No necesita permisos y no depende de AppKit.
- `CGWindowList` se descartó: ordena ventanas, no apps. Una ventana de otra app (aquí un reproductor) puede estar por encima sin ser la app activa. Hacía falta además `NSRunningApplication` y el permiso de Grabación de pantalla solo para leer títulos.
- **Riesgo:** el formato de texto de `lsappinfo` no es una API documentada. Se lee con dos expresiones regulares (`ASN:0x…-0x…:` y `bundleID="…"`) y tests con muestras reales. Si cambiara, `FrontmostApp` acepta cualquier `IFrontmostAppSource`: `NsWorkspaceSource` y `ProcessManagerSource` quedan en el código como alternativas probadas (`GetFrontProcess` y `NSWorkspace` coincidieron con `lsappinfo` en las muestras estáticas).

### 3.8 `ShortcutsRunner`

`/usr/bin/shortcuts run -- <nombre>` con tiempo límite (30 s por defecto). Se distingue "no existe el atajo" y "superó el tiempo límite". El nombre puede empezar con `-` gracias al `--` (comprobado a mano con un atajo inexistente).

### 3.9 `PermissionsReport`

`Create()` devuelve:

- **Accesibilidad:** concedida o denegada (`AXIsProcessTrusted`), con qué se rompe sin ella y la ruta en Ajustes del Sistema.
- **Automatización de Terminal:** `AEDeterminePermissionToAutomateTarget` con `askUserIfNeeded = false`: concedida (0), denegada (`-1743`), sin responder todavía (`-1744`) o no comprobable (`-600`: Terminal no está abierta; la API no abre la app). Este diagnóstico solo comprueba Terminal. Los estados de reproducción pueden requerir permisos adicionales para Música y Spotify.
- Existencia de `/usr/bin/open`, `osascript`, `shortcuts` y `lsappinfo`.
- `ToText()` da el texto para `ren4 doctor`. `Healthy` es falso si algo está **denegado** o falta una herramienta; un permiso aún sin preguntar o no comprobable no cuenta como roto.

Salida real en este Mac (proceso lanzado desde la app Claude):

```text
[falta] Accesibilidad: denegado
    Hace falta para enviar atajos de teclado, escribir texto y usar las teclas multimedia. ...
    Qué hacer: Abre Ajustes del Sistema > Privacidad y seguridad > Accesibilidad y activa la app desde la que ejecutas ren4 ...
[?] Automatización de Terminal: no se puede comprobar ahora
[ok] /usr/bin/open (abrir apps, URL y archivos)
[ok] /usr/bin/osascript (comando en Terminal y volumen)
[ok] /usr/bin/shortcuts (atajos de Apple)
[ok] /usr/bin/lsappinfo (detectar la app activa)
```

### 3.10 Lo que suena ahora (pendiente, T29)

macOS no tiene una API pública para saber qué se reproduce en cualquier app (por ejemplo YouTube en un navegador).

Para [los estados del editor](estados.md), reN4 comprueba si la app está abierta con `NSRunningApplication.runningApplicationsWithBundleIdentifier:`. Para la reproducción usa consultas fijas de AppleScript para Música y Spotify, solo si el reproductor ya está abierto. Pregunta si está reproduciendo, sin leer títulos ni carátulas. macOS puede solicitar Automatización para cada reproductor. Un error o permiso denegado deja el último estado conocido o la base.

- **Pública:** Música y Spotify responden por AppleScript (título, artista, si suena). Cubre esas dos apps y nada más.
- **No pública:** el framework privado `MediaRemote` es el que usa el Centro de control. Desde macOS 15.4 solo responde a procesos de Apple con un permiso especial; los proyectos que lo siguen usando lo llaman desde un intérprete del sistema (por ejemplo `/usr/bin/perl`) que sí tiene ese permiso. Puede dejar de funcionar con cualquier actualización de macOS y no es algo que Apple respalde.
- **Regla para reN4:** lo no público queda **desactivado** hasta que el usuario lo active en el editor, después de leer un aviso que explica qué hace, que usa una interfaz privada de macOS y que puede dejar de funcionar. Sin aceptarlo, no se instala ni se ejecuta nada.

## 4. Qué se verificó y qué no

Leyenda: **real** = ejecutado en este Mac con el mecanismo verdadero; **compilado** = compila y está probado con dobles o con el script compilado con `osacompile`, pero no se ejecutó contra el sistema.

| Mecanismo | Estado | Detalle |
|---|---|---|
| `ProcessRunner` | real | `/bin/echo`, `/bin/sleep`, `/bin/cat`, `/usr/bin/printenv`, `/bin/pwd`, `/bin/sh` (tests automáticos): salida, código de salida, argumentos con comillas y Unicode sin interpretar, truncado, tiempo límite, cancelación y muerte del proceso y de un nieto (se comprobó con su PID que ya no existe) |
| `LoginShellPath` | real | Shell real (`zsh -l -i -c`): 380 ms la primera vez, 0 ms la segunda; encontró `dotnet` en `/opt/homebrew/bin`. Los tests usan un ejecutor falso |
| `AudioControl` lectura | real | `get` devolvió `VolumeState(19, false)`; dos lecturas seguidas iguales (test automático) |
| `AudioControl` escritura | compilado | El script completo compila con `osacompile`; `set`, `change`, `mute` y `toggle` no se ejecutaron para no mover el volumen |
| `FrontmostApp` (fuentes) | real | Tres mecanismos coincidieron en cada muestra con la app activa (§3.7); `CGWindowList` falló. Ver nota sobre el cambio de app |
| `FrontmostApp` (detección de cambios) | compilado | Probada con una fuente simulada. **No** se observó un cambio real de app en este Mac (ver abajo) |
| Tabla de teclas | real | Se leyó el diseño `com.apple.keylayout.ABC` con `UCKeyTranslate` (sin enviar nada): 47 teclas (letras, dígitos y puntuación) producen el carácter esperado, 0 diferencias. F1–F20 y flechas vienen de `Events.h` y no se comprobaron así |
| `MediaKeys` (llamada ObjC) | real, sin enviar | Test automático: `objc_msgSend` → `+[NSEvent otherEventWithType:…]` → `-CGEvent` crea un evento de tipo 14 (`NSSystemDefined`) en arm64, con la estructura `CGPoint` pasada por valor. No se hizo `CGEventPost` |
| `MediaKeys` (publicación) | compilado | Requiere Accesibilidad y mover la reproducción |
| `Keyboard` envío | compilado | La secuencia de eventos (modificadores, tecla, liberación y liberación tras fallo) se prueba con un publicador falso. `CGEventPost` real no se llamó |
| `AccessibilityPermission.IsTrusted` | real | Devolvió `false` en este proceso (ver §5) |
| `AccessibilityPermission.RequestWithPrompt` | compilado | Mostraría un diálogo del sistema; es un test manual |
| `AutomationPermission` | real | Devolvió "no comprobable" porque Terminal no está abierta. Los estados `0`, `-1743`, `-1744` solo con tests de la tabla de códigos |
| `TerminalLauncher` | compilado | El script se compila con `osacompile` (sin abrir Terminal); la construcción de `argv`, las comillas y la línea de shell se probaron con un shell real (`printf`) y con dobles. No se abrió Terminal |
| `AppLauncher` | compilado | La construcción de argumentos y las validaciones se prueban con dobles. No se ejecutó `open` real |
| `ShortcutsRunner` | real, parcial | Comprobado a mano en el terminal: `shortcuts run -- "-inexistente"` falla con "Couldn't find shortcut" y código 1, y `shortcuts list` responde. El código no se ejecutó contra Atajos para no correr atajos del usuario |

### Cambio de app

La instrucción era probar `FrontmostApp` cambiando de app. Se tomaron muestras con un programa temporal (4 mecanismos, cada 500 ms, 240 s más una segunda tanda larga). Resultados:

- Con Claude en primer plano, `lsappinfo`, `NSWorkspace` y `GetFrontProcess` dieron `com.anthropic.claudefordesktop` en las 463 muestras.
- Más tarde, con la pantalla bloqueada, los tres dieron `com.apple.loginwindow`.
- **No se vio una transición dentro de una misma ejecución**, y no se forzó un cambio de app: la política de esta sesión rechazó el intento de traer otra app al frente por un script. Por eso la afirmación "detectó al menos dos apps distintas dentro de una ejecución" **queda pendiente** de una prueba manual de 20 segundos; los dos valores anteriores vienen de ejecuciones separadas.

Para completarla, a mano:

```bash
dotnet test tests/ReN4.Platform.MacOS.Tests --filter "FullyQualifiedName~FrontmostApp_ReportsChanges"
```

(quitando antes el `Skip` de `ManualTests.FrontmostApp_ReportsChangesWhileYouSwitchApps`) y cambiando entre dos apps durante 20 s. El test `FrontmostApp_CompareTheFourMechanisms` imprime los cuatro mecanismos lado a lado.

## 5. Permisos que este proceso no tiene

- **Accesibilidad: denegada** en el proceso de pruebas. Es esperable: `dotnet` se lanzó desde la app Claude, que no tiene el permiso. Por eso ningún test envía teclas. Con el permiso, `Keyboard` y `MediaKeys` funcionan sin cambios; sin él devuelven el error de Accesibilidad y no publican nada.
- **Automatización de Terminal:** no comprobable aquí (Terminal cerrada). La primera vez que se use "comando en Terminal" macOS preguntará.
- No se intentó conceder ningún permiso ni abrir los ajustes.

**Nombre en Ajustes.** En macOS 27 el permiso de Accesibilidad aparece en **Privacidad y seguridad → Device Control and Data Access**; en versiones anteriores, en **Privacidad y seguridad → Accesibilidad**. No es la sección **Accesibilidad** de la barra lateral (zoom, VoiceOver). Comprobado con el usuario el 2026-12-07: tras activar Terminal hubo que reiniciar `ren4` para que `AXIsProcessTrusted` diera verdadero; hasta entonces los atajos seguían fallando.

Para el empaquetado (T09): el permiso se concede a la app que ejecuta reN4. Con `ren4.app` firmada será esa app; con `dotnet ren4.dll` desde una terminal, la terminal. `PermissionsReport` lo explica en ambos casos.

## 6. Pruebas

`dotnet test ReN4.slnx --no-build` ejecuta solo pruebas que no tocan la máquina. Las que sí lo harían están en `tests/ReN4.Platform.MacOS.Tests/ManualTests.cs` con `[Trait("Category", "Manual")]` y `Skip`: escribir texto, enviar un atajo, mostrar el diálogo de Accesibilidad, pulsar play/pausa, cambiar el volumen, abrir una app y una URL, abrir Terminal, ejecutar un Atajo y vigilar cambios de app.
