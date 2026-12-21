# Formato de perfiles de StreamDock

Lo que encontramos al analizar la **copia de respaldo** de los perfiles de StreamDock del 2026-12-03: 63 perfiles, 198 manifiestos y unas 1 100 imágenes. Este documento describe solo la estructura. No contiene identificadores, rutas, URLs ni nombres reales.

> El importador (T07) se basa en este documento y en ejemplos inventados. Antes de darlo por bueno, el coordinador lo prueba sobre la copia de respaldo y compara el resultado con StreamDock junto al usuario (T10).

## Carpetas

```text
<UUID>.sdProfile/
  manifest.json                 perfil (UTF-8 sin BOM)
  manifest.json.A.bak           copias de StreamDock: ignorar
  manifest.json.B.bak
  Images/
    <ID>.png | .jpg | .gif      imágenes de las teclas
    <ID>.mbg                    formato propio de StreamDock: ignorar e informar
  profiles/
    <UUID>.sdProfile/           páginas y carpetas, cada una con su manifest.json e Images/
```

Los UUID **no siempre son hexadecimales** (aparecen letras hasta la Z): trátalos como texto opaco.

## `manifest.json` raíz

| Campo | Tipo | Uso |
|---|---|---|
| `Name` | texto | nombre del perfil |
| `Version` | texto | siempre `"1.0"` |
| `DeviceModel` | texto | en la copia, siempre `20GBA9901` |
| `DeviceUUID`, `DeviceSerialNumber` | texto | **no importar** (identifican el equipo) |
| `AppIdentifier`, `AppIdentifier0`…`2` | texto | app que activa el perfil: vacío, ruta a una `.app` u otro texto. Si es una ruta, se usa el nombre de la `.app` y se avisa que hay que confirmar el bundle id |
| `Pages` | `{ "Current": "<UUID>", "Pages": ["<UUID>.sdProfile", …] }` | orden de las páginas, que están en `profiles/` |
| `Actions` | objeto `"coordenada": acción` | teclas y perillas de la página principal |
| `TopPixMap_*`, `BottomPixMap_*`, `VEDIO_*`, `constructImageData_*`, `Full_*` | varios | fondo de la franja: ignorar e informar |

Las subcarpetas de `profiles/` que **no** figuran en `Pages` son carpetas abiertas desde una tecla: se importan como páginas adicionales y se informan.

## Coordenadas

- Claves `"x,y"` desde `0,0`. Según FreeDock, `x` es la columna y `y` la fila. En la copia aparecen valores de `x` hasta 7 y de `y` hasta 5, más de lo que tiene el N4E: **el mapeo a teclas, perillas y zonas del N4E no está confirmado**.
- `"-1,-1"` y `"touchbar"`: acciones de la franja.
- `Controller`: `""`, `"Keypad"` o `"Knob"`. Las perillas usan `"Knob"`.

**Lo que muestra la copia (verificado):** `DeviceModel` no identifica el panel. Bajo el mismo `20GBA9901` hay perfiles hechos para rejillas distintas. Esta es la coordenada máxima de tecla por manifiesto:

| Máximo `x,y` | Rejilla | Manifiestos | Lectura |
|---|---|---|---|
| sin teclas | — | 85 | solo franja o perillas, o vacío |
| `4,1` (o menos) | 5×2 | 45 | **N4E**: columna y fila desde 0 |
| `4,2` | 5×3 | 31 | equipo de 15 teclas |
| `5,2` | 6×3 | 15 | equipo de 18 teclas |
| `2,5` | 3×6 | 6 | rejilla vertical |
| `7,3` | 8×4 | 4 | equipo de 32 teclas |

Las perillas (`Controller: "Knob"`) aparecen en coordenadas como `0,0`, `3,0`, `3,1` y `4,1`, a veces en la misma coordenada que una tecla. **Su índice todavía no está confirmado.**

El importador usa una **tabla de mapeo por `DeviceModel`** (coordenada y controlador → tecla, perilla o zona de reN4). Lo que no tenga mapeo **no se descarta en silencio**: aparece en el informe.

## Acción

```json
{
  "UUID": "com.hotspot.streamdock.system.website",
  "ActionID": "<UUID>",
  "Name": "Sitio web",
  "Controller": "Keypad",
  "State": 0,
  "States": [ { "Image": "<ID>.gif", "Title": "…", "TitleColor": "#ffffff", "FontSize": 12,
                "TitleAlignment": "bottom", "ShowTitle": true, "FontStyle": "", "FontFamily": "" } ],
  "Settings": { "path": "https://example.org", "openInBrowser": true }
}
```

- `States[State]` es el aspecto. `Image` es un nombre suelto (`<ID>.gif`) o `Images/<ID>.png`. En ambos casos se busca dentro de `Images/`. Puede faltar.
- `TitleAlignment`: `top`, `middle` o `bottom`.

## Estados de teclas y perillas

`State` es el índice visible desde cero. Si queda fuera de los límites se ajusta al extremo más cercano y se avisa. Cada aspecto pasa por las mismas comprobaciones de rutas e imágenes que una tecla normal. La imagen por defecto del complemento se busca con el índice original, antes de cambiar el orden.

Los manifiestos de fábrica confirman dos aspectos para `system.hotkeySwitch` y que varias acciones de OBS declaran `DisableAutomaticStates: true`. Los formatos de ramas de la tabla se probaron con perfiles sintéticos. Falta contrastarlos con exportaciones reales de esas variantes.

| Datos reconocidos | Resultado |
| --- | --- |
| `system.hotkeySwitch` con dos aspectos y dos objetos en `Settings.Hotkeys` | Un atajo por estado. El visible va primero. Cada atajo se revisa por separado. |
| `multiactions.toggle` o `multiactions.LunBo` con una entrada de `Actions` por aspecto, sin demoras externas | Cada entrada es una acción o una lista de pasos. Las listas pasan a secuencias independientes. |
| Acción que alterna silencio con dos aspectos, incluida la perilla de volumen | `audio.muted` sigue al Mac. Se interpreta el primero como sonido activo y el segundo como silencio. El informe pide verificar el orden. |
| Reproducir o pausar con dos aspectos | Ciclo local desde el aspecto visible. No se presupone qué reproductor usa la persona. |
| Acción compatible con `DisableAutomaticStates: false` explícito | Ciclo al tocar, en orden circular desde el aspecto visible. |
| Transición ambigua o gestionada por un complemento | Se mantiene el aspecto visible y se deja un aviso. Una acción desconocida sigue sin ejecutarse. |

Los giros de perilla conservan sus acciones. Una zona de la franja muestra los estados de la perilla inferior. Una rutina con `enablingCycle` mantiene sus pasos y se informa que la repetición no se trasladó. El informe y la revisión de acciones incluyen las ramas que no se ven al principio.

## Tipos de acción en la copia

| UUID (`com.hotspot.streamdock.` …) | Veces | `Settings` | Conversión a reN4 |
|---|---|---|---|
| `system.website` | 189 | `path`, `openInBrowser` | `url.open`. 35 de las 189 no empiezan con `http`: esquema propio, así que es sensible |
| `system.hotkey` | 170 | `Hotkeys[]`: siempre **3 casillas**. Cada una tiene `KeyCmd`, `KeyCtrl`, `KeyOption`, `KeyShift`, `VKeyCode`, `NativeCode`, `QTKeyCode` y `KeyModifiers` | `hotkey` con la tecla de **`VKeyCode`**, que es el código virtual de macOS. `NativeCode` y `QTKeyCode` valen −1 en toda la copia, y `KeyModifiers` siempre vale 65536, así que se ignoran. Una casilla con todos los códigos en −1 está **vacía**: se salta en silencio. En una tecla se usa la primera casilla. En una perilla las tres corresponden a izquierda, derecha y pulsación. Consulta las correcciones de abajo |
| `profile.rotate` | 94 | `ProfileUUID`, `DeviceUUID` | `profile.switch` al perfil importado. Si no se importó, informar. Sin `ProfileUUID`: `profile.next` |
| `page.change` | 64 | `{}` | `page.next`. En una perilla: `onRotateRight` = `page.next` y `onRotateLeft` = `page.previous` |
| `multiactions.routine` | 57 | `enablingCycle`; las acciones van en `Actions[]`, con `MultiActionDelays` | `sequence` con `delay` entre pasos |
| `system.open` | 23 | `path` (14 son `.app`) | `app.open` (con ruta) o `file.open` |
| `system.openApps` | 3 | `applications[]` y `appId` | Se abre únicamente la app elegida por `appId` |
| `device.brightness` | 19 | `actionIdx` | `device.brightness`. Índice sin confirmar: informar |
| `system.volume` | 17 | `actionIdx` | en una perilla, `audio.volume` ±2 |
| `system.multimedia` | 8 | `actionIdx` (0, 1, 2, 3 y 18) | `media`. Índices sin confirmar: informar |
| `touchbar.volumeup` / `volumedown` / `mute` | ~15 c/u | `{}` | `audio.volume` +2 o −2, `audio.mute` toggle |
| `touchbar.playpause` / `nexttrack` / `previoustrack` | ~13 c/u | `{}` | `media` |
| `touchbar.volume`, `touchbar.screen.brightness` | 17 y 6 | `{}` | perilla: `audio.volume` o `screen.brightness` (±6) |
| `touchbar.screenshot`, `launchpad`, `siri`, `dispatchcenter`, `desktopsaver`, `sleep` | ~11–17 c/u | `{}` | sin equivalente: `UnknownAction` e informe |
| `page.indicator` | 16 | `{}` | ignorar (indicador visual) |
| `touchbar` (contenedor) | 8 | `touchbarBackgroundImageName`, `widgetCurrX`; tiene `Actions[]` | recorrer sus `Actions` como acciones de la franja |
| Complementos: `com.mirabox.streamdock.time.*`, `weather`, `calendar`, `memo`, `obsstudio.*`, `emoticons`, `pr` | 2–26 | varios | no soportados: se conservan el icono y el título, y se informa |

Toda acción sin equivalente se importa como `UnknownAction`, **conservando el JSON original** para no perder información, y aparece en el informe con su tipo.

## Hallazgos del 2026-12-14 (mandan sobre lo anterior)

Análisis del coordinador sobre la carpeta real del usuario, solo lectura: 63 perfiles, 80 `.mbg` y StreamDock.app instalada. Como antes, aquí solo hay estructura: ni identificadores, ni rutas personales, ni nombres reales.

### `DeviceUUID` es el tipo de equipo

`DeviceUUID` no identifica al equipo concreto (eso es `DeviceSerialNumber`): nombra el **modelo**. StreamDock crea perfiles de fábrica ("Favoritos", "Panel", "Touch Bar", "Multimedia", "Word", "Photoshop"…) para cada modelo que conoce, así que la carpeta tiene perfiles de 15 modelos aunque el usuario tenga un solo equipo.

| `DeviceUUID` (puede traer espacios al final) | Equipo |
|---|---|
| `MBox-N4E`, `MBox-N4` | N4E y N4 (las subpáginas suelen decir `MBox-N4`) |
| `N4ProE`, `N4Pro` | N4 Pro: misma rejilla que el N4E, más `-1,-1` y `touchbar` |
| `K1ProUS`, `XL`, `MBox-N3`, `MBox-N3E`, `MBox-N1E`, `H1Pro`, `H1V3-E`, `M18V25`, `M18V25E`, `293V25`, `293V3`, `293V3E`, `StreamDock[293S]`, `StreamDock[293SV3]` | otros equipos |

En la copia, solo 3 perfiles eran del N4E.

### Rejilla de la familia N4: 5×3

| Coordenada | Control |
|---|---|
| `0,0` … `3,0` | perillas 1 a 4. Su imagen (176×112) es la de la zona de la franja sobre esa perilla |
| `0,1` … `4,1` | fila 1 de teclas |
| `0,2` … `4,2` | fila 2 de teclas |

`Controller` no es confiable: muchas acciones en `y=0` lo traen vacío. El usuario confirmó el orden de las filas en el equipo (2026-12-21).

### Páginas

- `Pages.Pages` incluye a la **propia página raíz** como primer elemento. Las demás están en `profiles/`.
- Las subcarpetas de `profiles/` que no figuran en la lista son restos de páginas borradas, con solo la perilla de cambio de página. No son carpetas abiertas desde una tecla.

### `.mbg`: GIF disfrazado

Verificado con 80 de 80 archivos:

```text
"mbg89a" + 6 bytes de relleno ("HJG9:b") + C
C = A' + M + B + M
  A' = los primeros bytes del GIF sin su cabecera "GIF89a", cada uno sumado 1 (mod 256)
  M  = una cadena marcador ASCII de 64 bytes, siempre la misma
  B  = el resto del GIF, tal cual, terminado en 0x3B
```

Para decodificar:

1. Busca la primera aparición de `M` en `C`. En la copia siempre estaba en la posición 594, pero no lo des por sentado.
2. Resta 1 a cada byte anterior a esa posición.
3. Quita todas las apariciones de `M`.
4. Antepón `GIF89a`.

El marcador se reconoce como la secuencia de 64 bytes que aparece al final del archivo (los últimos 64) y se repite antes. Salen GIF animados de 126×126 a 800×600; los de las perillas son de 176×112.

### Imágenes de complementos

- `Image` puede ser una ruta **sin extensión** relativa a la carpeta del complemento que implementa la acción: `Images/siri/action` → `…/com.hotspot.streamdock.touchbar.sdPlugin/Images/siri/action.jpg`.
- Las carpetas de complementos están en `StreamDock.app/Contents/Resources/plugins/*.sdPlugin` (los de fábrica) y en `<datos>/plugins/*.sdPlugin` (los instalados). `<datos>` es la carpeta que contiene a `profiles`.
- El `manifest.json` de cada complemento lista sus acciones (`Actions[].UUID`) con su imagen por defecto (`States[i].Image`, también sin extensión). Varias acciones de una tecla traen `Image: ""` y StreamDock usa esa imagen por defecto.
- `system.openApps` guarda en `applications[].image` rutas absolutas a `<datos>/images/appsImage/*.jpg`.

### `config/StreamDockConfig.plist`

Pese a la extensión, es texto tipo INI. Por cada equipo hay una sección `[<modelo con %20><serie>DeviceConfig]` con:

- `DeviceUUID=<tipo>`;
- `sdProfileName=<carpeta .sdProfile>`: el perfil asignado a ese equipo;
- `sdProfilePath=<ruta absoluta>`.

No importes la serie.

### Acciones: correcciones y nuevas

| UUID (`com.hotspot.streamdock.` …) | Hallazgo | Conversión |
|---|---|---|
| `system.openApps` | `applications[]` es el **catálogo de apps instaladas** (~100 entradas) y `appId` el índice, desde 0, de la elegida | **un** `app.open` con `applications[appId].path`. Antes se abrían todas |
| `system.hotkey` | Las 3 casillas, en una perilla, son: 0 = girar a la izquierda, 1 = girar a la derecha y 2 = presionar. Ejemplos: `alt+←` / `alt+→` / `cmd+1`; `↓` / `↑` / `F1` | perilla: `onRotateLeft`, `onRotateRight` y `onPress`. Tecla: casilla 0 |
| `touchbar.volume` (perilla) | — | giro ±2 y presionar alterna el silencio |
| `touchbar.screen.brightness` (perilla) | brillo de la **pantalla del Mac** | `screen.brightness` ±6 al girar (una pulsación de la tecla de brillo) |
| `touchbar.dispatchcenter` | Mission Control | `app.open` `/System/Applications/Mission Control.app` |
| `touchbar.launchpad` | — | `app.open` de `Apps.app` (macOS 26 o posterior) o `Launchpad.app` |
| `touchbar.siri` | — | `app.open` `/System/Applications/Siri.app` |
| `touchbar.desktopsaver` | protector de pantalla | `app.open` `/System/Library/CoreServices/ScreenSaverEngine.app` |
| `touchbar.screenshot` | — | `hotkey` `cmd+shift+5` (con aviso) |
| `touchbar.sleep`, `quickcontrol.sleep` | dormir el Mac | `applescript`: `tell application "System Events" to sleep` |
| `touchbar.increasescreenbrightness` / `decrease…` | brillo de la pantalla del Mac | `screen.brightness` ±12 |
| `obsstudio.*` | integración con OBS | sin equivalente (el usuario la deja para después) |

Acciones de fábrica ausentes en la copia que siguen sin conversión: `profile.openchild` y `profile.backtoparent` (carpetas), `system.text`, `system.password`, `system.super.hotkey`, `mouse.event`, `soundboard.*`, `network.udp`, `quickcontrol.microphone`.

### Packs de iconos (`.sdIconPack`)

Se instalan en `<datos>/icons/<id>.sdIconPack/`:

```text
manifest.json   { "Name", "Version", "Description", "Author", "URL", "Icon": "icon.png", "License": "license.txt", "Images": "icons" (opcional) }
icons.json      [ { "path": "archivo.png", "name": "Nombre", "tags": ["etiqueta", " otra"] } ]   (las etiquetas pueden traer espacios)
icons/          las imágenes (PNG)
cover.png, icon.png, license.txt
```

Cada pack tiene su propia licencia: reN4 la muestra y nunca redistribuye packs.
