# Investigación previa: alternativas para el Mirabox N4

Fecha: 2026-12-01. Todo se leyó por la API de GitHub. **No se instaló ni ejecutó ningún proyecto, y no se envió nada al N4.** "Soporta" significa que el código o la documentación lo declara, no que se haya probado con este equipo.

## 1. Tu equipo

| Dato | Valor | Origen |
|---|---|---|
| USB | `6603:1007` | `hidutil` / `ioreg` en este Mac |
| Modelo | **N4E**, no el N4 base (`6602:1001`) ni el N4 Pro (`5548:1008`) | SDK de Mirabox, `n4ctl`, `opendeck-akp05` |
| Interfaces HID | Propietaria `0xFFA0`/`1` y teclado `0x0001`/`6` | `hidutil` |
| Firmware | **`V3.293N4E.01.007`** | Reporte de característica 1, leído en la fase 0 (2026-12-03) |
| Sistema | macOS 27.2.1, Apple Silicon | `sw_vers` |
| App oficial | StreamDock 3.10.190.421, cerrada durante la revisión | Info.plist / `pgrep` |
| Herramientas | .NET SDK 11.0.100, Rust 1.96 | Local |

El modelo importa: el plugin de OpenDeck usa otro comando para la franja del N4E desde el firmware `02.014`, y [un usuario con un N4E la veía deformada](https://github.com/ambiso/opendeck-akp05/issues/12) (cerrado).

## 2. Proyectos encontrados

### Candidatos para usar o como base

| Proyecto | Licencia / lenguaje | N4E | macOS | Evaluación |
|---|---|---|---|---|
| [OpenDeck](https://github.com/nekename/OpenDeck) + [opendeck-akp05](https://github.com/ambiso/opendeck-akp05) | GPL-3.0 / Rust | Sí | Hay builds, pero el plugin declara "zero effort, no tests" en Mac | **La opción más madura** (2498★). Compatible con muchos plugins de Elgato |
| [FreeDock](https://github.com/agentkyo/freedock) | MIT / Python | Sí; protocolo verificado en un N4 `6602:1001` | **No** (Windows y Linux) | **El más parecido a lo que quieres**: perfiles JSON, GIF, varias acciones, páginas automáticas e importador oficial. Nació el 2026-11-05 y tiene 1★ |
| [n4ctl](https://github.com/truelecter/n4ctl) | MPL-2.0 / Rust | Sí | No documentado; varias integraciones son solo de Windows | Buen modelo de configuración por archivo: TOML, recarga en caliente y reconexión. Sin editor |
| [claude-deck](https://github.com/carlpayne/claude-deck) | El README dice MIT, pero **falta el archivo LICENSE** | No: usa `0300:3004` | Sí | **Valida la arquitectura**: proceso local, editor web en localhost, GIF y perfiles por app. No copiar código hasta aclarar la licencia |
| [Deckhand](https://github.com/DGSphp/deckhand-releases) | Sin código en el repo de descargas | Dice "N4"; N4E sin confirmar | Sí | No sirve como base |
| [Companion + módulo Mirabox](https://github.com/bitfocus/companion-surface-mirabox-stream-dock) | Módulo MIT / TypeScript | Sí | Por confirmar | Orientado a producción audiovisual. Buena referencia del protocolo |
| [DeckBridge](https://github.com/lukasMega/DeckBridge) | MIT / TypeScript | Registrado, **marcado como no probado** | Por confirmar | Conecta el equipo con la app de Elgato. No reemplaza el software |
| [keydeck](https://github.com/teras/keydeck) | GitHub no detecta licencia / Rust | Tiene archivo para `0x1007` | No (Linux) | Solo como referencia conceptual |

### Referencias de protocolo

- [StreamDock-Device-SDK](https://github.com/MiraboxSpace/StreamDock-Device-SDK) (MIT, del fabricante): registra `6603:1007` con la misma clase que el N4. Usa una biblioteca de transporte **precompilada**, así que sirve como referencia, no como dependencia. No tiene SDK de C#.
- [mirajazz](https://github.com/4ndv/mirajazz) (MPL-2.0, Rust): la biblioteca reutilizable más clara si se eligiera Rust. Incluye al N4 en su "protocolo v3". MPL-2.0 exige publicar los cambios a sus archivos si se distribuyen.
- [PROTOCOL.md de FreeDock](https://github.com/agentkyo/freedock/blob/main/docs/PROTOCOL.md) (MIT): la mejor documentación encontrada.
- [StreamDeckSharp](https://github.com/OpenMacroBoard/StreamDeckSharp) (MIT, C#): referencia de API. No se verificó soporte para Mirabox.
- [MirageDeck](https://github.com/Nekit678/MirageDeck) (C#): emula un **N4 Pro** en Windows. Revisar la licencia antes de reutilizar algo.

No encontré un proyecto que reúna **C#, macOS, N4E, configuración declarativa y editor web**. La búsqueda no fue exhaustiva.

### Por qué no partir de OpenDeck

Es la mejor opción para usar algo hoy, pero coincide mal con tus prioridades:

- [GIF animados](https://github.com/nekename/OpenDeck/issues/344): abierto. Un GIF de fondo queda en el primer cuadro.
- [Páginas dentro de perfiles y deslizamiento en la franja](https://github.com/nekename/OpenDeck/issues/404): abierto, reportado con esta familia de equipos.
- [Cambio de perfil por app poco fiable en macOS](https://github.com/nekename/OpenDeck/issues/455): reportado en macOS 27 y cerrado como *not planned*.
- Un fork distribuido debe mantener GPL-3.0, y el código es Rust + Svelte, no C#.

## 3. Protocolo

Las fuentes coinciden en lo siguiente. **Falta verificarlo en tu N4E.**

- Salida: report ID `0` + 1024 bytes. Entrada: FreeDock documenta 512 bytes, con control en el byte 9 y estado en el 10 (hay que comprobar si cada biblioteca HID incluye el report ID, porque desplaza los índices).
- Prefijo `CRT\0\0`. Comandos: `DIS` (activar), `LIG` (brillo), `BAT` (imagen), `STP` (aplicar), `CLE` (limpiar), `CONNECT` (mantener activo) y `HAN` (suspender).
- 10 teclas de 112×112, en JPEG rotado 180°. Companion y FreeDock limitan cada imagen a 10 240 bytes.
- IDs de imagen y de entrada **distintos**: la fila superior usa imágenes `11–15` y entradas `1–5`; la inferior, imágenes `6–10` y entradas `6–10`.

| Perilla | Pulsar | Izquierda | Derecha |
|---|---|---|---|
| 1 | `0x37` | `0xA0` | `0xA1` |
| 2 | `0x35` | `0x50` | `0x51` |
| 3 | `0x33` | `0x90` | `0x91` |
| 4 | `0x36` | `0x70` | `0x71` |

Franja: zonas `0x40–0x43`, deslizamiento `0x38`/`0x39` e imágenes `1–4`.

### Las fuentes no coinciden en

| Tema | Diferencia | Cómo se resuelve |
|---|---|---|
| Tamaño de cada zona | 176×112 (SDK, FreeDock) o 176×124 (Companion) | Patrón de prueba con bordes |
| Franja completa | `opendeck-akp05`: `BAT` en el slot 4 desde firmware `02.014` | Leer firmware; si se desconoce, usar 4 zonas |
| Pulsar perillas y zonas | El SDK contempla presionar y soltar; FreeDock solo ve soltar | Capturar eventos. Define si hay pulsación larga |
| Reconexión | FreeDock documenta una pantalla que no responde tras `CLE…DC` y una secuencia para recuperarla | Probar 20 ciclos de conexión |

**GIF:** en el SDK de Mirabox, el host decodifica el GIF y envía cada cuadro, así que el programa debe seguir activo. FreeDock midió unos 100 refrescos completos por segundo con JPEG de ~1,2 KB. Es una referencia de otro equipo, no una garantía para el tuyo.

## 4. ¿Alcanza con un navegador y WebAssembly?

**Para editar, sí. Para reemplazar la app, no.**

| Necesidad | Solo navegador | Programa local |
|---|---|---|
| Editar, validar, importar y exportar | Sí | Sí |
| Enviar imágenes y leer teclas | Posible con WebHID, con permiso y la página abierta | Sí |
| Abrir programas, ejecutar comandos o enviar atajos globales | **No**: lo impide el aislamiento del navegador | Sí, con los permisos de macOS |
| Funcionar con el navegador cerrado | **No** | Sí |
| Safari y Firefox | [Sin WebHID](https://developer.chrome.com/docs/capabilities/hid) | Sí: usan HTTP local |

WebAssembly **no amplía los permisos** de una página. En los proyectos revisados que ejecutan acciones, el N4 envía eventos y el programa del host hace el trabajo.

WebHID [bloquea las colecciones de teclado](https://github.com/WICG/webhid/blob/main/blocklist.txt). `0xFFA0` no figura en esa lista, pero no probé el acceso desde Chrome.

**Conclusión:** no hace falta instalar un driver ni .NET, pero sí mantener un pequeño programa activo. El editor puede abrirse en cualquier navegador moderno.

## 5. ¿C# o Rust?

**C# alcanza.** El costo está sobre todo en procesar imágenes y enviarlas por USB, y lo mediremos en la fase 0. Permite compartir modelos y validación entre el programa y Blazor WebAssembly. Rust tiene a favor `mirajazz` y probablemente binarios más pequeños; es el plan B si el HID en C# no resulta fiable.

- **HID:** empezar con [HidApi.Net](https://github.com/badcel/HidApi.Net) (MIT, compatible con Native AOT). Requiere incluir la biblioteca nativa HIDAPI. Alternativa: [HidSharp](https://www.nuget.org/packages/HidSharp) (Apache-2.0).
- **.NET 11:** ya está instalado. Según la [política de Microsoft](https://dotnet.microsoft.com/platform/support/policy/dotnet-core), .NET 11 y .NET 10 LTS terminan su soporte el mismo día: 2028-11-14. Elegir .NET 10 no daría más tiempo.

## 6. Tus perfiles actuales

Están en `~/Library/Application Support/HotSpot/StreamDock/profiles/`. Revisé la estructura y los tipos de acción, **sin mostrar sus valores**.

- 29 carpetas `.sdProfile` y 198 archivos JSON, todos legibles. Es probable que haya plantillas o perfiles de fábrica: **las cantidades no equivalen a lo que usas**.
- El JSON contiene `Actions` por coordenada (`"0,0"`), con `UUID`, `Settings`, `State` y `States`. FreeDock interpreta la coordenada como `columna,fila`.

| Acción (`com.hotspot.streamdock.*`) | Apariciones |
|---|---:|
| `system.hotkey` | 531 |
| `system.website` | 189 |
| `profile.rotate` | 94 |
| `page.change` | 64 |
| `multiactions.routine` | 57 |
| `system.open` | 24 |
| `device.brightness` | 21 |

También hay acciones de la franja (`touchbar.*`) y plugins de hora, clima y calendario. El importador de FreeDock omite los iconos `.mbg` porque usan un formato propietario; nosotros los sustituiríamos e informaríamos cada caso.

## 7. Decisión

**Crear un proyecto propio en C#**, con el protocolo de fuentes MIT como referencia y la arquitectura de proceso local + editor web. FreeDock es la principal referencia funcional.

- Código MIT: se puede adaptar si se conserva su aviso de licencia en `THIRD_PARTY_NOTICES.md`.
- Código GPL-3.0: no copiarlo si se quiere publicar reN4 con licencia MIT.
- Código sin licencia clara: no copiarlo.

**Si prefieres resultados inmediatos a un proyecto propio, conviene OpenDeck.** Si C# no es un requisito, portar FreeDock a macOS podría costar menos, pero dependerías de una base Python muy nueva.
