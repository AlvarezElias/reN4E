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

## Tipos de acción en la copia

| UUID (`com.hotspot.streamdock.` …) | Veces | `Settings` | Conversión a reN4 |
|---|---|---|---|
| `system.website` | 189 | `path`, `openInBrowser` | `url.open`. 35 de las 189 no empiezan con `http`: esquema propio, así que es sensible |
| `system.hotkey` | 170 | `Hotkeys[]`: `KeyCmd`, `KeyCtrl`, `KeyOption`, `KeyShift`, `NativeCode` (código virtual de macOS), `VKeyCode`, `QTKeyCode` | `hotkey` a partir de `NativeCode` y los modificadores. Con varios atajos, `sequence` |
| `profile.rotate` | 94 | `ProfileUUID`, `DeviceUUID` | `profile.switch` al perfil importado. Si no se importó, informar |
| `page.change` | 64 | `{}` | `page.next`. En una perilla: `onRotateRight` = `page.next` y `onRotateLeft` = `page.previous` |
| `multiactions.routine` | 57 | `enablingCycle`; las acciones van en `Actions[]`, con `MultiActionDelays` | `sequence` con `delay` entre pasos |
| `system.open` | 23 | `path` (14 son `.app`) | `app.open` (con ruta) o `file.open` |
| `system.openApps` | 3 | `applications[]`: `path`, `name`, `image` | `sequence` de `app.open` |
| `device.brightness` | 19 | `actionIdx` | `device.brightness`. Índice sin confirmar: informar |
| `system.volume` | 17 | `actionIdx` | en una perilla, `audio.volume` ±2 |
| `system.multimedia` | 8 | `actionIdx` (0, 1, 2, 3 y 18) | `media`. Índices sin confirmar: informar |
| `touchbar.volumeup` / `volumedown` / `mute` | ~15 c/u | `{}` | `audio.volume` +2 o −2, `audio.mute` toggle |
| `touchbar.playpause` / `nexttrack` / `previoustrack` | ~13 c/u | `{}` | `media` |
| `touchbar.volume`, `touchbar.screen.brightness` | 17 y 6 | `{}` | perilla: volumen o brillo |
| `touchbar.screenshot`, `launchpad`, `siri`, `dispatchcenter`, `desktopsaver`, `sleep`, `increase…`/`decreasescreenbrightness` | ~11–17 c/u | `{}` | sin equivalente: `UnknownAction` e informe |
| `page.indicator` | 16 | `{}` | ignorar (indicador visual) |
| `touchbar` (contenedor) | 8 | `touchbarBackgroundImageName`, `widgetCurrX`; tiene `Actions[]` | recorrer sus `Actions` como acciones de la franja |
| Complementos: `com.mirabox.streamdock.time.*`, `weather`, `calendar`, `memo`, `obsstudio.*`, `emoticons`, `pr` | 2–26 | varios | no soportados: se conservan el icono y el título, y se informa |

Toda acción sin equivalente se importa como `UnknownAction`, **conservando el JSON original** para no perder información, y aparece en el informe con su tipo.
