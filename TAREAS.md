# Tablero de tareas

**Solo lo edita el coordinador.** Los agentes leen su tarea aquí e informan al terminar (ver [CLAUDE.md](CLAUDE.md)).

Objetivo de esta etapa: **una app funcional con lo básico de la app oficial**. Teclas con icono y título, páginas y perfiles, acciones habituales (atajos, webs, apps, multiacción, volumen, multimedia y brillo), perillas, franja, GIF e importación de StreamDock, todo configurable desde el navegador.

Estados: `pendiente` · `en curso` · `en revisión` · `integrada` · `bloqueada`. «Probada» significa que el usuario la confirmó en el N4E real.

## Estado actual · 2026-12-27

**Léelo antes de empezar.** Manda sobre el orden que mencionen secciones más antiguas.

- **Ramas:** `main` recibió `develop` el 2026-12-21 ([PR 1](https://github.com/AlvarezElias/reN4E/pull/1)) y el 2026-12-23 ([PR 2](https://github.com/AlvarezElias/reN4E/pull/2)). El 2026-12-24 sumó el [PR 3](https://github.com/AlvarezElias/reN4E/pull/3), el [PR 4](https://github.com/AlvarezElias/reN4E/pull/4) (actualización automática) y el [PR 5](https://github.com/AlvarezElias/reN4E/pull/5) (rediseño) y el [PR 6](https://github.com/AlvarezElias/reN4E/pull/6) (temas de colores). El 2026-12-27 sumó el [PR 7](https://github.com/AlvarezElias/reN4E/pull/7) (imágenes del Mac, T36), instalado ese día (`a086d19`). El 2026-12-28 sumó el [PR 8](https://github.com/AlvarezElias/reN4E/pull/8) (imágenes de internet, T37), también instalado (`d30465f`). **Lo que llega a `main` se instala solo en el Mac del usuario** ([detalle](docs/app-macos.md)). El trabajo sigue en `develop`.
- **Funciona y está probado en el equipo:** teclas, perillas, franja, páginas, controles comunes, orden de las dos filas, volumen con indicador de macOS, brillo del N4E y de la pantalla del Mac, traer al frente una app o recorrer sus ventanas, y GIF (unos 3 s en el equipo y 4 s en la app, estimados por el usuario).
- **App instalada:** T09a a T09c fusionadas en `develop` e instaladas el 2026-12-23. Falta que el usuario confirme el arranque al iniciar sesión.
- **Vista 3D del editor (T33):** fusionada. El usuario la probó el 2026-12-23, en una prueba general.
- **Plantillas (T30):** fusionada. El usuario la probó el 2026-12-23, en una prueba general.
- **Después:** etapas 6 y 7 del [rediseño](docs/rediseno.md), lo que este no absorbe de la [revisión del editor](docs/revision-n4e/plan.md) (parte de su etapa 5) y T25b a T25d.
- **Sin confirmar en el equipo:** estados al tocar y según el sistema (T27a y T27b), silencio del micrófono de la plantilla Escritorio (T31) e iconos animados de Iconify (T28b).
- **Última prueba del proyecto, por decisión del usuario:** suspender y despertar el Mac.
- **Sin prioridad:** las importaciones de StreamDock. El usuario ya migró; no se persiguen las acciones que quedaron sin convertir.
- **Rediseño del editor (T34):** etapas 1 a 5 integradas en `main`. Falta probar la etapa 1 con el N4E. La búsqueda de imágenes unificada que pidió el usuario está completa e instalada con la etapa 5 (T37, Iconify y GIPHY en el mismo campo), sin probar por el usuario.
- **Temas de colores (T35):** integrados en `main` e instalados (`3bf158a`). Lima, Medianoche y Brasa se eligen con el botón «Tema»; Lima viene puesta. Perfiles muestra miniaturas. Quedan criterios sin marcar en [docs/paleta.md](docs/paleta.md) (diálogos, pantallas angostas, Safari y N4E).
- **A revisar:** la sesión de T35 vio en el registro que la perilla 1 (volumen) falló dos veces el 2026-12-24 a las 11:57 por falta del permiso de Accesibilidad. No se sabe si está resuelto.

## Resumen

| ID | Tarea | Agente | Depende de | Estado |
|---|---|---|---|---|
| T00 | Fase 0: protocolo verificado, sonda y respaldo | Coordinador (Opus) | — | integrada |
| T01 | `ReN4.Core`: modelo de perfiles, JSON y validación | Sonnet · medium | — | integrada |
| T02 | `ReN4.Storage`: SQLite, usuarios y preferencias | Sonnet · medium | — | integrada |
| T03 | `ReN4.Rendering`: imágenes de teclas y GIF | Sonnet · medium | — | integrada |
| T04 | `ReN4.Platform.MacOS`: acciones del sistema | Sonnet · **high** | — | integrada |
| T05 | `ReN4.Engine`: motor de ejecución | Sonnet · **high** | T01–T04 | integrada |
| T06 | `ReN4.Host`: API local segura y CLI | Sonnet · medium | T01, T02 | integrada |
| T07 | Importar y exportar: `.ren4` y StreamDock | Sonnet · medium | T01 | integrada |
| T07b | Importador de StreamDock: atajos y rejillas de otros equipos | Sonnet · medium | T07 | integrada |
| T08 | `ReN4.Web`: editor Blazor | Sonnet · medium | T01, T06 | integrada |
| T09 | App de macOS, inicio con sesión y documentación de uso | Coordinador (T09a y T09b) | T05, T06, T08 | integrada, falta confirmar el inicio con la sesión |
| T10 | Verificar con el usuario: deslizamiento, suspensión, regreso a StreamDock, cambio de app activa, permisos de macOS e importación de StreamDock | Coordinador + usuario | T00 | integrada |
| T11 | Pendientes antes de verificar: aprobar vía API, JSON legible, eventos sin equipo, registros, importar desde la CLI y captura en tests | ren4-dev (Sonnet · medium) | T05–T08 | integrada |
| T12 | Errores de la prueba con el equipo: motivo en el registro, registro del motor, cierre con SIGHUP, permisos en `doctor`, `import --dry-run` y lista de perfiles sin equipo | ren4-dev (Sonnet · medium) | T11 | integrada |
| T23 | Importador de StreamDock 2: solo perfiles del N4E, rejilla real, imágenes de StreamDock (`.mbg` y de fábrica), acciones del sistema y elegir qué importar | ren4-dev (Sonnet · **high**) | T07b | integrada |
| T24 | Packs de iconos: importar los `.sdIconPack` y elegir iconos desde el editor | ren4-dev (Sonnet · medium) | T08 | integrada |
| T26 | Iconos desde una fuente pública (Iconify): buscar, elegir y guardar como pack local | ren4-dev (Sonnet · medium) | T24 | integrada |
| T13 | Aprobar al guardar desde el editor | ren4-dev (Sonnet · medium) | T11 | integrada |
| T14 | Perillas y franja comunes a todas las páginas | ren4-dev (Sonnet · medium) | T05, T08 | integrada, probada |
| T25 | Configurar en lenguaje natural: diseño en [docs/configurar-con-ia.md](docs/configurar-con-ia.md), fases T25a–d | Coordinador (Opus) | — | diseño acordado |
| T25a | Configurar con IA desde cualquier chat: catálogo, guía, «Pegar JSON» y CLI | ren4-dev (Sonnet · medium) | T13, T14 | integrada |
| T15+T16 | Indicador de macOS para el volumen y brillo de la pantalla del Mac | ren4-dev (Sonnet · medium) | T05 | integrada, probada |
| T17 | Abrir, enfocar o alternar la visibilidad de una app | Codex | T05 | integrada, probada (traer al frente y recorrer ventanas) |
| T20 | [Revisión del editor](docs/revision-editor.md) y correcciones de foco, historial y avisos | Codex | T17 | integrada |
| T18 | GIF en teclas y zonas, reparto de cuadros y reposo | Codex | T03, T05, T14 | integrada, probada |
| T27a | [Teclas y perillas que cambian al tocar](docs/editor.md#cambiar-al-tocar) | Codex | T14, T18 | integrada, sin confirmar en el N4E |
| T27b | [Estados según el sistema](docs/editor.md#según-el-sistema) | Codex | T27a | integrada, sin confirmar en el N4E |
| T27c | [Estados importados desde StreamDock](docs/formato-streamdock.md#estados-de-teclas-y-perillas) | Codex | T27b, T23 | integrada, sin prioridad contrastar variantes |
| T28a | [Buscar GIF locales y adaptarlos al panel](docs/editor.md#gif-en-teclas-y-zonas) | Codex | T18, T26 | integrada, probada |
| T28b | [Iconos animados de Iconify](docs/editor.md) | Codex | T26, T28a | integrada, sin confirmar en el N4E |
| T30 | [Biblioteca de plantillas](#t30--biblioteca-de-plantillas) en el editor | Coordinador · medium | T07, T31 | integrada, probada en general |
| T31 | [Escritorio, ventanas y micrófono](docs/escritorio.md) | Codex | T14, T17, T27b | integrada, falta confirmar el micrófono |
| T32a | [Proteger el borrador durante el guardado](docs/revision-n4e/plan.md) | ren4-dev · high | T08, T13 | integrada |
| T33 | [Vista 3D del N4E](docs/editor.md#vista-3d) y estado de sus puertos | Coordinador | T08 | integrada, probada en general |
| T34 | [Rediseño del editor](docs/rediseno.md) | ren4-ux y ren4-motion (planean) | — | en curso: etapas 1 a 5 integradas (la 5 es T37, en `main`); faltan la 6 y la 7 |
| T35 | [Paleta de colores del editor](docs/paleta.md) | ren4-ux y ren4-motion (Opus · medium) | T34 | integrada, falta probar con el N4E |
| T36 | [Imágenes del Mac](#t36--imágenes-del-mac-t34-etapa-4): un solo buscador, subir, arrastrar y pegar | ren4-dev (Sonnet · high) | T34 | integrada, sin probar por el usuario |
| T37 | [Imágenes de internet](#t37--imágenes-de-internet-t34-etapa-5): Iconify y GIPHY en el mismo campo | ren4-dev (Sonnet · high) | T36 | integrada, sin probar por el usuario |
| T38 | [Índice de atajos comunes](#t38--índice-de-atajos-comunes) en el buscador de acciones y letra más grande | ren4-dev (Sonnet · medium) | T34 | integrada e instalada, sin probar por el usuario |
| T39 | [Buscador de iconos que entiende lo que se escribe](#t39--buscador-de-iconos-que-entiende-lo-que-se-escribe): errores de tipeo, español, sinónimos, ideas agrupadas, menos repetidos y cuadrícula compacta | ren4-dev (Sonnet · high) | T37 | integrada, sin probar por el usuario |
| T40 | [Arrastrar y soltar, y menú de clic derecho](#t40--arrastrar-y-soltar-y-menú-de-clic-derecho) en teclas, perillas y pestañas | ren4-dev (Sonnet · high) | T39 | integrada, sin probar por el usuario |

Olas: **1** = T01–T04 en paralelo · **2** = T05–T07 · **3** = T08. Desde aquí, una tarea a la vez sobre la rama `develop` (receta: `.claude/skills/ren4-orquestar`): **T11 → T10 (con T12 en paralelo) → T09**.

## Registro

| Fecha | Evento |
|---|---|
| 2026-12-03 | T00 integrada: N4E verificado, 63 cuadros/s y 20 de 20 reconexiones. Paquetes aprobados descargados en la caché. |
| 2026-12-03 | Ola 1 lanzada: T01–T04 en paralelo, cada agente en su propio worktree. |
| 2026-12-03 | T03 integrada (`857f681`): 46 tests. Pendiente del coordinador: verificar a la vista la fuente del sistema en el N4E. |
| 2026-12-03 | T02 integrada (`2afad92`): 49 tests. Nota para T05/T06: llamar `EnsureOwner` antes de `UserContext.Resolve`; en tests, `Ren4Database.ReleaseConnections()` antes de borrar carpetas. |
| 2026-12-03 | T01 integrada (`77a6588`): 162 tests. Nombres de campos: `hotkey.keys`, `media.command`, `audio.mute.mode`, `shortcut.run.name`, `applescript.script`, `page.goto.page`, `profile.switch.profile`. Un `type` desconocido es un aviso y cuenta como sensible. Las propiedades desconocidas de objetos conocidos se descartan (se puede sumar `[JsonExtensionData]` más adelante). |
| 2026-12-03 | Coordinador: contrato `IDeckRuntime` y `ApprovalKey` en `ReN4.Core/Runtime` (`64e5fb8`), y formato de StreamDock en [docs/formato-streamdock.md](docs/formato-streamdock.md). Ola 2 lanzada: T06 y T07. T05 espera a T04. |
| 2026-12-03 | T04 integrada (`a6db898`): 308 tests y 10 manuales omitidos. `FrontmostApp` usa `lsappinfo` (`CGWindowList` dio resultados erróneos). Pendiente con el usuario (T10): el cambio entre dos apps, la Accesibilidad concedida (atajos y multimedia) y la automatización de Terminal. `AppLauncher.OpenFile` rechaza archivos ejecutables. Ola 2 completa: T05 lanzada. |
| 2026-12-03 | T07 integrada (`84be6e6`): 94 tests. Prueba del coordinador sobre una copia temporal del respaldo: 63 perfiles importados, todos válidos al recargarlos. Pero hay 898 acciones no soportadas, por dos causas: 282 atajos con `NativeCode` −1 (la tecla está en `VKeyCode`) y 356 teclas de perfiles hechos para rejillas más grandes. Se abre T07b. |
| 2026-12-03 | T07b integrada (`7d562f4`): 106 tests en Interchange. Segunda prueba sobre el respaldo:
| 2026-12-27 | T36 (etapa 4 de T34) especificada y lanzada, a pedido del usuario. |
| 2026-12-27 | T36 integrada en `develop` (`624f2eb`): 2 438 tests, 2 426 pasan y 12 manuales omitidos. La revisión con Opus pidió una ronda: tres casos en los que una copia en curso caía donde no debía (guardar un GIF de GIPHY, quitar un aspecto e intercambiar teclas). Probada en el navegador con datos temporales y sin equipo. Sin probar: arrastrar desde Finder y ⌘V reales, elegir en Iconify y GIPHY con red, Safari y VoiceOver. Menores pendientes: el icono de Iconify espera a que se recargue la lista de packs, y esa recarga vuelve a la primera página. |
| 2026-12-27 | T37 (etapa 5 de T34) especificada y lanzada. Incluye los menores pendientes de T36. |
| 2026-12-27 | T37 integrada en `develop` (`923c9b0`): 2 494 tests, 2 482 pasan y 12 manuales omitidos. La revisión con Opus pidió dos rondas, las dos por las miniaturas quietas: un GIF armado dejaba el host calculando durante segundos o minutos. Probada en el navegador con proveedores simulados, sin red ni equipo. Sin probar: guardar la clave de GIPHY desde el formulario y con archivo `.key` (por eso queda sin marcar un criterio), «Cancelar» con clic, Iconify y GIPHY reales, los `line-md` reales, Safari, VoiceOver, arrastre desde Finder, ⌘V y el movimiento reducido de macOS. Pendientes: `PanelAnimation.cs` pregunta `codec.FrameCount` sin contar antes (mismo costo cuadrático en el camino del equipo, anterior a T37); el aviso fijo de abajo puede tapar celdas, incluida la enfocada; «No hay nada en tu Mac…» sigue a la vista después de buscar en internet; una sugerencia común apaga «Solo animados» y una animada lo prende. Con la máquina muy cargada fallan a veces tests de tiempos que no son de T37 (`ProcessRunnerTests`, `AudioControlTests`, `OfflineWatchTests`); solos pasan. |
| 2026-12-27 | T36 en `main` por el PR 7 e instalada por la actualización automática a las 21:25 (`a086d19`). |
| 2026-12-27 | Corregido el pendiente de T37 en `PanelAnimation.cs` (`c466079`): el equipo cuenta los cuadros antes de preguntar al códec, y un archivo armado pasa de 20 s a unos 0,1 s. 2 496 tests en una corrida: 2 484 pasan y 12 manuales omitidos. Sin probar en el N4E. |
| 2026-12-28 | T38 especificada y lanzada. El usuario quiso hacer zoom con una perilla: el buscador no encontró «zoom», «restablecer» ni «display», y tardó más de 5 minutos. |
| 2026-12-28 | T38 integrada en `develop` (`2d4a602`): 2 575 tests, 2 563 pasan y 12 manuales omitidos. La revisión pidió una ronda: una combinación se ponía primera al buscar «canción» y Enter reescribía tres gestos. Se corrigió además que las flechas perdían las marcas fn y teclado numérico, que los atajos de escritorios y Mission Control suelen exigir. Sin probar en el Mac: ningún atajo del índice, en especial los de Control y flechas. |
| 2026-12-28 | T39 especificada y lanzada, con la maqueta aprobada por el usuario. |
| 2026-12-28 | T39 integrada en `develop` (`499b83e`): 2 757 tests, 2 745 pasan y 12 manuales omitidos. La revisión con Opus pidió una ronda: la corrección cambiaba palabras válidas («guitar» daba «Borrar») y, con la caché llena, algunos grupos salían a medias. El coordinador la probó contra Iconify real en una copia temporal: «fast foward» muestra tres grupos, la primera búsqueda en frío tarda unos 5–8 s y «Buscar en todas las colecciones», unos 8 s. Pendientes: quedan correcciones raras en español («cuatro» → cuadrado, «camino» → dado), que se avisan y tienen «Buscar lo que escribí»; con red lenta, ampliar a todas las colecciones puede pasar el plazo de 20 s. Sin probar: VoiceOver, Safari y «Solo animados» con Iconify real. |
| 2026-12-28 | T39 en `main` por el PR 10 (`f5ad0fa`) e instalada en el Mac con `auto-update.sh now` a las 20:43. |
| 2026-12-28 | T40 anotada a pedido del usuario, con [maqueta](docs/arrastre-maqueta.html). Se lanza cuando elija las dos opciones pendientes. |
| 2026-12-28 | El usuario aprobó la maqueta: intercambiar y quedarse en la página. T40 lanzada. |
| 2026-12-28 | T40 integrada en `develop` (`ef887e2`): 2 852 tests, 2 840 pasan y 12 manuales omitidos. La revisión pidió una ronda: ⌘V y ⌘D reemplazaban o duplicaban teclas mientras se grababa un atajo, y ⌘V dejaba de pegar imágenes en el selector. Se corrigió además que los atajos no funcionaban tras elegir con el ratón en la vista 3D. Probada en el navegador con datos temporales y sin equipo. Una perilla común llevada a una página que usa otra en su lugar se copia solo ahí o se rechaza, para no tapar ni borrar nada. Sin probar: la tecla ⌥ física, Safari, VoiceOver, «Probar ahora» desde el menú, soltar un archivo en el selector y el N4E. Pendiente menor: el candado de una acción sin aprobar puede quedar en su lugar anterior hasta guardar. |
  - Acciones: 849 convertidas (antes 244), 48 con aviso, 450 no soportadas y 48 ignoradas. Los 63 perfiles cargan sin errores.
  - Lo que queda son sobre todo complementos y acciones del sistema sin equivalente.
  - `profile.rotate`: 65 de 94 no tienen `ProfileUUID` (¿"siguiente perfil"? reN4 no tiene esa acción) y 29 apuntan a perfiles que no están en el respaldo. Para T10. |
| 2026-12-03 | T06 integrada (`266701b`): 177 tests. En total, 870 tests pasan. Prueba manual del coordinador: `validate` responde; `run` escucha solo en 127.0.0.1; responde 421, 401 y 403 donde corresponde; crea `host.json` con permisos `0600` y lo borra al salir. Para conectar el motor: `HostOptions.RuntimeFactory`. Pendientes menores:
  - `ren4 approve` escribe directo en SQLite: si `run` está activo, el motor no se entera hasta recargar. Debería pasar por la API.
  - El JSON escapa tildes (`\u00F3`). Es válido, pero conviene un codificador más relajado para el editor.
  - `style-src 'unsafe-inline'`: revisar en T08. |
| 2026-12-03 | T05 integrada (`706228a`): 166 tests. El coordinador conectó el motor a `ren4 run` con `EngineRuntime` (`cf3273b`), que también arranca `FrontmostApp`: nadie lo arrancaba. `--offline` corre sin el equipo. En total, 1 036 tests pasan. |
| 2026-12-03 | **Primera prueba completa con el N4E**:
  - `ren4 run` se conecta y lee el modelo, el número de serie y el firmware 01.007.
  - Activa un perfil y lo cambia desde la API.
  - Restaura el perfil elegido al reiniciar y detecta la app activa.
  - Al cerrar, devuelve el equipo y borra `host.json`.
  - Falta la verificación visual y de teclas junto al usuario. |
| 2026-12-03 | T08 integrada: editor Blazor servido por `ren4 run` en `/`. 152 tests en Web y 194 en Host (importar, exportar y duplicar). En total, 1 205 tests pasan. CSP sin `'unsafe-inline'`; `base-uri` pasó a `'self'` porque Blazor lo necesita. Pendiente:
  - el aviso de archivo cambiado fuera del editor no apareció en modo `--offline` (no llegan eventos `profile`);
  - "Probar" no se ejercitó;
  - falta medir el arranque en Release;
  - prueba manual del editor junto al usuario. |
| 2026-12-03 | Nueva forma de trabajo: rama de integración `develop`, agentes `ren4-dev` y `ren4-reviewer` en `.claude/agents/` y receta del coordinador en `.claude/skills/ren4-orquestar`. `main` recibe `develop` solo cuando el usuario lo pide. T11 lanzada. |
| 2026-12-03 | T11 integrada en `develop` (`7a59080`): 1 424 tests (1 414 pasan y 10 manuales omitidos). La revisión con Opus encontró un bloqueante: cada `ren4 approve` dejaba abierta una sesión de 12 h, y al llegar a 64 se perdía la del editor. Se corrigió con `DELETE /api/session`, junto con 8 arreglos menores. Pendientes:
  - `ren4 import --dry-run` crea `ren4.db` y las carpetas del usuario si no existen;
  - el registro del motor (`EngineRuntime` → `Console.Out`) todavía no va al archivo;
  - con `--offline`, `StatusChangedEvent` no se emite cuando cambia la lista de perfiles. |
| 2026-12-07 | Repositorio en GitHub: `AlvarezElias/reN4E`, con `main` y `develop` (SHA-1). README con cómo ejecutar `ren4`, primeros pasos e instalación pendiente (`639abdd`, `02b2194`). |
| 2026-12-07 | **T10, primera vuelta con el usuario** (perfil "verificacion", `ren4 run` desde Terminal.app). Detalle en la sección T10. Corregido en `develop` a partir de lo que encontró:
  - botón "Activar en el equipo" arriba en el editor (`7ab572f`);
  - el permiso se llama "Device Control and Data Access" en macOS 27, y hay que reiniciar `ren4` después de darlo (`5bc4100`);
  - perfil siguiente y anterior, toque de zona igual a presionar la perilla y nivel de volumen o brillo en la franja (`f1d0eed`); el importador de StreamDock usa perfil siguiente para los `profile.rotate` sin `ProfileUUID`;
  - documentación (`c02a217`).
  - Errores encontrados que pasan a T12: `ren4 doctor` no revisa permisos, el registro no dice por qué falló una acción, y al cerrar la pestaña de Terminal `ren4` muere sin cerrar bien (no maneja SIGHUP). |
| 2026-12-13 | Estado de `develop` (`c02a217`): 1 430 tests, 1 420 pasan y 10 manuales omitidos. T12 especificada para correr en paralelo con lo que falta de T10. |
| 2026-12-13 | Coordinador: los dos tests de "Probar acción" en `CommandTests` fallaban de vez en cuando porque leían el evento antes de que el motor lo emitiera (`2f506c8`). |
| 2026-12-13 | T12 integrada en `develop` (`ce6e857`): 1 460 tests, 1 450 pasan y 10 manuales omitidos. La revisión con Opus encontró un bloqueante: el motivo de una URL que no se pudo abrir repetía la salida de `open`, que puede traer la URL con su token, y ahora llegaba al registro. Se corrigió junto con 5 menores del cierre y del simulacro. El coordinador corrigió además una carrera: el runtime sin equipo cerraba sin esperar la recarga en curso (`17a2150`), y con eso un test de `OfflineWatchTests` fallaba 3 de cada 12 corridas. Pendientes:
  - `RunFile.IsProcessAlive` solo mira si el PID existe: si otro proceso lo reutiliza tras un cierre brusco, `ren4 run` no arranca;
  - con una base ya existente, `import --dry-run` la abre y puede migrarla;
  - para T10: cerrar la pestaña de Terminal con `ren4` en marcha y `ren4 doctor` con los permisos. |
| 2026-12-13 | T10, segunda vuelta con el usuario (detalle en la sección T10). El usuario pidió un plan de mejoras: T13 a T20 en "Próximas". |
| 2026-12-14 | **T10: el usuario importó su carpeta real de StreamDock desde el editor.** Se importaron 62 perfiles con decenas de avisos cada uno. El coordinador analizó la carpeta (solo lectura) y encontró:
  - solo 3 de 63 perfiles son del N4E: `DeviceUUID` es el **tipo de equipo** (`MBox-N4E`, `K1ProUS`, `XL`…), y el resto son perfiles de fábrica que StreamDock crea para 15 modelos;
  - en el N4E la rejilla es 5×3: la fila `y=0` son las perillas y las filas 1 y 2, las teclas. El importador lo tomaba como un equipo de 15 teclas y lo repartía en 2 páginas;
  - los `.mbg` son GIF disfrazados y se pueden decodificar (80 de 80);
  - las imágenes `Images/siri/action` y similares son de los complementos que trae StreamDock.app;
  - `system.openApps` guarda el catálogo entero de apps instaladas y el índice de la elegida: el importador armaba una secuencia que **abría unas 100 apps** con una sola tecla;
  - un atajo en una perilla usa sus 3 casillas como girar a la izquierda, girar a la derecha y presionar.
  Todo esto está en [docs/formato-streamdock.md](docs/formato-streamdock.md). El usuario pidió llegar a la paridad con StreamDock en teclas, perillas y packs de iconos (sin integraciones como OBS por ahora). Se especifican T23 y T24, en paralelo: solo comparten archivos de DTO y del cliente de la API, con cambios que se suman. |
| 2026-12-14 | T24 integrada en `develop`: 1 492 tests, 1 482 pasan y 10 manuales omitidos. La revisión con Opus encontró un bloqueante: un FIFO dentro del pack colgaba la importación para siempre y, con el semáforo tomado, también las siguientes. Se corrigió junto con 7 menores: copia con un solo handle, id con `..`, licencia servida como imagen, borrado concurrente, restos `.tmp` y `.old`, informe en el selector y columnas de la rejilla. El coordinador corrigió además una carrera del WebSocket de eventos: cancelar un envío en curso abortaba el socket, y el test fallaba 1 de cada 3 veces. Pendientes:
  - releer `icons.json` en cada búsqueda y `no-store` en las miniaturas (rendimiento);
  - el editor no tiene botón para quitar un pack;
  - `OfflineWatchTests.Lo_que_guarda_el_propio_editor_no_se_anuncia_dos_veces` falló 1 de 10 veces con la máquina cargada: espera fija de 1 s;
  - para T10: importar los packs reales y elegir un icono. |
| 2026-12-14 | T23 integrada en `develop` (`2aaecc2`): 1 717 tests, 1 707 pasan y 10 manuales omitidos. La revisión con Opus encontró dos bloqueantes: un FIFO o un archivo vacío colgaban la importación, y un enlace en `Images`, `profiles` o `manifest.json` dejaba importar cualquier archivo del usuario. Se corrigieron junto con los menores.
  - **Prueba del coordinador** con una copia de la carpeta real, también corregida en la misma vuelta:
    - `profile.rotate` con `ProfileUUID` vacío;
    - se preseleccionan los equipos conectados según `StreamDockConfig.plist`, no toda la familia N4;
    - títulos en español desde el `es.json` de cada complemento;
    - rutas de imágenes de otra copia de la carpeta.
  - **Resultado:** "Elaias" queda completo, con 10 teclas e iconos y 4 perillas (volumen con silencio, brillo de la pantalla pendiente de T16, brillo del N4E y páginas). OBS trae sus 3 páginas, con las teclas de OBS como no soportadas. Por defecto se importan 7 perfiles: los 3 del N4E y 4 de un M18 y un 293S que el plist registra como conectados.
  - **Pendientes:**
    - confirmar a la vista el orden de las filas (`N4KeyRowsSwapped`);
    - con `replace` pueden quedar assets huérfanos, y un fallo justo a mitad de un perfil puede mezclar assets;
    - la ventana sin bloqueo entre el respaldo y la escritura;
    - `ConcurrencyTests` del motor falla a veces con toda la solución en paralelo y pasa 5 de 5 solo: tiempos ajustados bajo carga. |
| 2026-12-16 | T10 cerrada con el usuario. La importación real de StreamDock funciona: las teclas que trajo andan. Las dos que no andan son esperables: la perilla 2 es el brillo de la pantalla del Mac (T16), y el registro lo explica ("no se reconoce en esta versión"); la perilla 4 cambia de página en un perfil de una sola página. "Activar en el equipo" funciona. Tocar una zona sin acción propia hace lo de presionar su perilla: en volumen muestra el nivel y silencia. Queda para el final del plan: dormir y despertar el Mac. El usuario no tiene packs de iconos, y pide buscarlos y descargarlos desde una fuente pública (T26). Además fija un objetivo: configurar el equipo en lenguaje natural, sin aprender la herramienta (T25). |
| 2026-12-16 | Lanzadas T26, T13 y T14 en paralelo (ren4-dev con Sonnet · medium), cada una en su worktree. El usuario sube la prioridad de T26. El coordinador diseña T25 en [docs/configurar-con-ia.md](docs/configurar-con-ia.md). |
| 2026-12-16 | T13 integrada en `develop` (`9a6c48c`): 1 743 tests, 1 733 pasan y 10 manuales omitidos. La revisión con Opus pidió dos rondas. Primera: «reemplazar tras un conflicto» aprobaba una pendiente editada a mano, y borrar-guardar-deshacer-guardar (o copiar y pegar en dos guardados) aprobaba una importada; se corrigió comparando también con el historial. Segunda: si el archivo lo había escrito el importador, deshacer daba los mismos bytes y la entrada vieja del historial se saltaba por revisión; lo corrigió el coordinador saltando solo la entrada nueva por id, y el editor vacía el portapapeles al recargar. El registro ya no guarda comandos ni URL. Límites documentados en `docs/api-local.md`: historial de 50 versiones, importar y editar a mano no agregan entradas, y editar una secuencia pendiente la aprueba entera. |
| 2026-12-16 | T26 integrada en `develop` (`62b483d`): 1 863 tests, 1 853 pasan y 10 manuales omitidos. Ningún test sale a la red. La revisión con Opus encontró tres bloqueantes: un corte de conexión a mitad de la lectura daba 500, un SVG con miles de `<g>` anidados costaba segundos de CPU por icono en cada búsqueda, y guardar podía escribir dentro de un pack importado con el id `iconify-<prefijo>`. Se corrigieron junto con los textos de la licencia (sin saltos de línea ni caracteres de formato), los errores de disco sin la ruta del usuario y un plazo total de 20 s por búsqueda. Pendientes:
  - `left`/`top` del icono y `rotate`/`hFlip`/`vFlip` propios se ignoran (aspecto, no seguridad); atributos desconocidos como `display="none"` se ignoran;
  - el handler de red de producción no se libera al cerrar el host;
  - para el usuario: probar la pestaña "En internet" del selector de iconos (aspecto, teclado y miniaturas) con conexión real. |
| 2026-12-16 | T14 integrada en `develop` (`8a16541`): 1 942 tests, 1 932 pasan y 10 manuales omitidos, con T13 y T26 ya fusionadas. La revisión con Opus la aprobó sin bloqueantes. Antes de fusionar se corrigió que "Usar en todas las páginas" pisaba sin aviso una perilla común existente: ahora hay "Usar la común" y "Reemplazar la común con esta", con confirmación. El coordinador sumó un test de T13 con T14: una perilla común escrita en el editor se aprueba al guardar, y una importada no. Pendientes:
  - `ActionTests.Sequence_runs_steps_in_order_and_waits_for_delays_on_the_clock` falla a veces con la máquina cargada (carrera entre el reloj falso y el temporizador de la espera); viene de antes de T14;
  - detalles del editor: `IssueIndex` muestra rutas crudas como `/knobs/7`; "Ver en la réplica" de una común redefinida muestra la de la página;
  - el importador solo sube controles que están en todas las páginas: el perfil de prueba con la página 2 sin perillas se arregla en el editor con "Usar en todas las páginas";
  - para el usuario: ver en el editor los botones de controles comunes y la marca "común", y probar en el equipo una perilla común y el cambio de página que da la vuelta. |
| 2026-12-16 | Lanzadas T25a y T15+T16 en paralelo (ren4-dev con Sonnet · medium). T15 y T16 van juntas porque comparten las teclas de sistema de `MediaKeys`. |
| 2026-12-16 | T15+T16 integradas (`028a8bf`, `4d439c2`, `d3b5222`). Se rechaza el paso de brillo cero y se evita invertir el silencio si el estado es desconocido. Pendiente en el Mac y el N4E reales — probar indicador de volumen y silencio, brillo y nivel en la zona, y reimportar la perilla de brillo de StreamDock. |
| 2026-12-16 | T25a integrada. Catálogo de 22 acciones, [guía](docs/guia-para-ia.md), editor, API y CLI. Compilación sin advertencias. De 2 048 pruebas, 2 036 pasan y 12 manuales se omiten. En Chrome con datos temporales y `--offline` se verificaron el diálogo, los errores, la réplica, el guardado y el reemplazo con respaldo. Se simuló el portapapeles. Siguen T17, T20 y T18. |
| 2026-12-16 | T17 integrada. `app.open` admite `toggle: true`. StreamDock mantiene el enfoque normal. Se verificó el guardado en Chrome y se probaron las decisiones de foco con dobles. Pendiente en el Mac real — pulsar tres veces para abrir, ocultar y volver a mostrar la misma app. |
| 2026-12-16 | T20 revisada en Chrome con datos temporales. Compilación sin advertencias. De 2 058 pruebas, 2 046 pasan y 12 manuales se omiten. T20a–e quedan priorizadas en el informe. La siguiente tarea del plan original es T18. |
| 2026-12-17 | Selector de apps instaladas de T25c integrado para teclas y activación automática, con consentimiento por usuario y revocación. T20d y T26 avanzan con «Buscar iconos», búsqueda general y términos frecuentes en español. Compilación sin advertencias, 2 057 pruebas pasan y 12 manuales omitidas. Chrome con apps ficticias e Iconify simulado. Pendiente verificar los resultados reales en el Mac del usuario. |
| 2026-12-17 | T18 integrada. Compilación sin advertencias, 2 061 pruebas pasan y 12 manuales se omiten. CoreGraphics detectó la pantalla encendida. En el simulador Debug, diez teclas y cuatro zonas con el mismo GIF de dos cuadros de 100 ms cada uno dieron 360 actualizaciones en seis segundos y 2,72 % de CPU de un núcleo. En otros seis segundos con reposo simulado hubo cero actualizaciones y 0,09 %. Medición puntual sin USB, tras calentar el motor. Falta la [prueba física](docs/editor.md#gif-en-teclas-y-zonas). |
| 2026-12-17 | T27a integrada. Compilación sin advertencias. Pasan 2 075 pruebas y se omiten 12 manuales. En Chrome offline se verificaron la réplica, las perillas comunes, edición y recarga, y que un atajo importado en el segundo estado siga pendiente al moverlo y guardar. Pendiente confirmar en el N4E la pulsación, la zona y los GIF. |
| 2026-12-17 | T27b integrada. Silencio, app al frente, app abierta y reproducción en Música o Spotify. Compilación sin advertencias, 2 091 pruebas pasan y 12 manuales omitidas. Chrome con lista simulada y perfiles temporales. Pendiente probar con el N4E, las apps reales y los permisos de Automatización de cada reproductor. |
| 2026-12-17 | T27c integrada para formatos reconocibles. Compilación sin advertencias. Pasan 2 106 pruebas y se omiten 12 manuales. En Chrome offline se verificaron un perfil ficticio con dos atajos pendientes y el [ejemplo de estados](examples/profiles/estados/profile.json) desde Pegar JSON. Queda contrastar las variantes con exportaciones reales y probar el N4E. |
| 2026-12-18 | T28a integrada. Compilación sin advertencias. Pasan 2 113 pruebas y se omiten 12 manuales. En Chrome sin conexión se verificó la búsqueda sin tildes, la copia de un GIF de un pack temporal, su reutilización en una zona y el guardado del perfil. |
| 2026-12-18 | GIPHY en línea y T28b integradas. Compilación sin advertencias. Pasan 2 123 pruebas y se omiten 12 manuales. Chrome guardó una referencia de GIPHY con respuestas simuladas y WebP animados de Iconify real para «anillo» y «casa». Pendiente probar la clave en el Llavero y la reproducción en el N4E. |
| 2026-12-18 | GIPHY con clave beta en usuario temporal. Alta y borrado de la clave en el Llavero, 24 resultados y vista previa real en Chrome. Queda probar la reproducción en el panel. |
| 2026-12-18 | T31 integrada. Importación del paquete y tres páginas verificadas en Chrome. Pasan 2 133 pruebas y se omiten 12 manuales. El micrófono predeterminado admite silencio según la consulta de capacidades. No se modificó el audio. |
| 2026-12-17 | [Evaluación de un segundo editor en SwiftUI](docs/editor-swiftui.md). Propuesta sin iniciar, con host C# compartido. |
| 2026-12-20 | T32a en curso. Primera etapa de la revisión del editor N4E. |
| 2026-12-20 | T32a integrada en `ec254fc`. Pasaron 2.139 pruebas y se omitieron 12 manuales. Sigue la confirmación de perfil y página en el N4E. |
| 2026-12-21 | Etapas 2 a 4 de la revisión del editor integradas (`16eb093`): confirmar la página activa, mostrar los giros y vista previa y cancelación de GIF. 2.159 pruebas pasan y 12 manuales se omiten. |
| 2026-12-21 | `develop` pasa a `main` con el [PR 1](https://github.com/AlvarezElias/reN4E/pull/1) (`3172a2d`). |
| 2026-12-21 | **Prueba del usuario en el N4E:** GIF (unos 3 s en el equipo y 4 s en la app, a ojo; no se midió con `REN4_TRACE_GIF`), brillo, volumen con indicador, brillo de la pantalla del Mac, cambio de página, perillas comunes, orden de filas, traer al frente una app y recorrer sus ventanas. Ocultar no se probó ni es un objetivo. No se probó la suspensión: queda como última prueba del proyecto. Pide seguir con T09. |
| 2026-12-21 | T09a y T09b construidas en la rama `feature/t09-app`, sin fusionar. La app armada y firmada sirve el editor sin el .NET del sistema (probado con `--offline` y datos temporales). Se corrige de paso que un PID reutilizado impidiera arrancar (pendiente de T12). Falta: revisión con Opus, instalarla, dar los permisos y confirmar el arranque al iniciar sesión. |
| 2026-12-23 | T09 y T33 fusionadas en `develop` (`54d05cf`, `061e8fa`): 2.182 tests, app instalada con la misma firma. Corregido el test intermitente del motor (`affa31f`): los tests adelantaban el reloj falso antes de que la acción armara su temporizador. T30 especificada. |
| 2026-12-23 | T30 fusionada en `develop` (`06499b2`): 2.203 tests, 12 manuales omitidos. Galería con vista 3D o plana, copia editable, plantillas propias y avisos de apps y aprobaciones. Al copiar se rechazan los enlaces que salen de la carpeta de la plantilla. Pendiente para T10: usar una plantilla con el N4E conectado. Más plantillas incluidas: T19. |
| 2026-12-23 | **Prueba del usuario:** la app instalada, la vista 3D y las plantillas funcionan «bastante bien», sin detalle por control. `develop` pasa a `main` con el [PR 2](https://github.com/AlvarezElias/reN4E/pull/2) (`d0b7388`). Siguen sin confirmar el arranque al iniciar sesión y el silencio del micrófono (T31). |
| 2026-12-24 | T34 anotada. Fusionada `feature/dreamy-edison-23dbd8`: repetía el arreglo de `0c569a3` y solo sumó una comprobación. Pasaron 2.203 tests y se omitieron 12 manuales. |
| 2026-12-24 | Etapas 1 a 3 de T34 fusionadas en `main` con la actualización automática (PR 3 a 5) e instaladas, según su sesión; los permisos se conservaron. Abierta T35 (paleta) en una sesión aparte. |
| 2026-12-24 | T35 fusionada en `main` (PR 6, `3bf158a`) e instalada; según su sesión, los tests pasaron antes de instalar y el N4E volvió a conectar. Falta probar teclas y perillas. |
| 2026-12-28 | T37 y el arreglo de los GIF armados en `main` por el PR 8, instalados por la actualización automática (`d30465f`). |
| 2026-12-28 | T38 en `main` por el PR 9 e instalada (`8ea07bc`). |

---

## T09a y T09b · App instalada que se ejecuta siempre · *high*

**Pedido del usuario (2026-12-21):** usar reN4 sin una terminal abierta; que arranque solo y que se pueda buscar y abrir como una app instalada. Preguntó por Docker: **no sirve aquí**, porque en macOS los contenedores corren en una máquina virtual Linux sin acceso al USB HID ni a las APIs de macOS que usan las acciones.

**Alcance:** `src/ReN4.Host/` (`Service/`, `Cli/`, `Program.cs`), `tools/macos/`, `tests/ReN4.Host.Tests/`, `README.md` y `docs/app-macos.md`.

1. `ren4.app` autocontenida para Apple Silicon, instalada en `~/Applications`, con `LSUIElement` y el texto de permiso de Automatización.
2. `ren4 service install | uninstall | start | stop | status`, con un LaunchAgent de la sesión que arranca al iniciar sesión y reinicia tras un cierre inesperado.
3. Abrir la app (Spotlight o Finder) pone en marcha el servicio si hace falta y abre el editor.
4. Script `tools/macos/build-app.sh` que compila, arma, firma (identidad configurable) e instala. Sin paquetes nuevos.

**Aceptación:** build sin warnings y tests en verde; los tests no llaman a `launchctl` ni escriben fuera de carpetas temporales. La app armada arranca sin el .NET del sistema. Falta después: que el usuario dé los permisos a `ren4.app` y confirme el arranque al iniciar sesión.

T09c (icono en la barra de menús) y T09d (guía de uso) quedan aparte.

---

## T30 · Biblioteca de plantillas

**Pedido:** empezar un perfil desde una plantilla que se ve antes de usarla, y guardar perfiles propios como plantilla.

**Alcance:** `src/ReN4.Interchange/`, `src/ReN4.Host/` (`Api/`, `Profiles/`), `src/ReN4.Storage/DataPaths.cs`, `src/ReN4.Web/`, sus tests y `docs/`.

1. **Plantillas incluidas.** Empieza con [Escritorio](examples/escritorio.ren4), embebida en `ren4` para que viaje igual en `dotnet` y en la app firmada. Son de solo lectura.
2. **Plantillas propias.** Una carpeta por plantilla en `users/<id>/templates/`. «Guardar como plantilla» copia el perfil y solo las imágenes que usa. Nunca lleva aprobaciones, historial ni apps que lo activan. Los valores de las variables y del entorno de los comandos se guardan vacíos, porque pueden ser claves, salvo que el usuario marque que quiere incluirlos. Eliminar mueve la carpeta a `backups/`.
3. **Galería en `/plantillas`.** Muestra la plantilla en la vista 3D o plana, cambia de página y explica qué hace cada control al elegirlo. No envía nada al equipo.
4. **Copia editable.** Pide un nombre, deriva el id sin reemplazar nada y abre el editor. Las referencias de la plantilla a sí misma apuntan a la copia. Nada queda aprobado por crearla.
5. **Avisos antes de crear.** Lista las acciones sensibles con su estado y las apps que no se encontraron. Las apps se comprueban solo si el usuario ya aceptó que reN4 lea la lista de instaladas (T25); si no, se ofrece activarlo.

**Aceptación:** build sin warnings y tests en verde. Los tests cubren: la plantilla incluida es válida y trae sus imágenes, crear no aprueba ni reemplaza, las rutas de imágenes no salen de la plantilla, las propias no contienen valores privados y no se leen apps sin permiso. Prueba en el navegador con carpeta temporal: elegir, crear, guardar una propia y eliminarla, con teclado, en tema claro y oscuro y en ancho de teléfono.

Quedan aparte más plantillas incluidas (T19) y cambiar una app desde la galería.

## T32a · Proteger el borrador durante el guardado

**Alcance** en `src/ReN4.Web/Editing/{ProfileSession,EditorState}.cs` y `tests/ReN4.Web.Tests/SessionAndLiveTests.cs`. Ver el [P0](docs/revision-n4e/README.md).

1. Capturar la versión enviada antes de esperar la respuesta y separar las ediciones posteriores en el historial.
2. Asociar la revisión confirmada a esa versión y conservar el borrador visible.
3. Simular respuestas demoradas de éxito, error y conflicto sin depender de tiempos reales.

**Aceptación** al enviar A y seguir escribiendo B en el mismo campo, confirmar A deja B pendiente. Deshacer vuelve a A limpia y rehacer recupera B pendiente. Error y conflicto conservan la versión guardada anterior y el borrador.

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

## Contrato común de la ola 2

Ya está en `main`, en `src/ReN4.Core/Runtime/` (no lo modifiques; si necesitas un cambio, explícalo en el informe):

- `IDeckRuntime`: estado, eventos en vivo y comandos (cambiar usuario, activar perfil o página, recargar, brillo y probar una acción). **T05 lo implementa; T06 lo consume.**
- DTO `RuntimeStatus`, `RuntimeEvent` (discriminador `kind`) y `RuntimeCommandResult`, que se serializan con `RuntimeJsonContext`.
- Los controles se nombran como su ruta dentro de la página: `keys/1,2`, `knobs/3`, `strip/zones/4` y `strip`.
- `ApprovalKey.Compute(acción, variables)`: hash que se guarda en `approvals` de Storage. Motor y host **deben** usar esta función.

## T05 · `ReN4.Engine`: motor de ejecución · *high*

**Alcance:** `src/ReN4.Engine/`, `tests/ReN4.Engine.Tests/`. Depende de Core, Device, Rendering, Storage y Platform.MacOS. **No toca `ReN4.Host`**: el coordinador lo conecta después.

1. **`DeckEngine : IDeckRuntime`**, que es el único dueño del equipo.
2. **Equipo detrás de una interfaz** `IDeckDevice` (imagen por tecla o zona, brillo, borrar, eventos de entrada y pérdida), con dos implementaciones:
   - un adaptador sobre `N4Device`;
   - `SimulatedDeck` para tests, que registra lo dibujado y permite inyectar eventos.
3. **Conexión:**
   - busca el N4E (`KnownModels`) cada 2 s mientras no esté;
   - se conecta, restaura perfil y página desde `device_state` y lo redibuja todo;
   - si lo pierde, vuelve a buscar;
   - al cerrar, lo devuelve con `Close(handBack: true)`.
4. **Entradas a acciones**, sin bloquear nunca el hilo de lectura HID:
   - Tecla con `onLongPress`: al soltar antes de 500 ms ejecuta `onPress`; si se mantiene, `onLongPress` a los 500 ms. Sin `onLongPress`, `onPress` al bajar. `onRelease`, al soltar.
   - Perillas: agrupa los clics de giro que llegan en menos de 60 ms. `audio.volume` y `device.brightness` multiplican el `step` por la cantidad; otras acciones se repiten hasta 5 veces como máximo.
   - Zonas: `onTap` al soltar. Deslizamiento: `onSwipeLeft` y `onSwipeRight` (ids sin verificar en el equipo).
   - Ejecución en segundo plano: como máximo una ejecución a la vez por control (las pulsaciones mientras corre se ignoran y se informan), 4 en paralelo en total y tiempo límite por acción (`timeoutSeconds`, o 30 s).
5. **Acciones:** adapta cada `ProfileAction` a los servicios de `ReN4.Platform.MacOS` mediante sus interfaces, y expande variables y `~` con `VariableExpander`.
   - `page.*` y `profile.switch` cambian el estado y redibujan.
   - `device.brightness` guarda el valor en `preferences`.
   - `sequence` respeta `onError`; `delay` es cancelable.
   - `UnknownAction` no se ejecuta: se informa como `Blocked`.
6. **Seguridad:** una acción sensible solo corre si `ApprovalKey` está aprobada para el usuario en Storage. Si no lo está: evento `ActionRunEvent` `Blocked` y un marco rojo de 1 s en la tecla.
   - Se registra cada ejecución en `action_runs`, sin salida ni texto escrito.
7. **Pintado:**
   - `KeySpec` y `ZoneSpec` se convierten en `KeyRenderRequest`, con caché por contenido;
   - solo se redibuja lo que cambió;
   - un icono que no carga muestra un aviso visual en la tecla, no una excepción.
8. **GIF:** un único planificador para todas las teclas animadas.
   - Respeta las demoras y `maxFps`, con un tope global de 60 actualizaciones por segundo.
   - Se pausa con la pantalla apagada o el equipo desconectado.
9. **Recarga en caliente:** observa la carpeta de perfiles del usuario, con 300 ms de espera.
   - Recarga con `ProfileStore`, que conserva la última versión válida, y emite `ProfileReloadedEvent`.
10. **Perfil según la app activa** (`FrontmostApp`): si un perfil tiene la app en `activateWhen.apps`, lo activa. Al salir de esa app, vuelve al perfil anterior elegido a mano.
11. `TestActionAsync` ejecuta la acción en ese JSON Pointer con las mismas reglas de seguridad.

**Aceptación:**

- Al menos 40 tests con `SimulatedDeck` y servicios falsos, sin tocar la máquina. Cubren:
  - pulsación corta y larga;
  - giros agrupados;
  - página siguiente y anterior;
  - acción sensible bloqueada y luego aprobada;
  - recarga con un archivo roto que conserva la versión anterior;
  - cambio por app activa;
  - planificador de GIF con un reloj falso (`TimeProvider`);
  - desconexión y reconexión simuladas;
  - tiempo límite.
- Ningún test usa el N4E real.

## T06 · `ReN4.Host`: API local segura y CLI

**Alcance:** `src/ReN4.Host/` (SDK `Microsoft.NET.Sdk.Web`, ensamblado `ren4`), `tests/ReN4.Host.Tests/`. Depende de Core y Storage, y de Device solo para `doctor`. **No depende de `ReN4.Engine`**, que todavía no existe:

- el host recibe un `IDeckRuntime` por inyección de dependencias;
- incluye `OfflineDeckRuntime`, que informa "equipo no conectado", lee los perfiles del disco y responde los comandos con un mensaje claro;
- más adelante, el coordinador reemplaza la registración por el motor.

1. **Servidor:** Kestrel solo en `127.0.0.1` (puerto por defecto 47821, configurable).
   - **Seguridad:**
     - Rechaza con 421 cualquier `Host` distinto de `127.0.0.1:<puerto>` o `localhost:<puerto>`.
     - En métodos que cambian datos y en WebSocket, exige que `Origin` coincida.
     - **Sesión:** `ren4 open` (u otro proceso local) lee un secreto de `<REN4_HOME>/run/host.json` (con permisos `0600`, que contiene puerto, PID y secreto) y pide `POST /auth/code` con ese secreto. Recibe un código de un solo uso, que vence en 60 s.
     - El navegador abre `/auth?code=…`, que pone una cookie `HttpOnly`, `SameSite=Strict` y redirige a `/`.
     - **CSRF:** las llamadas que cambian datos llevan la cabecera `X-ReN4-CSRF`, con un token que se obtiene en `GET /api/session`.
     - Cabeceras: CSP estricta (con `'wasm-unsafe-eval'` para Blazor), `X-Content-Type-Options`, `Referrer-Policy: no-referrer` y `Cache-Control: no-store` en la API.
   - Límites de tamaño por endpoint: perfil 2 MB, imagen 32 MB.
2. **API JSON:** usa `ProfileJson` y `RuntimeJsonContext`, y agrega su propio contexto de generación de código para los DTO del host. Los errores siguen el formato `{ "error": "mensaje en español", "issues": [...] }`.
   - `GET /api/status`, `GET /api/session` y `WS /api/events` (cada `RuntimeEvent` como un mensaje JSON).
   - `GET /api/profiles`, `GET /api/profiles/{id}` (perfil, revisión y problemas), `POST /api/profiles` (crear) y `PUT /api/profiles/{id}` con `If-Match: <revisión>`: 409 si hay conflicto, 422 con los problemas si tiene errores.
   - `DELETE /api/profiles/{id}` mueve la carpeta a `backups/` y nunca borra.
   - `POST /api/profiles/{id}/validate` valida sin guardar.
   - Imágenes del perfil: `GET` y `PUT /api/profiles/{id}/assets/{*ruta}`, con ruta segura y solo `png`, `jpg`, `jpeg`, `gif`, `webp` y `bmp`.
   - `GET /api/profiles/{id}/history` y `POST .../history/{entrada}/restore`. Cada guardado agrega una entrada al historial de Storage.
   - `GET /api/profiles/{id}/approvals`: acciones sensibles con su ruta, tipo, resumen y si están aprobadas. `POST` y `DELETE /api/approvals` por ruta, usando `ApprovalKey`. Después, `ReloadProfileAsync`.
   - `GET /api/users` y `PUT /api/users/active`, más los comandos de runtime: activar, brillo y probar acción.
3. **Archivos estáticos:** sirve `wwwroot` con una página provisoria (el editor llega en T08) y deja preparado el lugar para los archivos de Blazor.
4. **CLI** sin paquetes nuevos (con su propio parser simple). Mensajes en español, `--help` y códigos de salida: 0 ok, 1 error de uso, 2 problemas encontrados.
   - `ren4 run [--user id] [--port n] [--no-browser]`
   - `ren4 validate <carpeta|profile.json>`
   - `ren4 doctor`: carpeta de datos y permisos, versión de la base, puerto libre, N4E visible por enumeración (sin abrirlo) y StreamDock en ejecución.
   - `ren4 approve <perfil> [--list | --all | --path <puntero>]`
   - `ren4 open`
   - `ren4 users [list | add <id> <nombre>]`
   - `--user` en todos los comandos.

**Aceptación:**

- Al menos 35 tests que levantan Kestrel en `127.0.0.1:0` (TestHost 11 no está en la caché: no lo agregues) con `REN4_HOME` temporal. Cubren:
  - `Host` y `Origin` rechazados;
  - cookie y CSRF;
  - código vencido o reutilizado;
  - conflicto de revisión;
  - 422 con problemas;
  - ruta de imagen con `..`;
  - imagen demasiado grande;
  - aprobación que cambia al editar la acción;
  - borrar que mueve a `backups`;
  - WebSocket que recibe un evento;
  - CLI `validate` sobre los ejemplos.
- `docs/api-local.md` documenta los endpoints y el modelo de seguridad.

## T07 · Importar y exportar: `.ren4` y StreamDock

**Alcance:** `src/ReN4.Interchange/` (solo depende de Core) y `tests/ReN4.Interchange.Tests/`. Trabaja con `IProfileFileStore`: no toca la base ni la API, porque T06 expone esto más adelante.

1. **Exportar `.ren4`:** un ZIP con `manifest.json` (`format: 1`, fecha, versión de reN4 y lista de perfiles) y `profiles/<id>/profile.json`, más las imágenes referenciadas.
   - Nunca incluye aprobaciones, historial ni datos fuera del perfil.
   - Avisa en el informe cuántas acciones sensibles exporta.
2. **Importar `.ren4`** de forma segura:
   - **Rechaza:**
     - más de 2 000 entradas;
     - más de 200 MB descomprimidos en total, o más de 32 MB por archivo;
     - una relación de compresión mayor que 100;
     - rutas absolutas, con `..`, con `\` o con caracteres de control;
     - enlaces simbólicos (según los atributos Unix del ZIP);
     - nombres duplicados ignorando mayúsculas;
     - un `format` desconocido.
   - Valida cada perfil con `ProfileValidator`. Si un id ya existe, lo renombra a `<id>-2`, `-3`, … y lo informa.
   - Escribe en una carpeta temporal y la mueve al final: un error no deja perfiles a medias.
   - Las acciones sensibles llegan **sin aprobar**, porque las aprobaciones viven fuera del perfil, y el informe lo dice.
3. **Importar desde StreamDock**, según [docs/formato-streamdock.md](docs/formato-streamdock.md):
   - Recibe una carpeta `.sdProfile` o la carpeta `profiles` que contiene varias.
   - Convierte páginas, teclas, perillas, franja, títulos, estilos, imágenes (copiadas a `assets/`, con GIF incluidos) y acciones, según la tabla del documento.
   - Mapeo de coordenadas por `DeviceModel` en una tabla fácil de corregir. Si un modelo no está en la tabla, informa y usa columna/fila desde 0 → `fila+1,columna+1`, sin salirse del panel.
   - **Informe por acción:** convertida, convertida con aviso, o no soportada (conservada como `UnknownAction`), con la ubicación de origen y destino. Además, una versión resumida en texto para la CLI.
   - **Nunca modifica el origen.** Ignora `DeviceUUID` y `DeviceSerialNumber`.
   - Si portas lógica de FreeDock, respeta la regla de origen de [CLAUDE.md](CLAUDE.md). No tienes acceso a la red: trabaja con el documento.
4. **Fixtures inventadas** (escritas por los tests o en `tests/ReN4.Interchange.Tests/Fixtures/`): UUID, URLs y rutas ficticias. **Nunca** leas la copia de respaldo ni `~/Library/Application Support`.

**Aceptación:**

- Al menos 35 tests: ida y vuelta `.ren4` (exportar, importar y obtener lo mismo), cada caso de ZIP malicioso armado en el test, conflicto de ids y sin perfiles a medias tras un error.
- Para StreamDock: cada tipo de la tabla, multiacción con demoras, páginas, carpetas no listadas, imagen faltante, `.mbg` ignorado y complemento no soportado.

## T07b · Importador de StreamDock: atajos y rejillas de otros equipos

**Alcance:** `src/ReN4.Interchange/StreamDock/` y `tests/ReN4.Interchange.Tests/`. Lee primero la versión actualizada de [docs/formato-streamdock.md](docs/formato-streamdock.md): la fila de `system.hotkey` y la tabla de rejillas. Ambas se verificaron sobre la copia real.

1. **Atajos:**
   - La tecla sale de `VKeyCode` (código virtual de macOS, la misma tabla `VirtualKeys`). `NativeCode` solo se usa si `VKeyCode` vale −1 y `NativeCode` no.
   - Una casilla con todos los códigos en −1 está vacía y se salta **sin** generar una entrada "no soportada".
   - Una acción sin casillas usadas queda `Ignored`, con el mensaje "Atajo vacío".
   - Modificadores: `KeyCmd`, `KeyCtrl`, `KeyOption` y `KeyShift`. `KeyModifiers` se ignora.
2. **Rejilla por perfil:**
   - Calcula la rejilla de cada manifiesto con el máximo `x` e `y` de las teclas (no de las perillas). Si entra en 5×2, se mapea como hoy.
   - Si es más grande, **reubica** las teclas en orden de lectura (fila por fila) en páginas de 10. La primera conserva el nombre y las siguientes se llaman `<nombre> (2)`, `(3)`, …
   - Agrega un aviso por perfil, por ejemplo: "El perfil parece de un equipo de 5×3 teclas: 15 teclas se repartieron en 2 páginas".
   - Los `page.goto` y las referencias a esas páginas siguen siendo válidos.
   - El comportamiento es configurable con una opción del importador (`StreamDockImportOptions.Reflow`, activada por defecto). Desactivada, se mantiene el comportamiento actual.
3. No cambies el mapeo de perillas ni los índices `actionIdx`: esperan la verificación con el usuario (T10).

**Aceptación:**
- Tests nuevos para:
  - casillas vacías;
  - `VKeyCode`;
  - atajo vacío;
  - modificadores;
  - rejillas de 5×3, 6×3, 3×6 y 8×4 reubicadas;
  - opción desactivada.
- Los 94 tests anteriores siguen pasando (ajusta los que esperaban el comportamiento viejo y explica por qué).

## T08 · `ReN4.Web`: editor Blazor

**Alcance:**
- `src/ReN4.Web/`: Blazor WebAssembly. Usa el SDK `Microsoft.NET.Sdk.BlazorWebAssembly` y depende de `ReN4.Core`.
- `tests/ReN4.Web.Tests/`.
- Cambios mínimos en `src/ReN4.Host/` para servir el editor. Hoy sirve `wwwroot` con una página provisoria; usa `Microsoft.AspNetCore.Components.WebAssembly.Server`, que ya está aprobado.

Las APIs que consume están documentadas en [docs/api-local.md](docs/api-local.md).

1. **Inicio y sesión:**
   - El editor llega ya con sesión, porque `ren4 open` deja la cookie.
   - Lee `GET /api/session` para obtener el token CSRF y lo manda en `X-ReN4-CSRF` en cada cambio.
   - Si recibe 401, muestra "Ejecuta `ren4 open`".
2. **Réplica del N4E:**
   - 2×5 teclas cuadradas, la franja con 4 zonas y 4 perillas, con las mismas proporciones que el equipo.
   - La vista previa de cada tecla se acerca a lo que dibuja el equipo: fondo, degradado, icono y título con su posición. No hace falta que sea idéntica.
   - Un control seleccionado abre su panel de edición.
3. **Edición:**
   - **Teclas:** título, estilo, icono (subir PNG, JPG, GIF, WebP o BMP con `PUT .../assets`; si es GIF, `maxFps`), y `onPress`, `onLongPress` y `onRelease`.
   - **Perillas:** `onRotateLeft`, `onRotateRight` y `onPress`.
   - **Zonas:** `onTap`. **Franja:** deslizamiento.
   - **Formularios de acción** para cada `type` de Core. Las acciones `sequence` se editan como una lista de pasos que se pueden agregar, quitar y reordenar.
   - Validación en vivo con `ProfileValidator`, el mismo de Core, que corre en el navegador. Los problemas se muestran junto al campo, usando su ruta JSON Pointer.
   - **Guardar:** `PUT` con `If-Match`. Ante un 409, muestra el conflicto y ofrece recargar o sobrescribir con la revisión nueva, **nunca en silencio**.
   - **Atajos de teclado:** `Ctrl/Cmd+S` guarda, y se puede deshacer y rehacer al menos 50 pasos.
4. **Páginas y perfiles:**
   - Páginas: crear, renombrar, reordenar y borrar.
   - Perfiles: crear, duplicar, borrar (va a `backups`), activar y editar `activateWhen.apps`.
   - Variables del perfil.
   - Historial: lista de revisiones y restaurar una.
5. **Aprobaciones:**
   - Una lista de acciones sensibles pendientes, con un resumen legible (qué ejecuta, con qué argumentos y en qué carpeta), y botones para aprobar o revocar.
   - En la tecla, un indicador de "requiere aprobación".
6. **En vivo:** WebSocket `/api/events`.
   - Estado del equipo (conectado o no, brillo) y perfil y página activos.
   - Al presionar en el equipo, se resalta el control.
   - Notificaciones de acciones bloqueadas o fallidas.
   - Botón "Probar" por acción (`test-action`).
7. **Importar y exportar:**
   - Si la API para `.ren4` y StreamDock no existe, agrega los endpoints mínimos en el host usando `ReN4.Interchange`: subir un `.ren4` para importarlo; descargar un perfil como `.ren4`; importar StreamDock desde una ruta local. Documéntalos en `docs/api-local.md`.
   - El informe del importador se muestra en pantalla.
8. **Usuarios:** selector del usuario local activo.
9. **Calidad:** todo el texto en español, navegable con teclado, contraste suficiente y tema claro y oscuro según el sistema.
   - **Sin JavaScript propio**, salvo lo imprescindible, que va en archivos `.js` porque la CSP no permite scripts en línea.
   - Si puedes, quita `'unsafe-inline'` de `style-src`.

**Aceptación:**
- `dotnet ren4.dll run` sirve el editor en `/`.
- Tests de la lógica que no es interfaz: el estado del editor, deshacer y rehacer, el mapeo de errores a campos, el cliente de la API con un `HttpMessageHandler` falso y la serialización. Al menos 30.
- `docs/editor.md` con capturas o una descripción de cada pantalla.
- **Bloqueo:** sin paquetes nuevos. bUnit y Playwright no están aprobados, así que no los agregues.

## T11 · Pendientes antes de verificar con el usuario

**Alcance:** `src/ReN4.Core/Json/`, `src/ReN4.Host/` (CLI, API, `Runtime/OfflineDeckRuntime.cs` y registros), `src/ReN4.Engine/Watching/` solo si hace falta reutilizarlo, `tests/ReN4.Core.Tests/`, `tests/ReN4.Host.Tests/`, `tests/ReN4.Device.Tests/` y `docs/api-local.md`. Lee primero el Registro de T06 y T08.

1. **`ren4 approve` a través del host.**
   - Si `ren4 run` está en marcha (`RunFile.Read` + `RunFile.IsProcessAlive`, como hace `ren4 open`), la CLI no escribe en la base: obtiene una sesión con el secreto de `host.json` (código de `POST /auth/code`, luego `/auth?code=…` para la cookie y `GET /api/session` para el token CSRF) y usa `GET /api/profiles/{id}/approvals` y `POST /api/approvals`. Así el motor recarga el perfil en el momento.
   - Si el host no está en marcha, sigue escribiendo directo en la base, como hoy.
   - `--list`, `--all` y `--path` se comportan igual en los dos caminos, con los mismos mensajes y códigos de salida.
   - Actualiza la nota de `docs/api-local.md` que dice que el motor no se entera.
2. **JSON legible.** Tildes, eñes y emoji se escriben tal cual, no como `ó`:
   - en los `profile.json` que guarda `ProfileJson` (Core: sin reflexión, con un `JsonSerializerOptions` creado a partir del contexto generado y `JavaScriptEncoder.UnsafeRelaxedJsonEscaping`);
   - en las respuestas JSON de la API del host.
   - Tests: un perfil con `"Página ñandú 🎛️"` se guarda y el archivo contiene el texto literal; la ida y vuelta sigue igual. `<`, `>` y `&` en una respuesta de la API no rompen nada (la API responde `application/json`, nunca HTML).
3. **Eventos de perfil sin equipo.** `OfflineDeckRuntime` observa la carpeta de perfiles del usuario (reutiliza `FileSystemProfileWatcher` o el mismo enfoque, con 300 ms de espera) y emite `ProfileReloadedEvent` con la revisión nueva. Así el editor avisa "archivo cambiado fuera del editor" también con `--offline`. Se libera al cerrar el host. Test: cambiar un `profile.json` en una carpeta temporal produce el evento (con tiempo límite, sin `Thread.Sleep` largos).
4. **Registros a archivo.** `ren4 run` escribe en `<REN4_HOME>/logs/ren4.log`:
   - sin paquetes nuevos: un `ILoggerProvider` propio y simple en el host;
   - rotación por tamaño (5 MB) y como máximo 5 archivos (`ren4.1.log` … `ren4.4.log`);
   - permisos `0600`; escritura que no bloquea el hilo que registra;
   - **nunca** registra el secreto de `host.json`, códigos de sesión, cookies, tokens CSRF, texto de `text.type` ni la salida de comandos;
   - registra arranque y cierre, equipo conectado y desconectado, perfil activado, recargas con problemas y acciones fallidas o bloqueadas (tipo y ruta, no argumentos).
   - `ren4 doctor` muestra la ruta del registro.
   - Tests: rotación, permisos y que un secreto de prueba no aparece en el archivo.
5. **`ren4 import streamdock <carpeta> [--dry-run]`** y **`ren4 import ren4 <archivo>`**, sobre `ReN4.Interchange`, con `--user`.
   - Muestra el informe resumido en texto que ya produce el importador. Con `--dry-run` no escribe nada en la carpeta de perfiles.
   - Nunca modifica el origen. Códigos de salida: 0 ok, 1 uso, 2 si hubo acciones no soportadas o errores.
   - Agrégalo a `--help` y a `docs/api-local.md` (sección CLI).
   - Tests con las fixtures inventadas de `tests/ReN4.Interchange.Tests/Fixtures/` (cópialas o referéncialas; nunca la copia de respaldo real).
6. **Captura del equipo como test.** Copia `tools/ReN4.Probe/captures/n4e-01.007-session.jsonl` a `tests/ReN4.Device.Tests/Fixtures/`. Por cada línea, arma el reporte de entrada de 512 bytes (control en el byte 9 y estado en el byte 10, según `docs/protocolo-n4e.md`), pásalo por el intérprete de `ReN4.Device` y comprueba el control y la acción esperados. Sin abrir el equipo.

**Aceptación:**

- Build sin warnings y todos los tests en verde; al menos 25 tests nuevos.
- Ningún test escribe fuera de carpetas temporales ni abre el N4E.
- `docs/api-local.md` actualizado (aprobaciones con el host en marcha, registros e `import`).

---

## T10 · Verificar con el usuario

La hace el coordinador junto al usuario, con el N4E y `ren4 run` desde Terminal.app (no desde el panel de Claude: macOS da el permiso a la app que arranca `ren4`). Datos en `~/Library/Application Support/reN4`; copia de los perfiles de prueba en `backups/perfiles-prueba-2026-12-07`.

**Verificado el 2026-12-07:**

- Teclas: Play/Pausa, Silencio, comando en Terminal, URL con toque corto y largo, Spotlight (atajo) y Escribir (texto con tildes).
- Perilla de volumen al girar.
- Deslizar en la franja cambia de página.
- Aprobar acciones sensibles desde el editor.
- Permisos de macOS: "Device Control and Data Access" para Terminal y Automatización de Terminal.

**Verificado el 2026-12-13:**

- Escribir funciona una vez aprobada. Antes avisaba que faltaba el permiso: era la aprobación de reN4, no macOS (ver T13).
- Desconectar y reconectar el cable con `ren4` en marcha.
- Regreso a StreamDock y vuelta: StreamDock funciona con su configuración, y al volver `ren4` arranca y abre el editor.
- Nivel de volumen en la franja al girar la perilla.
- Perfil siguiente y anterior con la perilla 4, al girar y al presionar.
- Encontrado:
  - la perilla de páginas lleva a la página 2 pero no vuelve, porque la página 2 del perfil de prueba no tiene perillas: los controles son por página (T14);
  - macOS no muestra su indicador de volumen (T15).

**Verificado después de T12 (2026-12-13):**

- Cerrar la pestaña de Terminal con `ren4` en marcha: el equipo queda en negro, `run/` queda vacío y el registro dice "ren4 se está cerrando".
- `ren4 doctor` muestra todo en orden, con Accesibilidad y Automatización de Terminal concedidas y las cuatro herramientas presentes.
- Cambio de app activa: según el registro, el perfil "textedit" se activa al pasar a TextEdit y "verificacion" vuelve al salir.
- La tecla de TextEdit trae al frente la ventana que ya estaba abierta, sin abrir otra instancia. Es la mitad de T17.

**Verificado el 2026-12-16 (después de T23 y T24):**

- Importar la configuración real de StreamDock desde el editor: las teclas importadas funcionan (captura, apps, multimedia y silencio) y las perillas de volumen y de brillo del N4E también.
- El motivo de una acción que no se ejecuta llega a `logs/ren4.log`: la perilla 2 importada es `com.hotspot.streamdock.touchbar.screen.brightness` ("no se reconoce en esta versión", T16), y una tecla sin aprobar dice cómo aprobarla (T13).
- Tocar una zona sin acción propia hace lo de presionar la perilla de abajo: en la de volumen muestra el nivel y silencia; en la del brillo del N4E no pasa nada porque esa perilla no tiene acción al presionar.
- El botón "Activar en el equipo" funciona.
- La perilla 4 importada cambia de página, pero el perfil tiene una sola página: no es un error. Lo cubre la opción de dar la vuelta de T14.

**Queda para el final del plan:**

- Suspensión: dormir el Mac y despertarlo; el equipo vuelve a dibujar y responde.
- Confirmar el orden de las filas (`N4KeyRowsSwapped`) con un perfil que use las dos filas de forma reconocible.
- Packs de iconos reales: el usuario no tiene. Se prueba con T26.

---

## T12 · Errores de la prueba con el equipo

**Alcance:** `src/ReN4.Host/` (`Program.cs`, `Cli/`, `Logging/`, `Runtime/`), `tests/ReN4.Host.Tests/`, `docs/api-local.md` y la nota sobre `doctor` de `README.md`. Toca `src/ReN4.Engine/` o `src/ReN4.Platform.MacOS/` solo si no hay otra forma, y explícalo en el informe. Lee primero el Registro de T11 y del 2026-12-07.

1. **Motivo en el registro.** `RuntimeEventLog` incluye `ActionRunEvent.Message` en las líneas de acción fallida, sin respuesta a tiempo y bloqueada. Ese mensaje ya excluye salida de comandos y texto escrito; si encuentras un camino en que no lo haga, corrígelo o descártalo y anótalo. Test: una acción fallida con mensaje deja el mensaje en el registro.
2. **Registro del motor al archivo.** Hoy `Program.cs` pasa `Console.Out` a `EngineRuntime.Create`, así que los mensajes del motor no llegan a `logs/ren4.log`. Que vayan al mismo registro que el resto del host (y a la consola, como hoy), con las mismas reglas de qué nunca se registra. Test con un registro en carpeta temporal.
3. **Cierre limpio al cerrar la terminal.** `Program.cs` maneja Ctrl+C y SIGTERM, pero no SIGHUP, que es lo que llega al cerrar la pestaña.
   - SIGHUP (y SIGQUIT) cierran igual que SIGTERM: devolver el equipo, borrar `run/host.json` y registrar el cierre.
   - Escribir en la consola cuando la terminal ya no existe no debe romper el cierre.
   - Al arrancar, un `host.json` de un proceso que ya no existe se reemplaza sin error (comprueba si ya pasa).
   - Prueba lo que se pueda sin enviar señales al proceso de los tests; la prueba real queda para T10.
4. **Permisos en `ren4 doctor`.** `PermissionsReport` (`ReN4.Platform.MacOS`) ya existe pero `doctor` no lo usa.
   - Agrégalo a `IDoctorEnvironment` para que los tests lo reemplacen, y muestra cada permiso y cada herramienta: `OK` si está, `AVISO` con el texto de cómo darlo si no.
   - Nunca pide el permiso ni abre avisos de macOS: solo lee el estado.
   - Aclara en la salida que el permiso es de la app desde la que se ejecuta `ren4` (por ejemplo Terminal).
   - Actualiza la línea de `README.md` que dice que `doctor` no revisa permisos, y la tabla de comandos.
5. **`ren4 import --dry-run` no crea nada.** Hoy crea `ren4.db` y las carpetas del usuario si no existen. Con `--dry-run` no se escribe nada en `REN4_HOME`; si la carpeta de perfiles no existe, se toma como vacía. Test: después del simulacro, la carpeta temporal sigue vacía.
6. **Lista de perfiles sin equipo.** Con `--offline`, agregar o borrar una carpeta de perfil emite `StatusChangedEvent` con la lista nueva, para que el editor la actualice sin recargar. Test con tiempo límite.

**Aceptación:**

- Build sin warnings y todos los tests en verde; al menos 12 tests nuevos.
- Ningún test escribe fuera de carpetas temporales, abre el N4E, consulta permisos reales ni envía señales.
- `docs/api-local.md` y `README.md` actualizados (`doctor`, registro y cierre).

---

## T23 · Importador de StreamDock 2 · *high*

**Alcance:** `src/ReN4.Interchange/StreamDock/`, `tests/ReN4.Interchange.Tests/`, la importación de StreamDock en `src/ReN4.Host/` (`Api/InterchangeEndpoints.cs`, `Api/Dtos.cs`, el contexto JSON, `Cli/`), sus tests en `tests/ReN4.Host.Tests/`, en `src/ReN4.Web/` el diálogo y el informe de importación (`ImportDialog.razor`, `ImportReportView.razor`, el cliente y los modelos de la API) con sus tests, y `docs/api-local.md`.

Lee primero [docs/formato-streamdock.md](docs/formato-streamdock.md) completo: la sección **"Hallazgos del 2026-12-14"** manda sobre lo anterior. Todo lo que sea una suposición sobre StreamDock sigue en `StreamDockMapping.cs`.

1. **Solo los perfiles del N4E, salvo que se pidan otros.**
   - `DeviceUUID` del manifiesto raíz es el tipo de equipo. Se compara sin espacios al principio ni al final y sin distinguir mayúsculas. Familia N4: `MBox-N4E`, `MBox-N4`, `N4ProE` y `N4Pro`. El número de serie (`DeviceSerialNumber`) sigue sin importarse ni mostrarse.
   - Nuevo `StreamDockImporter.AnalyzeAsync(path, options)`, que **no escribe nada** y devuelve los candidatos. Para cada uno: id de origen, nombre, tipo de equipo, si es de la familia N4, cantidad de páginas, teclas y perillas con acción, apps que lo activan y si es el perfil que StreamDock tiene asignado al N4E.
   - El perfil asignado sale de `config/StreamDockConfig.plist`, junto a la carpeta `profiles` (texto tipo INI, ver el documento). Si no está o no se entiende, no es un error.
   - `ImportAsync` recibe la lista de ids de origen a importar. Sin lista, importa solo la familia N4.
   - Los omitidos se informan en **un solo mensaje** agrupado por equipo, por ejemplo: "Se omitieron 60 perfiles de otros equipos (K1 Pro: 7, XL: 5, …)". No van en el detalle por acción.
   - El reparto en páginas (`Reflow`) se aplica solo a perfiles de otros equipos.
2. **Rejilla de la familia N4** (verificada en la copia real):
   - `x` es la columna, de 0 a 4;
   - `y=0` con `x` de 0 a 3 es la perilla `x+1`, sin importar `Controller`;
   - `y=1` es la fila 1 de teclas e `y=2` la fila 2. Ponlo en una constante: falta confirmar a la vista cuál fila es la de arriba (T10);
   - `4,0` no existe en el panel: se informa;
   - `-1,-1` y `touchbar` (N4 Pro) siguen como hoy;
   - la imagen de una perilla es la de su zona de la franja: va a `KnobSpec.Icon`, que el motor ya dibuja en la zona;
   - un perfil de la familia N4 nunca dispara el aviso de reparto.
3. **Páginas:**
   - `Pages.Pages` incluye a la propia página raíz. No es una página faltante: hoy da el aviso falso "La página 1 de la lista no se encontró".
   - Las subcarpetas de `profiles/` que no están en la lista son restos: se omiten con un solo mensaje informativo con su cantidad, sin crear páginas "Carpeta N".
   - El orden de las páginas es el de la lista.
4. **Imágenes:**
   - **`.mbg`:** se decodifica a `.gif` con el algoritmo del documento. Comprueba que el resultado sea un GIF completo (cabecera, bloques y final); si no, se avisa y la tecla queda sin icono.
   - **Imágenes de complementos.** Rutas como `Images/siri/action`, `Images/actions/record/off` o `static/img/default.jpg` son relativas a la carpeta del complemento de esa acción. Son las de StreamDock.app y las de `plugins/` en la carpeta de datos.
     - Busca primero en `Images/` de la página y de la raíz, como hoy. Después, en el complemento cuyo `manifest.json` declara ese `UUID` en `Actions[]`.
     - Prueba el nombre tal cual y luego con `.png`, `.jpg`, `.jpeg` y `.gif`, sin distinguir mayúsculas.
   - **Sin imagen en el estado:** usa la imagen por defecto de la acción en el manifiesto del complemento (`States[State].Image`, o `States[0]`). Si tampoco hay, y la tecla no tiene título, usa como título el `Name` de la acción.
   - **Rutas absolutas** (las de `openApps`, por ejemplo): solo si quedan dentro de la carpeta de datos de StreamDock. Si no, se avisa.
   - **Seguridad:**
     - toda ruta se normaliza (`Path.GetFullPath`) y debe quedar dentro de su carpeta base;
     - se rechazan enlaces simbólicos y archivos de más de 32 MB;
     - SVG no: se avisa.
   - **Nuevas opciones:**
     - `AppResourcesPath`, por defecto `/Applications/StreamDock.app/Contents/Resources`;
     - `DataPath`, por defecto la carpeta que contiene a `profiles`.
     Los tests usan carpetas falsas temporales: ningún test lee `/Applications` ni `HotSpot`.
5. **Acciones** (tabla completa en el documento):
   - **`system.openApps`:** abre **una** app, `applications[appId]` (índice desde 0), con `app.open`. Su icono es la imagen del estado o, si no hay, `applications[appId].image`. Un índice fuera de rango queda como no soportado. Test de regresión: un catálogo de 50 apps produce un solo `app.open`.
   - **`system.hotkey` en una perilla:** casilla 0 = `onRotateLeft`, 1 = `onRotateRight`, 2 = `onPress`. En una tecla se usa la casilla 0; si hay otras usadas, se avisa (ya no se arma una secuencia).
   - **Perillas:**
     - `touchbar.volume` y `system.volume`: giro ±2, y presionar alterna el silencio;
     - `device.brightness`: giro ±10 del brillo del N4E;
     - `page.change`: página anterior y siguiente;
     - `profile.rotate`: perfil anterior y siguiente;
     - `touchbar.screen.brightness`: sin equivalente hasta T16. Se conserva como desconocida, con su icono, y el mensaje lo dice.
   - **Acciones del sistema de macOS:**
     - `touchbar.dispatchcenter` abre Mission Control;
     - `touchbar.launchpad` abre Apps (macOS 26 o posterior) o Launchpad, según cuál exista (comprobación inyectable para los tests);
     - `touchbar.siri` abre Siri;
     - `touchbar.desktopsaver` abre `ScreenSaverEngine`;
     - `touchbar.screenshot` es `hotkey` `cmd+shift+5`, con aviso;
     - `touchbar.sleep` y `quickcontrol.sleep` son `applescript` (`tell application "System Events" to sleep`), sensible;
     - `hotkey.quickcontrol.mute`, `volumeup` y `volumedown` son audio;
     - `quicktool.calculator`, `mail` y `music` abren su app;
     - `hotkey.browser.back`, `forward` y `refresh` son `cmd+[`, `cmd+]` y `cmd+r`;
     - `page.previous` y `page.next` son lo mismo en reN4.
   - **`system.open` sin ruta:** la tecla se importa con su icono y título, sin acción, como `Ignored` ("sin configurar").
   - **Integraciones** (`obsstudio.*` y complementos): como hoy, desconocidas, pero ahora con su icono del complemento y el `Name` como título. El mensaje agrupa por integración ("Integración no soportada: OBS").
6. **Reimportar sin duplicar.** Opción `replace` en la API y en la CLI: si ya existe un perfil con el id que tocaría, se reemplaza.
   - Antes, el host guarda un `.ren4` de los perfiles que va a reemplazar en `backups/importacion-<fecha y hora>.ren4`, con permisos `0600`.
   - Si la conversión de un perfil falla, ese perfil existente no se toca.
   - El informe lista los reemplazados y la ruta del respaldo. Sin `replace` se comporta como hoy (`-2`, `-3`, …).
7. **API y CLI:**
   - `POST /api/import/streamdock/analyze` con `{ path }` devuelve los candidatos y los mensajes del análisis.
   - `POST /api/import/streamdock` acepta además `profiles: [idsDeOrigen]` y `replace`.
   - CLI: `ren4 import streamdock <carpeta> [--dry-run] [--all] [--replace]`.
     - Por defecto importa la familia N4; `--all` importa todo.
     - `--dry-run` muestra los candidatos con su equipo y cuáles se importarían.
   - Actualiza `docs/api-local.md`.
8. **Editor: importar en dos pasos.**
   - La ruta viene prellenada con `~/Library/Application Support/HotSpot/StreamDock/profiles`.
   - "Analizar" muestra los candidatos. Arriba van los de **"Para tu N4E"**, marcados, con una insignia en el asignado en StreamDock. Debajo, **"Otros equipos (perfiles de fábrica)"**, plegado y sin marcar, agrupado por equipo.
   - Cada candidato muestra nombre, páginas, teclas, perillas y apps.
   - La casilla "Reemplazar los perfiles con el mismo nombre (se guarda un respaldo)" está desmarcada por defecto. Después, "Importar N perfiles".
   - **El informe se agrupa:**
     - arriba, un resumen por perfil con convertidas, con aviso y no soportadas;
     - los mensajes repetidos se agrupan por código con su cantidad (por ejemplo, "Imagen no encontrada ×12");
     - el detalle va plegado.
     Nada de decenas de líneas iguales como hoy.

**Aceptación:**

- Build sin warnings y todos los tests en verde; al menos 30 tests nuevos.
- Con una fixture inventada de N4E (perillas en `y=0`, 10 teclas en `y=1` e `y=2`, una página extra listada y dos carpetas sueltas), el resultado tiene:
  - 4 perillas con su icono;
  - 10 teclas en una sola página más la página extra;
  - ningún aviso de reparto ni de página faltante.
- Un `.mbg` armado en el test con el algoritmo inverso se decodifica igual al GIF original.
- Imagen de complemento sin extensión, imagen por defecto del manifiesto y ruta que escapa de la carpeta (rechazada), resueltas desde una carpeta de app falsa.
- Perfiles de otros equipos omitidos por defecto e incluidos con la lista; `openApps` con 50 apps produce un solo `app.open`; atajo de 3 casillas en una perilla.
- `replace` deja el respaldo y no toca nada si la conversión falla. `analyze` no escribe nada.
- Las fixtures no contienen imágenes ni textos copiados de StreamDock: se generan en los tests.

## T24 · Packs de iconos

**Alcance:** `src/ReN4.Storage/DataPaths.cs` (solo la carpeta nueva), un archivo nuevo de endpoints en `src/ReN4.Host/Api/` con su registro, sus DTO y su contexto JSON, en `src/ReN4.Web/` `IconEditor.razor` y un componente nuevo para elegir iconos, más el cliente y los modelos de la API, los tests de esos proyectos y `docs/api-local.md`. Formato `.sdIconPack` en [docs/formato-streamdock.md](docs/formato-streamdock.md). T23 corre en paralelo y también toca los DTO y el cliente de la API: limítate a agregar.

1. **Carpeta de packs por usuario:** `users/<id>/iconpacks/<id-del-pack>/`, con permisos `0700`. El id del pack sale del nombre de la carpeta `.sdIconPack`, sin la extensión, saneado a `[a-z0-9.-]`.
2. **Leer un pack:**
   - de `manifest.json`: `Name`, `Version`, `Author`, `URL`, `Icon`, `License` e `Images` (carpeta, por defecto `icons`);
   - de `icons.json`: lista de `{ path, name, tags[] }`;
   - las etiquetas se recortan (vienen con espacios);
   - si falta `icons.json`, se listan las imágenes de la carpeta con el nombre del archivo como nombre;
   - un pack con errores se informa y no rompe la lista.
3. **Importar packs.** `POST /api/iconpacks/import` con `{ path }`: una carpeta `.sdIconPack` o una carpeta que los contiene (la de StreamDock es `~/Library/Application Support/HotSpot/StreamDock/icons`).
   - Copia a la carpeta del usuario solo `manifest.json`, `icons.json`, la licencia, el icono y las imágenes (PNG, JPG, GIF, WebP).
   - Límites:
     - 10 000 iconos y 300 MB por pack;
     - 32 MB por imagen;
     - sin enlaces simbólicos ni rutas que escapen.
   - Escribe en una carpeta temporal y la mueve al final. Si el pack ya existe, lo reemplaza.
   - Devuelve un informe: packs importados, cantidad de iconos y omitidos con su motivo.
4. **Consultar:**
   - `GET /api/iconpacks`: id, nombre, autor, versión, URL, cantidad de iconos y URL del icono del pack;
   - `GET /api/iconpacks/{id}/icons?q=&offset=&limit=`: búsqueda por nombre y etiquetas, sin distinguir mayúsculas ni tildes, paginada (`limit` máximo 500);
   - `GET /api/iconpacks/{id}/files/{*path}`: la imagen, con su tipo, solo si está declarada en el pack o en su carpeta de imágenes;
   - `GET /api/iconpacks/{id}/license`: el texto de la licencia;
   - `DELETE /api/iconpacks/{id}`.
   Todo detrás de la misma autenticación que el resto de la API.
5. **Editor:**
   - En `IconEditor`, un botón "Elegir de un pack…" abre un selector con la lista de packs, un buscador y una rejilla de miniaturas, con carga diferida y de a 200.
   - Al elegir un icono, se copia a los assets del perfil con la API que ya existe y queda como icono de la tecla, perilla o zona.
   - Sin packs, el selector ofrece "Importar los packs de StreamDock" con la ruta prellenada.
   - Se muestran el autor y un enlace a la licencia.
   - Accesible con teclado: la rejilla navega con flechas, y Enter elige.
6. `docs/api-local.md` con los endpoints nuevos.

**Aceptación:**

- Build sin warnings y todos los tests en verde; al menos 20 tests nuevos.
- Los tests generan sus packs en carpetas temporales: nada de imágenes reales ni de `HotSpot`.
- Casos que deben cubrir:
  - pack con `icons.json`, pack sin él y etiquetas con espacios;
  - ruta que escapa, enlace simbólico, imagen demasiado grande y formato no permitido, todos rechazados;
  - búsqueda con y sin tildes, y paginación;
  - archivo no declarado, que da 404;
  - aislamiento entre usuarios y reimportar, que reemplaza.

## T26 · Iconos desde una fuente pública

**Alcance:** una carpeta nueva `src/ReN4.Host/OnlineIcons/` (cliente, catálogo y guardado), un archivo nuevo de endpoints en `src/ReN4.Host/Api/` con sus DTO y su contexto JSON, un rasterizador nuevo en `src/ReN4.Rendering/`, `IconPackPicker.razor` más el cliente y los modelos de la API en `src/ReN4.Web/`, los tests de esos proyectos y `docs/api-local.md`. T13 y T14 corren en paralelo y también tocan los DTO y el cliente de la API: limítate a agregar.

Fuente: la API pública de **Iconify** (`https://api.iconify.design`), que reúne colecciones de iconos con licencias abiertas y publica la licencia de cada una. Solo se usan colecciones **monocromas** (`palette: false`), que se pintan del color que elija el usuario.

1. **Cliente de red** (`OnlineIconClient`):
   - solo `https` y solo el host `api.iconify.design`, fijo en el código; sin redirecciones;
   - plazo de 10 s por solicitud, respuesta de hasta 2 MB y User-Agent `reN4`, sin datos del usuario;
   - usa `/collections`, `/search?query=&limit=&prefixes=` y `/{prefix}.json?icons=a,b`;
   - sin conexión o con error, un mensaje claro en español ("No se pudo conectar con Iconify…"), nunca una excepción hacia la API;
   - el `HttpMessageHandler` se inyecta, para que los tests no salgan a la red.
2. **Licencias permitidas:** se ofrecen solo colecciones con `license.spdx` en MIT, Apache-2.0, ISC, BSD-2-Clause, BSD-3-Clause, CC0-1.0, CC-BY-3.0, CC-BY-4.0, OFL-1.1 o Unlicense. La lista de colecciones se guarda en memoria durante 24 h.
3. **Rasterizador SVG reducido** (`ReN4.Rendering`, con SkiaSharp, sin paquetes nuevos):
   - lee el `body` del icono con `XmlReader`, sin DTD ni recursos externos;
   - admite `path`, `circle`, `ellipse`, `rect`, `line`, `polyline`, `polygon` y `g`, con `fill`, `stroke`, `stroke-width`, `stroke-linecap`, `stroke-linejoin`, `fill-rule`, `opacity`, `fill-opacity`, `stroke-opacity` y `transform` (`translate`, `scale`, `rotate` y `matrix`); `currentColor` toma el color elegido;
   - cualquier otro elemento (`image`, `use`, `text`, `style`, `script`, `foreignObject`, `mask`, gradientes…) hace que el icono se rechace como "no compatible", y el buscador lo omite. Así se sanea por construcción: solo se dibuja lo que se entiende;
   - genera PNG con fondo transparente, escalado al `viewBox` del icono.
4. **Endpoints**, con la misma autenticación que el resto:
   - `GET /api/icons/online/collections`: prefijo, nombre, autor, licencia (nombre, SPDX y URL) y cantidad de iconos;
   - `GET /api/icons/online/search?q=&prefix=&limit=`: hasta 200 resultados, sin los incompatibles;
   - `GET /api/icons/online/preview/{prefix}/{name}.png?size=&color=`: miniatura dibujada por el host, de 32 a 256 px;
   - `POST /api/icons/online/save` con `{ prefix, name, color }`: dibuja el icono a 256 px y lo guarda en un pack local `iconify-<prefix>` dentro de `users/<id>/iconpacks/`, con `manifest.json` (nombre, autor y URL de la colección), `icons.json` (nombre y etiquetas) y `license.txt` (licencia, SPDX, URL y autor). Devuelve `{ packId, path }`, para que el editor siga con el flujo de T24.
   - El mismo icono con otro color se guarda como otro archivo (`<nombre>-<color>.png`). El pack sigue los límites y la escritura atómica de T24.
5. **Preferencia** `icons.online` (por defecto, activada). Si está desactivada, los endpoints responden 403 con "La búsqueda de iconos en internet está desactivada." El editor permite cambiarla.
6. **Editor:** en `IconPackPicker`, una pestaña "En internet" con:
   - buscador, filtro por colección y selector de color (por defecto blanco);
   - una rejilla de miniaturas, accesible con teclado como la de T24;
   - al elegir un icono, se guarda en el pack y queda como icono de la tecla, perilla o zona;
   - el nombre de la colección, su autor y su licencia a la vista;
   - una línea que aclare que la búsqueda sale a internet (a Iconify).
7. `docs/api-local.md` con los endpoints nuevos y la preferencia.

**Aceptación:**

- Build sin warnings y todos los tests en verde; al menos 25 tests nuevos.
- **Ningún test sale a la red:** todo pasa por un handler falso con respuestas armadas en el test.
- Casos que deben cubrir:
  - host o esquema distinto, redirección, respuesta demasiado grande y plazo vencido, todos rechazados con mensaje;
  - colección con licencia no permitida o con `palette: true`, omitida;
  - SVG con `script`, `image`, `use`, `style` o `foreignObject`, rechazado; DTD o entidad externa, rechazados sin leer archivos;
  - un trazo, un círculo y un `g` con `transform` dibujan píxeles en el lugar esperado, y `currentColor` toma el color pedido;
  - guardar dos iconos crea un solo pack con los dos, con su licencia; el mismo icono con otro color, otro archivo;
  - preferencia desactivada, 403; aislamiento entre usuarios.

## T13 · Aprobar al guardar desde el editor · *seguridad*

**Alcance:** `src/ReN4.Host/Profiles/` (`ProfileService`, `ApprovalService` y lo que haga falta para comparar versiones), `src/ReN4.Host/Api/ProfileEndpoints.cs` y sus DTO, el guardado del editor en `src/ReN4.Web/` (cliente de la API y donde hoy se llama a `PUT`/`POST /api/profiles`), los tests y `docs/api-local.md`. T14 corre en paralelo y toca `SensitiveActions.cs`: no lo modifiques; si te hace falta, explícalo en el informe.

Lo pide el plan (§8: "Los del editor autenticado se aprueban al guardar"). Hoy el usuario tiene que aprobar aparte una acción que él mismo acaba de escribir en el editor.

1. **Opción explícita del editor:** `PUT /api/profiles/{id}` y `POST /api/profiles` aceptan `?approveEdited=true`. Solo el editor la envía. Sin ella, nada cambia. La importación, duplicar, restaurar del historial, `ren4 import` y los archivos editados a mano nunca aprueban.
2. **Qué se aprueba:** al guardar con la opción, se aprueban las acciones sensibles del perfil nuevo que cumplan las dos condiciones:
   - su `ApprovalKey` no está aprobada y no estaba en la versión anterior del archivo (la que coincide con `If-Match`);
   - el JSON de la acción, sin variables expandidas, no coincide con el de ninguna acción sensible pendiente de la versión anterior. Así, cambiar una variable o mover una tecla en el editor no aprueba una acción que llegó por importación o a mano.
   - En `POST` (perfil nuevo) no hay versión anterior: se aprueban todas las aprobables.
   - Las de tipo desconocido (`Approvable: false`) nunca se aprueban.
3. **Respuesta:** `SaveResponse` suma `approved`: lista con ruta y resumen de lo aprobado. El editor muestra "Se aprobaron N acciones" y refresca el panel de aprobaciones.
4. **Registro:** cada aprobación al guardar queda en el registro con el resumen de la acción y el origen ("editor"), sin secretos ni texto escrito, como las demás.
5. **Orden:** primero se guarda y después se aprueba. Si el guardado falla (conflicto de revisión o validación), no se aprueba nada.
6. `docs/api-local.md`: el parámetro, para qué existe y que **no** deben usarlo otros clientes. T25 (configurar en lenguaje natural) dependerá de esa regla.

**Aceptación:**

- Build sin warnings y todos los tests en verde; al menos 12 tests nuevos.
- Casos que deben cubrir:
  - acción nueva escrita en el editor: queda aprobada y el motor la ejecuta;
  - acción importada sin tocar, guardada desde el editor por otro cambio: sigue pendiente;
  - acción pendiente movida a otra tecla, o con una variable cambiada: sigue pendiente;
  - `PUT` sin la opción: no aprueba nada; con `If-Match` viejo: 409 y no aprueba nada;
  - `POST` con la opción aprueba las aprobables; tipo desconocido: no;
  - aislamiento entre usuarios.

## T14 · Perillas y franja comunes a todas las páginas

**Alcance:** `src/ReN4.Core/` (modelo, validación y JSON), `schemas/profile.v1.json`, `src/ReN4.Engine/` (entrada, pintado y acciones de página), `src/ReN4.Host/Profiles/SensitiveActions.cs`, `src/ReN4.Interchange/` (importador de StreamDock y `ProfileActions`), el editor en `src/ReN4.Web/` (`ControlPanel`, `DeckView` y la edición), los tests, `docs/plan.md` §4 y `examples/profiles`. T13 corre en paralelo y toca `ApprovalService` y `ProfileEndpoints`: no los modifiques.

Hoy cada página define sus perillas y su franja, y una página sin perillas deja al usuario sin forma de volver.

1. **Modelo:** `Profile` suma `knobs` y `strip`, con la misma forma que en una página. Sigue siendo `schemaVersion: 1`, porque los campos nuevos son opcionales.
2. **Reglas de herencia**, iguales en el motor, el editor y la validación:
   - una perilla definida en la página reemplaza **entera** a la del perfil con el mismo número; si la página no la define, vale la del perfil;
   - para que una página deje una perilla vacía a propósito, la define como `{}`;
   - zonas: igual que las perillas, zona por zona;
   - `onSwipeLeft` y `onSwipeRight`: cada uno se hereda por separado.
3. **Motor:** la entrada, el pintado de zonas (título, icono y nivel) y el "zona sin acción hace lo de la perilla" usan la perilla efectiva.
4. **Acciones de página:** `page.next` y `page.previous` aceptan `wrap` (por defecto `true`): en la última página, siguiente vuelve a la primera. Con una sola página no hacen nada.
5. **Aprobaciones:** `SensitiveActions.Collect` recorre también las acciones del perfil, con rutas `/knobs/<n>/<evento>` y `/strip/...`, para que se puedan aprobar desde el editor y con `ren4 approve`. El motor las bloquea si no están aprobadas, igual que las de las páginas.
6. **Importador de StreamDock:** si todas las páginas de un perfil tienen la misma perilla (mismas acciones, título e icono), se sube al perfil y se quita de las páginas. Lo mismo con las zonas y los deslizamientos.
7. **Editor:**
   - al editar una perilla o una zona, una opción "Usar en todas las páginas" la mueve al perfil; en las páginas que no la redefinen se muestra con una marca de "común";
   - editar una perilla común desde cualquier página edita la del perfil;
   - "Solo en esta página" crea la versión propia de la página, a partir de la común.
8. `docs/plan.md` §4 y el esquema con las reglas, y un ejemplo en `examples/profiles` con perillas comunes.

**Aceptación:**

- Build sin warnings y todos los tests en verde; al menos 20 tests nuevos.
- Casos que deben cubrir:
  - perfil con perilla común y página que la redefine, y página con `{}`: el motor ejecuta y pinta lo que corresponde en cada página;
  - deslizamiento heredado por separado;
  - `page.next` con `wrap` por defecto y con `false`; con una sola página;
  - acción sensible en una perilla común: aparece en la lista de aprobaciones con su ruta, se aprueba y se ejecuta; sin aprobar, se bloquea;
  - importador: perillas iguales en todas las páginas suben al perfil, y distintas se quedan en cada página;
  - un perfil sin campos nuevos se lee y se guarda igual que antes.

## T15 y T16 · Indicador de macOS para el volumen y brillo de la pantalla del Mac

Van juntas porque las dos usan las teclas de sistema de `MediaKeys`.

**Alcance:** `src/ReN4.Platform.MacOS/` (`MediaKeys` y un control de brillo nuevo), `src/ReN4.Core/` (acciones y validación), `schemas/profile.v1.json`, `src/ReN4.Engine/` (ejecutor y nivel en la zona), `src/ReN4.Interchange/StreamDock/` (brillo de la pantalla), el editor en `src/ReN4.Web/` (`ActionKinds`, `ActionForm` y `ActionDescriber`), `src/ReN4.Host/Profiles/ActionSummary.cs` si hace falta, los tests y `docs/macos-integracion.md`. T25a corre en paralelo y mueve el catálogo de acciones del editor a Core: agrega las acciones nuevas en `ActionKinds` como hasta ahora; el coordinador las pasa al catálogo al fusionar.

1. **Teclas de sistema en `MediaKeys`:** `SoundUp` (0), `SoundDown` (1), `Mute` (7), `BrightnessUp` (2) y `BrightnessDown` (3) de `ev_keymap.h`, por el mismo camino de `NSEvent` que Play/Pausa.
2. **T15, indicador de volumen:** `audio.volume` y `audio.mute` suman `feedback`: `"silent"` (por defecto, el AppleScript de hoy) o `"system"` (teclas de sistema; macOS muestra su indicador y su sonido).
   - Con `system`, el paso lo decide macOS (1/16 por pulsación). `step` se traduce en pulsaciones: `round(|step| / 6.25)`, al menos 1, como mucho 16.
   - Después de las pulsaciones se lee el volumen con `AudioControl.GetAsync`, para que la zona siga mostrando el nivel.
   - Sin el permiso de Accesibilidad, el mismo mensaje claro que las teclas multimedia.
3. **T16, acción `screen.brightness`:** brillo de la pantalla del Mac, con `step` (±1 a ±100) o `value` (0 a 100), igual que `device.brightness`.
   - Mecanismo principal: las teclas de brillo de sistema (muestran el indicador de macOS). Funcionan con la pantalla integrada y con los monitores de Apple; `step` se traduce en pulsaciones como en el punto 2.
   - Leer y fijar un valor exacto: el framework privado `DisplayServices` (`DisplayServicesGetBrightness` y `DisplayServicesSetBrightness`), cargado con `NativeLibrary.TryLoad` y sin fallar si no está. Si no responde, `value` da un mensaje claro ("Este Mac no permite fijar el brillo exacto; usa un paso") y la zona no muestra nivel. Documentarlo como interfaz privada en `docs/macos-integracion.md`.
   - Los monitores externos que no son de Apple (DDC) quedan fuera: mensaje claro si no hay pantalla compatible.
   - No es sensible: no pide aprobación, como `device.brightness`.
   - El nivel se muestra en la zona al girar, como el volumen.
4. **Importador de StreamDock:** `touchbar.screen.brightness` (perilla), `touchbar.increasescreenbrightness` y `touchbar.decreasescreenbrightness` se convierten a `screen.brightness`; se quita `ScreenBrightnessMessage`.
5. **Editor:** "Brillo de la pantalla" en el grupo Sistema, y en volumen y silencio una casilla "Mostrar el indicador de macOS" (`feedback: system`).
6. `docs/macos-integracion.md` con los mecanismos, el permiso y los límites.

**Aceptación:**

- Build sin warnings y todos los tests en verde; al menos 15 tests nuevos.
- **Los tests no envían teclas ni cambian el volumen ni el brillo:** todo pasa por interfaces falsas. Lo que necesita el Mac real lleva `[Trait("Category", "Manual")]` y `Skip`.
- Casos: traducción de `step` a pulsaciones (1, 6, 7, 100, negativo); `feedback` por defecto y `system` en el ejecutor; `screen.brightness` con `step` y con `value` sin `DisplayServices`; validación de rangos; esquema y ejemplo; importación de las tres acciones de StreamDock; nivel en la zona tras girar.

## T25a · Configurar con IA desde cualquier chat

Primera fase del diseño en [docs/configurar-con-ia.md](docs/configurar-con-ia.md): léelo entero antes de empezar.

**Alcance:** `src/ReN4.Core/` (catálogo de acciones y guía), `src/ReN4.Web/Editing/ActionKinds.cs` (pasa a usar el catálogo), `src/ReN4.Host/Cli/` (comandos nuevos), un endpoint nuevo de importación de JSON en `src/ReN4.Host/Api/` con sus DTO, `src/ReN4.Interchange/` si hace falta para escribir los perfiles, el editor (diálogos nuevos), los tests, `docs/guia-para-ia.md` (generado), `docs/api-local.md` y `README.md` (una sección corta). T15 y T16 corren en paralelo y suman acciones a `ActionKinds`: el coordinador las pasa al catálogo al fusionar.

1. **Catálogo de acciones en Core** (`ActionCatalog`): para cada tipo, el nombre y la ayuda en español, el grupo, los parámetros (nombre, tipo, obligatorio, rango o valores permitidos, descripción), si es sensible y un ejemplo en JSON. `ActionKinds` del editor pasa a leer nombres, grupos y ayudas del catálogo. Un test compara el catálogo con `schemas/profile.v1.json`: cada tipo del esquema está en el catálogo y viceversa, con los mismos parámetros.
2. **Guía para el asistente** (`AssistantGuide.Build()` en Core) genera un Markdown autocontenido:
   - qué es reN4 y la geometría del N4E (10 teclas en 2 filas por 5, 4 perillas, 4 zonas; coordenadas `fila,columna` desde `1,1`; qué eventos tiene cada control);
   - las reglas del formato, incluidas las perillas comunes (T14), `wrap`, variables y rutas de iconos;
   - el catálogo, con un ejemplo por acción;
   - que las acciones sensibles quedan pendientes hasta que el usuario las apruebe (T13), y por qué;
   - cómo responder: un solo bloque de código JSON, un perfil o `{ "profiles": [...] }`, con ids en minúsculas; preguntar si falta un dato, como el `bundleId` de una app;
   - un ejemplo completo.
   Menos de 4 000 palabras. `docs/guia-para-ia.md` es la salida de `Build()`, y un test falla si el archivo del repositorio no coincide.
3. **Leer la respuesta de un chat** (`AssistantResponse.Extract` en Core): acepta JSON suelto, un bloque ```json (o sin lenguaje) con texto alrededor, un perfil, una lista de perfiles o `{ "profiles": [...] }`. Si hay varios bloques, toma el último que sea JSON válido. Comentarios y comas finales ya se aceptan.
4. **CLI:**
   - `ren4 guide`: imprime la guía;
   - `ren4 actions [--json]`: el catálogo;
   - `ren4 validate ... --json`: los problemas como JSON (`path`, `code`, `severity`, `message`), con código de salida distinto de cero si hay errores;
   - `ren4 import json <archivo> [--replace] [--dry-run]`: con `ren4 run` en marcha usa la API; si no, escribe directo, como `ren4 import`.
5. **API:** `POST /api/import/json` con `{ text, replace?, dryRun? }` (`text` es lo que el usuario pegó, hasta `MaxProfileBytes`):
   - extrae, valida y devuelve una vista previa por perfil: nuevo o reemplaza, problemas, acciones sensibles que quedarán pendientes y cuántas teclas, perillas y zonas define;
   - con `dryRun` no escribe nada; sin `replace`, un id existente es un error con mensaje claro;
   - con `replace`, guarda antes un respaldo `.ren4` como la importación de StreamDock, y la versión reemplazada entra al historial como `file`;
   - **nunca aprueba nada**; recarga el runtime al terminar.
6. **Editor:**
   - **"Configurar con IA"** en la barra o en la lista de perfiles: un diálogo que explica el flujo en tres pasos y un botón "Copiar instrucciones" (la guía; con una casilla, también el JSON del perfil abierto).
   - **"Pegar JSON"**: un área de texto, "Revisar" (llama a `dryRun`) y la vista previa: para cada perfil, la réplica del equipo (`DeckView`) con lo que quedará, los problemas y las acciones sensibles que quedarán pendientes; después "Guardar" o "Reemplazar" con confirmación.
   - **"Copiar errores para el asistente"**: un texto listo para pegar en el chat, con ruta, problema y lo esperado.
   - Accesible con teclado, textos en español.
7. `docs/api-local.md` con el endpoint, `README.md` con una sección corta "Configurar con un asistente de IA", y la guía generada.

**Aceptación:**

- Build sin warnings y todos los tests en verde; al menos 30 tests nuevos.
- Casos que deben cubrir:
  - catálogo frente al esquema (los dos sentidos);
  - la guía generada coincide con `docs/guia-para-ia.md` y tiene menos de 4 000 palabras;
  - el ejemplo completo de la guía se importa sin errores;
  - extracción: JSON suelto, bloque con texto alrededor, varios bloques, lista, `{ profiles }`, nada de JSON (mensaje claro);
  - `dryRun` no escribe; id existente sin `replace` da error; `replace` deja el respaldo y la entrada de historial; un perfil con errores no se escribe;
  - las acciones sensibles importadas quedan pendientes, aunque el editor guarde después (T13);
  - `ren4 validate --json` y `ren4 import json` con y sin `ren4 run`.

## T40 · Arrastrar y soltar, y menú de clic derecho · *high*

Pedido del usuario (2026-12-28): «copiar y pegar entre páginas es un periplo, ta todo escondido, hagamos drag and drop y además generemos no sé, botones o acciones al dar clic derecho sobre teclas/elementos». Aprobó la [maqueta](docs/arrastre-maqueta.html) con las opciones recomendadas: al soltar sobre una ocupada **se intercambian** y al soltar sobre otra pestaña **el editor se queda donde estaba**. Las otras opciones de la maqueta no se construyen.

Hoy: copiar y pegar solo está en «Más» de una tecla (no sirve para perillas); arrastrar solo intercambia teclas, dentro de una página y en la vista plana; en la vista 3D arrastrar solo gira el modelo; no hay menú contextual.

**Alcance:** `src/ReN4.Web/` (`Editing/`, `Components/`, `Pages/EditorPage.razor`, `wwwroot/js/`, estilos), `tests/ReN4.Web.Tests/` y `docs/editor.md`. Sin paquetes, sin cambios en el host ni en el formato de perfiles.

1. **Arrastrar** teclas y perillas (la perilla, su pantalla y su toque van juntos) en la vista plana y en la 3D. Vacía: mueve. Ocupada: intercambia. Con ⌥: copia. Un cartel junto al puntero dice qué va a pasar antes de soltar; Escape cancela.
2. **Entre páginas:** quedarse sobre una pestaña la abre; soltar sobre la pestaña la lleva a la misma posición o a la primera libre, y avisa si la página está llena.
3. **Comunes a todas las páginas:** mover o intercambiar entre comunes (o a un lugar vacío) cambia todas y lo dice; mezclando una común con una propia, cambia solo esta página.
4. **Menú** con clic derecho, ⇧F10 y un botón «⋯» del panel: copiar, pegar, duplicar, mover o copiar a otra página, cambiar imagen y texto, probar y borrar. En una pestaña abre el menú de la página.
5. **A la vista:** «Copiar», «Pegar» y «⋯» en la cabecera del panel; ⌘C, ⌘V, ⌘D y ⌫ sobre lo seleccionado (no dentro de un campo); aviso de lo copiado.
6. **Un solo Deshacer** por acción, con aviso que lo ofrece.

**Aceptación:**

- Build sin warnings y todos los tests en verde; tests de las reglas de mover, intercambiar y copiar (teclas, perillas propias y comunes, entre páginas, página llena) y de que un solo Deshacer las revierte.
- Probado en el navegador con un `REN4_HOME` temporal y `--offline`, en 3D y plana: arrastrar en la página, entre páginas, menú con ratón y teclado.
- Mover o copiar no pide aprobar de nuevo una acción ya aprobada.

---

## Próximas (se detallan antes de lanzarlas)

- **T09 · Empaquetado**, en partes que se lanzan de a una:
  - **T09a:** `.app` autocontenida para Apple Silicon con su propio .NET y las bibliotecas nativas (SkiaSharp, SQLite), y un script de armado;
  - **T09b:** LaunchAgent dentro de la sesión, `ren4 service install | uninstall | status`, y firma local con identidad estable (revisor con Opus);
  - **T09c:** icono en la barra de menús (abrir editor, perfil activo, salir);
  - **T09d:** guía de uso.

### Plan de mejoras (pedido del usuario, 2026-12-13)

Salen de la prueba con el equipo. La idea es ir sumándolas de a una; cada una se especifica (alcance, entregables y aceptación) antes de lanzarla.

- **T13 · Aprobar al guardar desde el editor.** Lo dice [docs/plan.md](docs/plan.md) §8 ("Los del editor autenticado se aprueban al guardar"), pero no está hecho: hoy el usuario aprueba aparte una acción que él mismo acaba de crear, como escribir un emoji o un comando. Al guardar desde el editor quedan aprobadas las acciones sensibles nuevas o cambiadas. Las importadas y las editadas a mano en el archivo siguen pidiendo aprobación. Toca seguridad: revisor con Opus.
- **T14 · Perillas y franja comunes a todas las páginas.** Hoy cada página define sus perillas y zonas, así que una página sin perillas deja al usuario sin forma de volver. Controles definidos en el perfil que valen para todas las páginas, y cada página puede reemplazar los que quiera. Que el importador de StreamDock y el editor lo usen. Opcional: que página siguiente dé la vuelta al llegar a la última.
- **T15 · Indicador de macOS para volumen y brillo.** Al girar la perilla, macOS no muestra su indicador porque el volumen se cambia con AppleScript. Usar las teclas de sistema (subir, bajar y silenciar) para que aparezca, como opción de la acción. Usa el permiso "Device Control and Data Access", que ya está dado. Ojo: con las teclas, el paso lo decide macOS.
- **T16 · Brillo de la pantalla del Mac.** Hoy solo existe el brillo del N4E. Nueva acción para el brillo de la pantalla del Mac, al menos la integrada (teclas de brillo o la API del sistema). Los monitores externos (DDC) quedan para después. Sumarla a una página de controles básicos en la pantalla táctil.
- **T17 · Integrada.** La opción de alternar oculta la app si está al frente. Por defecto se abre o enfoca, también al importar de StreamDock.
- **T18 · Integrada, pendiente de prueba física.** [GIF en teclas y zonas](docs/editor.md#gif-en-teclas-y-zonas).
- **T19 · Paquete inicial de perfiles.** Varios perfiles listos para usar, por ejemplo general, multimedia, desarrollo y reuniones, con teclas, perillas y franja. Se instalan desde el editor con algo como "Agregar perfiles de ejemplo". Depende de T14 y T16.
- **T20 · Revisión de UI y accesibilidad completada.** [Informe y criterios de aceptación](docs/revision-editor.md).
  - **T20a · Alta.** Evitar que los avisos cubran controles.
  - **T20b · Alta.** Resumir reemplazos y acciones pendientes antes de guardar.
  - **T20c · Media.** Mejorar pestañas, selección y alcance en ventanas angostas.
  - **T20d · Media.** Selector de apps y búsqueda general de iconos integrados. Queda unificar las entradas de importación.
  - **T20e · Media.** Mejorar los mensajes de problemas y las fechas del historial.

- **T21 · Sonidos de Discord (investigar).** Teclas que reproducen sonidos de la soundboard de Discord, o una integración configurable parecida. Primero investigar qué permite Discord: soundboard, atajos de teclado propios, API para bots o RPC local, y los límites de sus términos. Después, proponer cómo configurarlo desde el editor. Solo investigación hasta que el usuario elija un camino.
- **T22 · Capas por app: cambio parcial al abrir una app.** Hoy un perfil ligado a una app reemplaza todo. La idea es una capa que cambia solo algunas teclas y deja fijo el resto, por ejemplo la pantalla táctil y las perillas. Ejemplo con VS Code: búsqueda general, buscar archivo, nueva terminal y abrir Claude Code. Evaluar el modelo: un perfil base más capas por app que heredan lo que no definen. Se apoya en T14, que trae los controles comunes a nivel de perfil. Primero un diseño corto para acordar con el usuario.

- **T25 · Configurar en lenguaje natural (pedido del usuario, 2026-12-16).** Es uno de los motivos del proyecto: configurar el equipo diciendo lo que se quiere ("en la perilla 2 el brillo del Mac, y una página para reuniones con silenciar el micrófono") en lugar de aprender el editor y hacer clic en todo, como pasa con StreamDock. Primero un diseño corto para acordar con el usuario. Caminos a evaluar: un servidor MCP local que expone la API de `ren4` (listar perfiles, leer y escribir con validación, buscar acciones e iconos, vista previa) para que Claude u otro asistente configure; y comandos de la CLI pensados para eso. Lo que se cree así sigue la regla de aprobación de las acciones sensibles (§8 y T13). Toca seguridad: revisor con Opus. **Decidido con el usuario (2026-12-16):** el MCP usa el SDK oficial de C# (`ModelContextProtocol`, de Microsoft con Anthropic); el coordinador lo agrega a la caché local y a `Directory.Packages.props` al lanzar T25d. El listado de apps instaladas es opcional: el editor lo activa con un aviso ("reN4 va a leer la lista de apps instaladas para elegirlas en las teclas y traer al frente la que ya está abierta, sin abrir otra") y un botón de aceptar; sin aceptar, no se lee. La lista no sale de la máquina.
- **T26 · Iconos desde una fuente pública.** El usuario no tiene packs. Buscar iconos en un catálogo público con licencias abiertas (por ejemplo Iconify, Lucide, Tabler o Material Symbols), elegir y descargar desde el editor, y guardarlos como un pack local con su licencia. Son solicitudes de red, así que hay que definir el host permitido, el tamaño máximo, sanear los SVG y registrar el origen. Encaja con T25: "ponele un icono de micrófono".

- **T27 · [Teclas y perillas con estados](docs/estados.md).**
  - **T27a integrada.** Cambiar al tocar, aspecto y acción por estado, con herencia de la base.
  - **T27b integrada.** Según el sistema. Silencio, app al frente, app abierta y reproducción en Música o Spotify. Para otras apps, T29.
  - **T27c integrada.** Alternancia local, silencio y acciones por estado en formatos compatibles. Si falta información o el complemento controla el cambio, se conserva el aspecto visible y se avisa. [Formatos y límites](docs/formato-streamdock.md#estados-de-teclas-y-perillas).
- **T28 · GIF en teclas y zonas (pedido del usuario, 2026-12-16).**
  - **T28a integrada.** Búsqueda sin conexión en el perfil y todos los packs. El motor adapta el original para cada pantalla y reduce los cuadros. Los clips extremos pueden quedar recortados o estáticos. [Límites y prueba pendiente en el N4E](docs/editor.md#gif-en-teclas-y-zonas). Queda evaluar videos cortos.
  - **Fuentes:**
    - **[GIPHY integrado en línea](docs/editor.md#gif-de-giphy).** El perfil conserva solo el ID según la [guía de integración](https://developers.giphy.com/docs/api/). Verificado con servicio y Llavero simulados. Pendiente probar con clave real y N4E.
    - **T28b integrada.** Búsqueda general o filtro «Solo animados» para SVG Spinners y Line MD. Se convierten animaciones numéricas compatibles a WebP con transparencia. Quedan fuera la animación de rutas, las referencias entre eventos y los efectos que el rasterizador no admite.
    - **Tenor (Google):** [sin acceso para clientes nuevos desde enero de 2026](https://developers.google.com/tenor/guides/quickstart?hl=es).
    - **Wikimedia Commons:** abierta y sin clave, pero pocos GIF útiles.
  - Encaja con T25: "ponele un GIF de fuego a la tecla de deploy".
- **T30 · Biblioteca de plantillas (integrada el 2026-12-23).** Incorporar al editor una galería local con vista previa de las páginas, las teclas y las perillas. Empezar con [Escritorio](examples/escritorio.ren4). Ofrecer una copia editable con nombre propio, detectar apps que necesiten ajustes y mostrar las acciones pendientes de aprobación. Permitir guardar y reutilizar una plantilla propia sin incluir aprobaciones, claves ni historial.
- **T29 · Lo que suena ahora, en una tecla o en la franja (para analizar).** Un tipo de tecla o de zona que muestra el título, el artista, la carátula y el avance de lo que se reproduce, y un uso como estado de T27. Música y Spotify salen por AppleScript (público). Para cualquier otra app, como YouTube en el navegador, solo hay una vía no pública (ver [docs/macos-integracion.md](docs/macos-integracion.md) §3.10): queda desactivada hasta que el usuario lea un aviso y lo acepte, y si no acepta, no se instala ni se ejecuta nada. Abre la puerta a otras teclas de información, como hora, CPU o temperatura.

### T34 · Rediseño del sitio

Plan aprobado el 2026-12-24, con sus etapas y criterios: [docs/rediseno.md](docs/rediseno.md). Estas fueron las observaciones de partida.

**Elegir la imagen de una tecla (2026-12-24)**

- **No se entiende qué pestaña está elegida** en «Buscar GIF» («Perfil y packs» y «GIPHY»). Causa: `GifPicker.razor` marca la elegida con `disabled`, así que se ve atenuada, como si no estuviera disponible (`.btn:disabled` en `app.css`). El diálogo de importar ya usa pestañas con `role="tab"` y la clase `active`.
- **El usuario termina buscando los GIF de GIPHY en otro buscador.** Hipótesis del coordinador: «Buscar iconos en internet» (Iconify) queda a la vista en el panel, y GIPHY está escondido detrás de «Buscar GIF» y de su segunda pestaña. Hoy hay cuatro entradas («Subir imagen», «Mis packs», «Buscar GIF» y el buscador de Iconify).
- **Pedido:** unificar la búsqueda de imágenes. Continúa lo que dejó pendiente T20d.

### T35 · Paleta de colores del editor

Pedido del usuario (2026-12-24): los colores son genéricos, sin contrastes notorios, todo parece lo mismo y no resalta lo que tiene que resaltar. El modo oscuro es la prioridad. No sabe qué paleta quiere: primero se le muestran propuestas para comparar y después se aplica la que elija. El usuario eligió Lima y pidió poder alternar: las tres propuestas quedaron como temas. Evaluación, colores y etapas: [docs/paleta.md](docs/paleta.md).

Orden propuesto: T23 y T24 (paridad con StreamDock, pedido del 2026-12-14) → cerrar T10 (hecho el 2026-12-16) → T13 y T14 (arreglos chicos que se notan en el uso diario) → T15 y T16 → T17 → T20 → T18 → T19 → T22. T18 → T27 → T28 (estados y GIF, pedido del 2026-12-16), T29 para analizar. T25: el usuario decide dónde entra; el diseño de T25 puede hacerse en paralelo. T21 cuando haya tiempo para investigar. T09 (empaquetado) puede ir antes o después: lo decide el usuario.

## T36 · Imágenes del Mac (T34, etapa 4) · *high*

Un solo selector de imágenes dentro del panel: [diseño](docs/rediseno.md#4-un-solo-selector-de-imágenes) y [criterios de la etapa 4](docs/rediseno.md#etapa-4--imágenes-del-mac-hecha). Las fuentes de internet se unifican en la etapa 5; hasta entonces **no se pierde ninguna función de hoy**.

**Alcance:** en `src/ReN4.Web/`, `IconEditor.razor`, `IconPackPicker.razor`, `GifPicker.razor` y los componentes nuevos, la lógica en `Editing/`, el cliente y los modelos de la API, un módulo JS y los estilos; en `src/ReN4.Host/`, `IconPacks/`, `Api/IconPackEndpoints.cs`, `Api/ProfileEndpoints.cs` (solo la miniatura) y sus DTO; lo necesario en `src/ReN4.Rendering/`; los tests de esos proyectos; `docs/api-local.md`, `docs/editor.md` y las casillas de la etapa 4 en `docs/rediseno.md`.

1. **Búsqueda en todos los packs:** `GET /api/iconpacks/search?q=&alt=&type=all|icons|gifs&pack=&offset=&limit=`.
   - Busca en nombre, etiquetas, ruta y nombre del pack, sin distinguir mayúsculas ni tildes. Coincide si están todas las palabras de `q` **o** todas las de `alt` (la traducción que hace el editor con `IconQuery`, para que «musica» encuentre «music»).
   - `gifs` son las imágenes animadas: GIF y WebP animado. `icons`, el resto. Cada resultado dice si es animado.
   - Paginado, con total y `limit` máximo 100. Un pack con errores o que sea un enlace simbólico no rompe la búsqueda. Mismos límites de `q` que hoy.
   - `/api/iconpacks/gifs` se puede reemplazar por este si nada más lo usa.
2. **Miniaturas quietas:** el host entrega el primer cuadro, en PNG de hasta 128 px, de una imagen animada de un pack y de los assets de un perfil. Con los límites de `ImageLimits`, las mismas reglas de rutas que los endpoints actuales y la misma autenticación. Una imagen que no se puede leer da un error claro, nunca un 500.
3. **El selector**, en la parte «Imagen» del panel (teclas, perillas, zonas y estados), con los textos del diseño (español rioplatense):
   - la imagen actual y «Quitar imagen»;
   - un campo (`type="search"`, con el foco al abrir) y los filtros «Todo», «Iconos» y «GIF»;
   - «En este perfil · N» (imágenes que usa el borrador) y «En mis packs · N», con selector de pack («Todos» por defecto), «Ver más» y, al elegir un pack, su autor y licencia;
   - zona «Arrastrá o pegá una imagen acá», «Subir archivo» e «Importar un pack» (la ventana actual queda solo para importar);
   - los textos de «No hay nada guardado» y «Nada en el Mac»;
   - «Cómo se ve la imagen» y la velocidad de animación siguen disponibles.
   - El texto y el filtro se conservan al cambiar de tecla mientras el editor siga abierto.
4. **Internet, hasta la etapa 5:** debajo, plegado, «Buscar en internet» con el buscador de Iconify actual (incluidos color, «Solo animados» y desactivarlo) y un botón «GIF de GIPHY» que abre solo GIPHY. Sin «Mis packs» ni «Buscar GIF» como entradas aparte.
5. **Elegir:** un clic aplica al borrador y el selector sigue abierto.
   - Mientras se copia, la tecla conserva la imagen anterior y las demás no se vuelven a cargar ni parpadean (revisar `AssetVersion`).
   - Gana lo último elegido: si se elige B mientras A se copia, queda B. Cambiar de tecla, perfil o estado nunca aplica la imagen al control equivocado.
   - Aviso «Imagen aplicada a … Guardá el perfil para conservarla.» con «Deshacer», que solo aparece mientras deshacer revierte esa imagen. Cada elección es un solo paso de deshacer.
   - Mientras se aplica se usa `aria-disabled`, sin perder el foco.
6. **Arrastrar y pegar:** mismo camino que «Subir archivo» (mismos formatos, 32 MB y mensajes).
   - Soltar en cualquier parte del selector; se toma la primera imagen.
   - Pegar una imagen funciona con el selector abierto; pegar texto en un campo sigue igual.
   - Soltar un archivo fuera del selector nunca hace que el navegador lo abra ni se pierda el borrador.
   - No rompe el arrastre de teclas y páginas. Sin scripts en línea (CSP).
7. **Teclado:** ↓ pasa del campo a los resultados, las flechas recorren cada sección, Enter o espacio eligen y Escape vuelve al panel (con texto en el campo, primero lo borra).
8. **GIF:** miniaturas quietas; se mueve una sola a la vez, al pasar el puntero o enfocarla.

**Aceptación:**

- Build sin warnings y todos los tests en verde; al menos 25 tests nuevos, con packs e imágenes generados en carpetas temporales y sin red.
- Los criterios de la [etapa 4](docs/rediseno.md#etapa-4--imágenes-del-mac-hecha). La lógica (filtro del perfil, «gana lo último», cuándo se ofrece «Deshacer», teclado) vive en clases de `Editing/` con tests.
- Abrir el selector y escribir no hace ninguna solicitud a internet.
- Verificado en el navegador con un `REN4_HOME` temporal y `--offline`, a 1350×900 y 600 px, en claro y oscuro.

## T37 · Imágenes de internet (T34, etapa 5) · *high*

Iconify y GIPHY se suman al campo del selector de T36 y desaparecen las entradas viejas: [diseño](docs/rediseno.md#4-un-solo-selector-de-imágenes) y [criterios de la etapa 5](docs/rediseno.md#etapa-5--imágenes-de-internet-hecha). **No se pierde ninguna función de hoy.**

**Alcance:** en `src/ReN4.Web/`, `IconEditor.razor`, `ImageResults.razor`, `OnlineIconSearch.razor`, `GiphyPicker.razor`, `GiphyDialog.razor` y los componentes nuevos, la lógica en `Editing/`, el cliente y los modelos de la API, `wwwroot/js/images.js` y los estilos; en `src/ReN4.Host/`, `Api/GiphyEndpoints.cs` (miniatura quieta), `Api/OnlineIconEndpoints.cs` y lo que use `StillThumbnails`; en `src/ReN4.Rendering/`, lo necesario para las miniaturas quietas; los tests de esos proyectos; `docs/api-local.md`, `docs/editor.md` y las casillas de la etapa 5 en `docs/rediseno.md`.

1. **Un solo campo.** Escribir sigue buscando solo en el Mac. Enter y el botón «Buscar en internet» consultan las fuentes del filtro: «Todo», las dos; «Iconos», solo Iconify; «GIF», solo GIPHY. Iconify recibe el término traducido (`IconQuery`) y GIPHY, el original.
   - Bajo el campo, un aviso dice a quién se envía: solo las fuentes que de verdad van a recibir el texto según filtro, preferencia, clave y largo.
   - Con el campo vacío se ofrecen las sugerencias actuales (también las de iconos animados); elegir una la escribe en el campo y busca.
2. **Qué sale a internet.** Nada al abrir, al escribir, al cambiar de filtro, al conectar GIPHY ni al activar Iconify. Solo con Enter, el botón, una sugerencia o «Ver más» (y «Reintentar», «Solo animados», que reenvía el último término enviado, y el color, que redibuja los iconos ya listados). Los resultados en línea no sobreviven al cierre del selector: reabrirlo no pide nada a GIPHY ni a Iconify.
3. **Secciones.** Debajo de «En mis packs», primero Iconify y después GIPHY, cada una con su estado: buscando, resultados, sin resultados, error con «Reintentar», sin activar o sin clave. Cada fuente tiene su propio «gana lo último» y llega a su ritmo.
   - Una fuente consultada reserva el alto de su primera tanda (dos filas) desde que sale la solicitud y lo mantiene con resultados, error o vacío. «Ver más» muestra más de lo ya recibido.
   - El encabezado dice qué término se envió. Al editar el campo los resultados siguen; al vaciarlo desaparecen.
   - Cambiar de filtro oculta o muestra secciones sin consultar nada.
   - Junto a Iconify: color, «Solo animados» y el autor y la licencia de la colección del icono enfocado, todo sin cambiar de alto. Color y «Solo animados» se recuerdan mientras el editor esté abierto.
   - Junto a GIPHY: el logo «Powered by GIPHY», el crédito de cada GIF y el aviso de que se guarda una copia y la guía de GIPHY lo prohíbe.
   - Textos de la [tabla del diseño](docs/rediseno.md#4-un-solo-selector-de-imágenes) para fuente caída, sin clave («Conectar GIPHY»), desactivada («Activar») y más de 50 caracteres. Iconify tiene además su límite de 100.
4. **«Fuentes en internet»**, plegado al final: activar o desactivar Iconify y conectar GIPHY (campo de clave, archivo `.key`, enlace para obtenerla y Llavero) o «Desactivar y borrar clave», que pide confirmación. «Conectar GIPHY» abre esta parte con el foco en la clave. Al conectar, el texto del campo sigue ahí.
5. **Elegir.** Todo pasa por `ImageChoice`: gana lo último, un paso de deshacer y nunca en otra tecla. Un GIF de GIPHY se descarga y se copia por ese camino (`GifTransfer` se va). Mientras se copia o descarga se puede «Cancelar». «Guardar GIF en el perfil» sigue igual.
   - La imagen pulsada no se mueve al aplicarse: nada de lo que está arriba cambia de alto por elegir (la fila actual, «En este perfil», «En mis packs»).
6. **Miniaturas quietas** también en internet y una sola en movimiento, al pasar el puntero o enfocarla; con movimiento reducido, ninguna.
   - GIPHY: el host entrega además la URL quieta (`*_still`), con la misma validación que la animada.
   - Iconify animado: `?still=true` en la miniatura del host.
   - Una miniatura quieta **nunca queda vacía**: los `line-md` empiezan en blanco, así que hay que elegir un cuadro con dibujo, también para los ya guardados en packs y perfiles.
7. **Teclado:** ↓ pasa del campo a los resultados y las flechas recorren también las dos secciones nuevas. Los controles que desaparecen o se ocupan no pierden el foco (`aria-disabled`).
8. **Menores de T36:** elegir en Iconify no espera a que se recargue la lista de packs, y esa recarga no vuelve a la primera página ni quita lo que estaba a la vista.
9. **Se quita** «Buscar en internet» plegado, la ventana de GIPHY y lo que quede sin uso.

**Aceptación:**

- Build sin warnings y todos los tests en verde; al menos 25 tests nuevos, con proveedores simulados y sin red.
- Los criterios de la [etapa 5](docs/rediseno.md#etapa-5--imágenes-de-internet-hecha). La lógica (qué fuente se consulta y con qué término, estados por fuente, «gana lo último», qué se avisa, cuántas se muestran) vive en clases de `Editing/` con tests.
- Con tests: abrir, escribir, cambiar de filtro y conectar GIPHY no hacen ninguna solicitud de búsqueda ni de miniatura en línea.
- Verificado en el navegador con un `REN4_HOME` temporal y proveedores simulados (`HostOptions.OnlineIconsHandler` y `GiphyClient`, con un lanzador temporal fuera del repo), con demoras de 0, 400 y 2500 ms, a 1350×900 y 600 px, en claro y oscuro.

## T38 · Índice de atajos comunes

Pedido del usuario (2026-12-28): configurar el zoom en la perilla 3 le llevó más de 5 minutos. El buscador no dio nada con «zoom», «display» ni «reestablecer», y en «Ver todas las acciones» la letra de los títulos se pierde. «Zoom» hoy existe solo al buscar en «Al girar», y ⌘0 no existe.

**Alcance:** en `src/ReN4.Web/`, `Editing/ActionSearch.cs` y un archivo nuevo para el índice, `ActionFinder.razor`, `ControlPanel.razor` y `ActionPart.razor` en lo necesario, y los estilos; `tests/ReN4.Web.Tests/`; `docs/editor.md`. Sin paquetes, sin red y sin cambios en el host ni en el formato de perfiles.

1. **Índice de atajos comunes** de macOS, en un solo lugar del código, con categoría, nombre, atajo, texto para la tecla y palabras en español e inglés. Categorías: Zoom, Edición, Navegador, Ventanas y escritorios, Finder, Captura y Sistema. Incluye los que hoy ya están. Solo atajos que valen en todo el sistema o en casi cualquier app; **nada propio de una app** (VS Code, Zoom, Meet…). Cada atajo debe poder ejecutarse con las teclas de `KeyCodes`.
2. **Sinónimos:** «restablecer», «reestablecer», «resetear», «reset», «tamaño original» y «100» encuentran ⌘0; «display» y «monitor» encuentran el brillo de la pantalla; «zoom», «acercar», «alejar», «agrandar» y «achicar» encuentran el zoom.
3. **Resultados relacionados:** «zoom» ofrece acercar (⌘+, `cmd+=`), alejar (⌘−) y restablecer (⌘0) desde cualquier parte: tecla (al presionar, al mantener, al soltar), perilla (presionar, cada lado, girar), pantalla y estados. En un lado de la perilla va primero el que corresponde a ese lado. Lo mismo para los demás grupos con pares.
4. **Combinaciones para perilla:** en cualquier parte de una perilla (no en teclas, y sin mezclar estados), una sola elección configura girar y presionar. Como mínimo «Zoom completo» (⌘− y ⌘+, presionar ⌘0), volumen (presionar silencia), música (presionar reproduce o pausa) y pestañas del navegador. El detalle dice qué hará cada gesto y avisa si reemplaza algo que ya tenía. Un solo Deshacer revierte todo.
5. **Explorar sin escribir:** «Ver todas las acciones» incluye el índice por categorías, con el atajo a la vista. En «Al girar», que hoy no tiene esa lista, se pueden ver todos los pares y combinaciones. Se usa con teclado.
6. **Letra:** el título «Ver todas las acciones», los títulos de cada grupo y sus opciones se leen de un vistazo (tamaño de texto normal o mayor y contraste de texto principal, no atenuado), en los temas Lima, Medianoche y Brasa, claro y oscuro.

**Aceptación:**

- Build sin warnings y todos los tests en verde; al menos 15 tests nuevos.
- Casos: «zoom», «restablecer», «reestablecer», «display», «acercar» y «cmd 0» en tecla, al presionar una perilla y en cada lado; «Zoom completo» deja las tres acciones y un Deshacer las quita; ningún atajo del índice usa una tecla que `KeyCodes` no conozca ni está repetido; las búsquedas que hoy funcionan siguen dando lo mismo en primer lugar.
- Verificado en el navegador con un `REN4_HOME` temporal y `--offline`, a 1350×900 y 600 px.

Nota: los atajos con signos (⌘+, ⌘−) se aprietan por posición física de un teclado US. El usuario usa «ABC», así que coinciden; con otra distribución habría que revisarlo aparte.

## T39 · Buscador de iconos que entiende lo que se escribe · *high*

Pedido del usuario (2026-12-28): «cuesta encontrar cosas». Buscó `fast foward` (le faltaba una «r») y salió **un** icono; con `fast forward` hay 122 usables. `adelantar` da cero. «next» trae ▸| y él quería ▸▸. Aprobó una maqueta: corregir y avisar qué se entendió, resultados separados por idea, filtro de relleno o línea y cuadrícula compacta. La fuente sigue siendo Iconify.

Causas en el código de hoy: `IconQuery` traduce unas 25 palabras y solo si son toda la búsqueda; no corrige nada; se hace una sola búsqueda por texto en todas las colecciones, y los primeros resultados son variantes de una misma familia.

**Alcance:** en `src/ReN4.Web/`, `Editing/` (`IconQuery`, `ImageText`, `OnlineImageSearch`, `OnlineSource` y los archivos nuevos), `ImageResults.razor`, `IconifySection.razor`, `PickerNavigation` en lo necesario, el cliente de la API y los estilos; en `src/ReN4.Host/`, `Api/OnlineIconEndpoints.cs` y `OnlineIcons/` para aceptar una lista de colecciones; los tests de esos proyectos; `docs/editor.md` y `docs/api-local.md`. Sin paquetes, sin cambios en el formato de perfiles y sin servicios nuevos. GIPHY no cambia: sigue recibiendo el texto tal como se escribió.

1. **Entender el texto**, sin red, en una clase de `Editing/` con tests.
   - Un diccionario propio español → inglés por **ideas**: nombre en español, palabras y frases en español e inglés que la piden, nombres con los que Iconify la conoce (por ejemplo ▸▸ `fast forward`, ▸| `skip next` y `skip forward`) e ideas cercanas. Al menos 150 ideas, pensadas para un equipo de teclas: reproducción y audio, micrófono y cámara, pantalla y brillo, ventanas y sistema, archivos, navegador, comunicación, flechas, casa, clima, desarrollo y juegos. Escrito a mano: nada copiado de fuentes sin licencia permisiva.
   - Frases y palabras sueltas: «bajar volumen», «silenciar micrófono» y «pantalla completa» se entienden aunque no sean una sola palabra; con o sin tildes y mayúsculas.
   - **Errores de tipeo**: una letra cambiada, de más, de menos o dos invertidas, en palabras de 5 letras o más que no se conozcan. La revisión lo acotó, porque «corregía» palabras y marcas válidas: la primera letra tiene que coincidir, una letra cambiada solo cuenta desde 6 letras y, ante la duda, se busca además lo escrito. «fast foward» → «fast forward». Una palabra desconocida y sin parecido (una marca, un nombre) se busca tal cual. Las palabras conocidas nunca se «corrigen».
2. **Buscar por ideas.** Primero la que se pidió y después las cercanas: hasta 3 grupos y 6 nombres en total. «next» y «siguiente» muestran primero ▸| y después ▸▸; «adelantar» y «fast foward», primero ▸▸ y después ▸|. Un texto que no está en el diccionario es un solo grupo, como hoy. Como mucho 3 búsquedas a la vez contra el host, y «gana lo último» sigue valiendo para todo el conjunto. Si falla una parte, se muestra lo que llegó.
3. **Primero las mejores colecciones.** La búsqueda pide una lista corta de colecciones de buena calidad y licencia permitida (elegirla y dejarla en un solo lugar). Si un grupo no encuentra nada ahí, se busca en todas. Un botón «Buscar en todas las colecciones» permite ampliar a mano.
   - El host acepta `prefixes` (lista separada por comas, con un máximo), valida cada nombre, descarta las colecciones no permitidas y mantiene `prefix` como hoy.
4. **Menos repetidos.** Las variantes del mismo dibujo en una familia (`-outline`, `-rounded`, `-sharp`, `-light`…) se juntan: como mucho una de relleno y una de línea por familia y nombre. Los primeros resultados de un grupo son de colecciones distintas, y el nombre exacto va antes que los parecidos.
5. **Ver y filtrar.**
   - Bajo el título de Iconify se dice qué se entendió y qué se corrigió, con «Buscar lo que escribí» para mandar el texto sin interpretar.
   - Filtro **Todos / Relleno / Línea**, que no vuelve a buscar.
   - Cada grupo con su título en español, dos filas y su «Ver más».
   - Cuadrícula compacta (celdas de unos 64–72 px, sin nombre a la vista; el nombre y la colección en `title` y para lectores de pantalla) en Iconify, «En este perfil» y «En mis packs». GIPHY queda como está. Las flechas del teclado siguen las columnas que de verdad se ven.
6. **Lo local entiende lo mismo:** «En este perfil» y «En mis packs» usan la palabra corregida o traducida, además del texto escrito.
7. **Se conserva de T37:** nada sale a internet al escribir; los avisos de a quién se envía; color, «Solo animados», autor y licencia; las miniaturas quietas; el alto reservado; y el teclado.

**Aceptación:**

- Build sin warnings y todos los tests en verde; al menos 30 tests nuevos, sin red.
- Con tests: «fast foward», «adelantar», «siguiente», «next», «bajar volumen», «silenciar microfono», «pantalla completa», una marca desconocida y las palabras que `IconQuery` traduce hoy (siguen dando el mismo término en primer lugar); ninguna palabra conocida se corrige; ningún término se repite entre los grupos de una búsqueda; agrupado de variantes; `prefixes` en el host con nombres inválidos, colecciones no permitidas y lista demasiado larga.
- Verificado en el navegador con un `REN4_HOME` temporal y proveedores simulados, a 1350×900 y 600 px.
