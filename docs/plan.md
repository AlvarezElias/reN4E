# reN4: plan

**Objetivo:** que configurar y usar el N4 sea rápido, predecible y agradable.

La evidencia y las alternativas están en [docs/investigacion.md](investigacion.md).

## 1. Decisiones

| Tema | Decisión | Motivo |
|---|---|---|
| Base | Proyecto propio en C#, **portando el núcleo de FreeDock** (MIT) | Es lo más cercano a lo que buscamos; su protocolo y su conexión fueron probados en un N4 real |
| Lenguaje | C# / .NET 11 | Alcanza (medido en la fase 0) y comparte código con el editor |
| USB en macOS | **IOKit directo**, sin HIDAPI | Ninguna biblioteca nativa extra. HIDAPI queda para Windows y Linux |
| Imágenes | ImageIO de macOS en la sonda; ImageIO o SkiaSharp se decide en la fase 1 | ImageIO no agrega dependencias; SkiaSharp sirve en todos los sistemas |
| Ejecución | Programa local en segundo plano (`ren4`) | El navegador no puede abrir programas ni funcionar cerrado |
| Editor | Blazor WebAssembly, servido por `ren4` | Sin instalar otra app; funciona también en Safari y Firefox |
| Configuración | **JSON + JSON Schema** | Autocompletado, validación y cambios fáciles de revisar en Git |
| Intercambio | `.ren4`: ZIP con manifiesto, perfiles, imágenes y GIF | Un solo archivo portable |
| Plataforma | Primero macOS; Windows y Linux después | Es donde está tu equipo; lo específico de cada sistema queda separado |
| Licencia | MIT (por confirmar) | Compatible con las referencias MIT, conservando sus avisos |

**"Sin instalar nada"** significa sin driver, sin .NET y sin app de escritorio aparte. Sí habrá que abrir `ren4`, darle permisos de macOS para ciertas acciones y, si quieres, iniciarlo con la sesión.

### Cómo se usa: la experiencia de Keychron Launcher, adaptada

[Keychron Launcher](https://www.keychron.com/blogs/news/keychron-launcher-guide) es una página web que habla con el teclado por WebHID y **guarda la configuración en el teclado**, porque su firmware sabe ejecutar teclas y macros. El N4E no funciona así: en todas las referencias revisadas solo envía eventos y el programa del Mac ejecuta las acciones. Además, si deja de recibir la señal de vida (`CONNECT`), vuelve a su pantalla propia.

Por eso copiamos la experiencia, no el mecanismo:

1. `ren4` se inicia con la sesión y queda como icono en la barra de menús.
2. "Configurar" abre el editor en el navegador. No hay que elegir el equipo ni dar permisos de WebHID: `ren4` ya lo tiene conectado.
3. Cada cambio se ve en el N4E al instante y queda guardado en archivos JSON.
4. Para llevar la configuración a otra máquina: exportar `.ren4` e importarlo allí.

Opcional, para después de la v1: publicar el mismo editor como página estática para editar archivos `.ren4` sin `ren4`, por ejemplo desde otra computadora.

### ¿Swift en vez de C#?

| | Swift | C# |
|---|---|---|
| APIs de Apple: barra de menús, apps activas, atajos, Llavero, inicio con sesión | Directas | Por interoperabilidad (P/Invoke); ya funciona para USB |
| Editor web | Habría que escribir los modelos dos veces: Swift y web | **Los mismos modelos y validaciones en el programa y en Blazor** |
| Windows y Linux más adelante | Reescribir | Cambiar solo la capa del sistema |
| Firma y notarización | Integradas en Xcode | Script propio, una sola vez |
| Tamaño y memoria | Menores | Algo mayores; Native AOT ayuda |

**Decisión: C#.** La ventaja de Swift es real, pero se concentra en una capa delgada: ~6 integraciones del sistema. El resto del producto (modelos, motor, protocolo, editor y validación) gana más compartiendo código con Blazor. Si alguna integración resulta muy incómoda desde C#, por ejemplo la barra de menús, se escribe **solo esa pieza** como un ayudante pequeño en Swift.

El estilo visual no depende de esto: la interfaz principal es web, así que puede parecerse a macOS (tipografía del sistema, translucidez, modo oscuro) sin estar atada a las guías de Apple.

### Segundo editor para macOS

La [evaluación de SwiftUI](editor-swiftui.md) estudia una interfaz nativa que comparte el host en C#. Queda propuesta para decidir después de probar un prototipo.

### Qué tomamos de FreeDock

FreeDock suma ~900 KB de Python. Se porta el **núcleo**, no todo:

| Se porta a C# | Se reemplaza | Se deja para después |
|---|---|---|
| Protocolo, conexión, resincronización y reconexión (**hecho**) | Interfaz de escritorio → editor Blazor | Integraciones con juegos |
| Modelo del panel y mapa de controles (**hecho**) | Acciones de Windows y Linux → macOS primero | Soundboard e iluminación RGB |
| Motor de páginas, acciones y widgets | Formato de perfil → nuestro JSON con esquema | Integraciones de IA |
| Pintado de teclas, animaciones e importador de StreamDock | | |

Cada archivo portado conserva el aviso de origen, y [THIRD_PARTY_NOTICES.md](../THIRD_PARTY_NOTICES.md) incluye la licencia MIT de FreeDock.

## 2. Qué debe mejorar

| Molestia | Solución | Meta |
|---|---|---|
| Armar perfiles lleva tiempo | Arrastrar, copiar, deshacer, plantillas, variables y edición múltiple | Crear un perfil de 10 teclas en menos de 3 min |
| Una configuración errónea rompe algo | Validación con ubicación exacta; sigue activa la última versión válida | Ningún archivo inválido reemplaza la configuración activa |
| Se pierden cambios | Guardado atómico, historial y control de conflictos | Recuperar una versión en menos de 30 s |
| Cuesta migrar | Importador con vista previa e informe | Ninguna acción se descarta sin aviso |
| El equipo se desconecta | Reconexión automática y `ren4 doctor` | 20 reconexiones seguidas sin reiniciar `ren4` |
| No se sabe por qué falló una tecla | Botón "Probar", estado en la tecla y registro | Todo fallo muestra causa y acción |
| Los GIF consumen demasiado | Caché, límite de FPS y pausa al suspender | Límite de CPU definido con datos de la fase 0 |

## 3. Arquitectura

```text
 Navegador: editor Blazor WASM        Tus archivos JSON / Git
        │ HTTP + WebSocket local               │ recarga en caliente
        ▼                                      ▼
 ┌────────────────────────── ren4 ──────────────────────────┐
 │ API segura → Configuración validada → Perfiles y páginas │
 │                                         │                │
 │ Acciones ← Motor de eventos       Imágenes y GIF         │
 │    │              ▲                     │                │
 │ macOS             └── Protocolo N4E ◄───┘                │
 └──────────────────────────┬───────────────────────────────┘
                            │ USB HID 0xFFA0
                           N4E
```

```text
src/
  ReN4.Core/            modelos, validación, migraciones (compartido con WASM)
  ReN4.Storage/         SQLite: usuarios, preferencias, aprobaciones, historial
  ReN4.Device/          protocolo, mapa del N4E, transporte y simulador
  ReN4.Rendering/       texto, iconos, JPEG y GIF (SkiaSharp)
  ReN4.Actions/         motor y acciones independientes del sistema
  ReN4.Platform.MacOS/  atajos, apps, audio, app activa y Llavero
  ReN4.Host/            programa, API, CLI y archivos del editor
  ReN4.Web/             editor Blazor WebAssembly
tools/
  ReN4.Probe/           sonda de la fase 0 (ren4-probe) y capturas de eventos
schemas/  examples/  tests/
```

Reglas de diseño:

1. **Un solo componente escribe en el USB**, con cola. Si la pantalla se atrasa, descarta cuadros intermedios de GIF, nunca comandos.
2. **Cada modelo se describe con datos** (IDs, tamaños, rotación y firmware). Agregar otro no debería cambiar el motor.
3. **Las acciones no bloquean** la lectura de teclas. Tienen límite de tiempo y se pueden cancelar.
4. **El simulador usa la misma interfaz que el N4**, para desarrollar y probar sin el equipo.

## 4. Archivos de configuración

Los perfiles son JSON por usuario. Usuarios, preferencias, aprobaciones, historial y registros van en SQLite. El detalle está en [datos-y-usuarios.md](datos-y-usuarios.md).

```text
~/Library/Application Support/reN4/
  ren4.db
  users/owner/profiles/desarrollo/profile.json
  users/owner/profiles/desarrollo/assets/deploy.gif
```

Ejemplo del formato propuesto:

```json
{
  "$schema": "../../schemas/profile.v1.json",
  "schemaVersion": 1,
  "id": "desarrollo",
  "name": "Desarrollo",
  "activateWhen": { "apps": ["com.microsoft.VSCode"] },
  "variables": { "repo": "~/Source/mi-api" },
  "pages": [
    {
      "id": "principal",
      "keys": {
        "1,1": {
          "title": "Editor",
          "icon": { "file": "assets/vscode.png" },
          "onPress": { "type": "app.open", "bundleId": "com.microsoft.VSCode" }
        },
        "1,2": {
          "title": "Tests",
          "icon": { "file": "assets/tests.gif", "maxFps": 15 },
          "onPress": {
            "type": "process.run",
            "executable": "/usr/bin/env",
            "args": ["dotnet", "test", "--configuration", "Release"],
            "workingDirectory": "${repo}",
            "timeoutSeconds": 300,
            "showResult": true
          }
        },
        "1,3": {
          "title": "Logs",
          "onPress": {
            "type": "terminal.run",
            "command": "docker compose logs --follow api",
            "workingDirectory": "${repo}",
            "keepOpen": true
          }
        },
        "2,1": {
          "title": "Iniciar",
          "onPress": {
            "type": "sequence",
            "onError": "stop",
            "steps": [
              { "type": "app.open", "bundleId": "com.docker.docker" },
              { "type": "delay", "milliseconds": 2000 },
              { "type": "url.open", "url": "http://localhost:5000" }
            ]
          }
        }
      },
      "knobs": {
        "1": {
          "title": "Volumen",
          "onRotateLeft": { "type": "audio.volume", "step": -2 },
          "onRotateRight": { "type": "audio.volume", "step": 2 },
          "onPress": { "type": "audio.mute", "mode": "toggle" }
        }
      },
      "strip": {
        "onSwipeLeft": { "type": "page.next" },
        "onSwipeRight": { "type": "page.previous" }
      }
    }
  ]
}
```

- Las teclas usan `fila,columna` y empiezan en `1,1`. **Es distinto del formato oficial**, que según FreeDock usa `columna,fila` desde cero. El importador hace la conversión.
- Una tecla o perilla puede tener [estados](estados.md). Cada entrada de `states` puede cambiar título, estilo, imagen y acción. Sin `stateSource` la pulsación avanza al siguiente estado. Con una fuente del sistema se usan dos estados, inactivo y activo. El motor y el editor identifican cada acción por su ruta, por ejemplo `/pages/0/keys/1,1/states/1/onPress`.
- Cada perilla tiene `onRotateLeft`, `onRotateRight` y `onPress`. Las zonas de la franja usan `onTap`, porque el equipo solo avisa al soltar.
- Cada zona de la franja **muestra el título y la imagen de la perilla de abajo**. Si la zona no tiene `onTap`, tocarla hace lo mismo que presionar esa perilla, así lo que se ve y lo que se toca coinciden.
- **Perillas y franja comunes:** el perfil también acepta `knobs` y `strip` (con la misma forma que en una página) y valen para todas las páginas, así una página sin perillas no deja al usuario sin forma de volver. Reglas, iguales en el motor, el editor y la validación:
  - una perilla de la página reemplaza **entera** a la del perfil con el mismo número; si la página no la define, vale la del perfil;
  - para dejar una perilla vacía en una página se define como `{}`;
  - las zonas siguen la misma regla, zona por zona. Una zona en `{}` no tiene acción propia, así que tocarla hace lo que hace presionar la perilla de abajo (regla de más arriba), si esa perilla tiene acción;
  - `onSwipeLeft` y `onSwipeRight` se heredan cada uno por separado (una página puede reemplazarlos, no dejarlos vacíos);
  - las acciones comunes se aprueban como las de las páginas, con rutas `/knobs/<n>/<evento>` y `/strip/...`.
  Ejemplo en [examples/profiles/comun](../examples/profiles/comun).
- `page.next` y `page.previous` aceptan `"wrap": false` para quedarse en la última (o primera) página en vez de dar la vuelta; por defecto dan la vuelta. Con una sola página no hacen nada.
- Al girar una perilla de volumen o brillo (o al silenciar), la zona de arriba muestra el nivel durante 1,5 s y luego vuelve a lo de siempre.
- `profile.next` y `profile.previous` recorren los perfiles en el orden de sus ids, y dan la vuelta al llegar al final.
- El esquema completo está en [schemas/profile.v1.json](../schemas/profile.v1.json) y hay perfiles de ejemplo en [examples/profiles](../examples/profiles).
- Las rutas a imágenes son relativas y no pueden salir del perfil.
- `schemaVersion` permite migrar con copia previa. Una versión más nueva se rechaza sin modificarla.
- Si cambias un archivo mientras lo editas en el navegador, el editor **muestra el conflicto** en vez de sobrescribirlo.
- Contraseñas y tokens van al Llavero de macOS, nunca al JSON ni a las exportaciones.

## 5. Acciones

| Grupo | Primera versión (v1) | Después |
|---|---|---|
| Apps y archivos | Abrir o enfocar apps, archivos, carpetas y URL | Mover y organizar ventanas |
| Comandos | Programa con argumentos; comando en Terminal; carpeta, variables de entorno y tiempo límite | Mostrar salida en la tecla; SSH |
| Teclado | Atajos y escribir texto | Grabar macros |
| Sistema | Volumen, silencio, multimedia y brillo del N4 | Micrófono, dispositivo de audio, bloquear y suspender |
| Navegación | Perfil, página, carpeta y volver | Reglas por horario o pantalla |
| Flujos | Secuencias, esperas y alternar estados | Condiciones, repeticiones y resultados como variables |
| Automatización | Atajos de Apple y AppleScript | HTTP, OBS, Home Assistant y MQTT |
| Información | Texto, imagen, GIF, reloj y resultado de acciones | CPU, clima, calendario, CI y Docker |

Disparadores: presionar, soltar, girar, tocar y deslizar. Pulsación larga y doble serán configurables **solo donde el equipo informe los eventos necesarios**.

**Plugins:** se evaluarán después de la v1, como procesos separados para que un fallo no cierre `ren4`. La compatibilidad con plugins de Elgato o StreamDock necesita su propia prueba: es un proyecto grande y queda fuera de la v1.

### Dos formas de ejecutar comandos

- **`process.run` (recomendada):** programa y argumentos separados, sin intérprete. Evita errores con espacios y caracteres especiales.
- **`terminal.run`:** abre una consola visible y acepta `|`, `&&` y redirecciones. Es más flexible y riesgosa, así que el editor la marcará. No admite variables de perfiles importados dentro del comando.

Las apps de macOS no siempre heredan el `PATH` de tu terminal. `doctor` mostrará qué ejecutable se encontró, y podrás definir `PATH` o usar una ruta absoluta.

## 6. Editor web

- Réplica del N4E con 10 teclas, franja y 4 perillas; vista previa en el equipo.
- Arrastrar, intercambiar, copiar, pegar, deshacer, rehacer, buscar y editar varias teclas.
- Formularios por acción y vista JSON sincronizada.
- Imágenes PNG, JPEG, WebP, SVG y GIF: recortar, ajustar, fondo, texto, FPS y peso estimado. Los SVG no pueden cargar recursos externos.
- Biblioteca de plantillas: desarrollo, reuniones, streaming y multimedia.
- **Probar** sin guardar, con la acción exacta a la vista.
- Cambio automático por app, con prioridad, perfil predeterminado y opción de **fijar** un perfil.
- Historial con diferencias y restauración.
- Uso completo con teclado, buen contraste, y modos claro y oscuro.

## 7. Importar y exportar

1. **reN4:** perfil suelto o copia completa en `.ren4`, con versión y hashes.
2. **StreamDock:** lectura de tus `.sdProfile`, **sin modificar los originales**. Orden: atajos, webs, apps, páginas y perfiles, secuencias, brillo, volumen y multimedia.
3. **Elgato:** se evaluará con archivos reales después de la v1.

Antes de importar se muestra qué quedará **igual, aproximado o sin soporte**. Lo no soportado se conserva como acción desactivada, con los datos originales. Los `.mbg` usan un icono sustituto.

La importación revisa el paquete en una carpeta temporal y aplica todo o nada. Permite conservar ambos, reemplazar o cancelar si ya existe un perfil. Rechaza rutas fuera del paquete, enlaces simbólicos y archivos que excedan los límites de tamaño, cantidad, compresión, píxeles o cuadros.

## 8. Seguridad

`ren4` puede ejecutar comandos, así que **un servidor en localhost sin protección permitiría que otra página web intentara usarlo**. Esto es obligatorio desde la primera versión del editor:

- Escuchar solo en `127.0.0.1` y `[::1]`. Sin acceso por red en la v1.
- Validar `Host` y `Origin`, también en WebSocket, y no habilitar CORS.
- Iniciar sesión con un código de un solo uso desde `ren4 open`; después, cookie `HttpOnly` y `SameSite=Strict`, más protección CSRF. Sin tokens permanentes en la URL.
- Aplicar una política de contenido (CSP) estricta y no cargar scripts externos.
- **Las acciones importadas que ejecutan código, controlan apps o envían teclas empiezan desactivadas.** Se muestra lo que harán y la aprobación se guarda **fuera del perfil**, ligada a su contenido y a los archivos locales que usa. Si cambian, se pide otra vez. Esto incluye secuencias, AppleScript, Atajos, URL con esquemas especiales y escritura de texto.
- Los cambios hechos a mano en acciones sensibles también requieren aprobación. Los del editor autenticado se aprueban al guardar.
- Aprobar un script no cubre todo lo que este llame después; el editor lo aclara.
- Ejecutar sin privilegios de administrador. Los registros omiten secretos, texto escrito y salida de comandos, salvo que actives esta última.

## 9. Fases

Cada fase termina con algo comprobable. El tamaño es relativo, no una fecha.

### Fase 0: probar el equipo · pequeña · **decide si seguimos con C#**

- [x] Copiar los perfiles oficiales: 1508 entradas en `~/Library/Application Support/reN4/backups/`.
- [x] Cerrar StreamDock para que dos programas no controlen el equipo.
- [x] Detectar `6603:1007` y abrir **solo** `0xFFA0` con IOKit, sin acceso exclusivo. macOS no pidió permisos.
- [x] Leer firmware: **`V3.293N4E.01.007`**. Reportes: entrada 512, salida 1024. Franja continua no disponible (requiere `02.014`), así que se usan 4 zonas.
- [x] 20 de 20 reconexiones: 1,53 s cada una, casi todo en las pausas de recuperación de FreeDock.
- [x] Rendimiento con JPEG de ~2,2 KB: **63 cuadros/s** en las 10 teclas a la vez (15,8 ms por cuadro) y ~600 actualizaciones/s en una sola tecla. La CPU marcó ~20 % de un núcleo **enviando sin pausa**; una animación real de 15 FPS usa una fracción de eso.
- [x] Codificar JPEG de 112×112 con ImageIO: 0,27 ms por imagen.
- [x] **Confirmado a la vista** (foto del usuario): orden, rotación y tamaño de las 14 imágenes.
- [x] **Eventos capturados** de las 10 teclas, 4 perillas y 4 zonas. Teclas: presionar y soltar. Perillas: solo presionar. Zonas: solo soltar.
- [ ] Deslizar la franja: no quedó registrado; repetir.
- [ ] Probar suspensión, desconexión del cable y regreso a StreamDock.
- [x] Documentado en [protocolo-n4e.md](protocolo-n4e.md). Falta convertir la captura en tests.

El ejecutable usaba otra instalación de .NET (`/usr/local/share/dotnet`, hasta la 10), así que por ahora la sonda se lanza con `dotnet ren4-probe.dll`. La app final incluirá su propio .NET (fase 4), así que esto no afectará al usuario.

**Para continuar:** todos los controles identificados, imágenes correctas, 20 reconexiones seguidas, 30 minutos estables y StreamDock funcionando al terminar. Las metas de FPS y CPU se fijan con estas mediciones. **Si ninguna biblioteca C# cumple**, se prueba `mirajazz` en Rust antes de seguir.

**Límite de seguridad:** solo comandos documentados en las referencias. **No se toca el firmware, el logo de arranque ni los modos del equipo (`set_mode`)**, ni se prueban comandos al azar.

### Fase 1: uso diario con archivos · mediana

- [ ] Modelos, JSON Schema, validación, última versión válida y recarga en caliente.
- [ ] Simulador, motor de eventos, perfiles, páginas y reconexión.
- [ ] Imágenes estáticas y acciones: apps, URL, `process.run`, `terminal.run`, atajos, volumen, secuencias y navegación.
- [ ] Aprobación de acciones sensibles desde la CLI.
- [ ] `ren4 run | validate | doctor | approve` y registros con rotación.

**Lista cuando:** la usas 5 días sin abrir StreamDock, y un JSON inválido muestra archivo y ubicación sin interrumpir el perfil activo.

### Fase 2: GIF y migración · mediana

El software ya incluye las cuatro funciones siguientes. El usuario probó el uso diario en el equipo (2026-12-21); el detalle de lo que falta está en el [estado actual](../TAREAS.md#estado-actual--2026-12-21).

- [x] GIF con tiempos por cuadro, transparencia, caché, límites y pausa al suspender.
- [x] Importar y exportar `.ren4`, con todos los controles de la sección 7.
- [x] Importador de StreamDock con simulación (`--dry-run`) e informe.
- [x] Cambio de perfil según la app activa, **también con el editor cerrado o en segundo plano**.

**Lista cuando:** exportar e importar conserva perfiles y archivos; los 198 JSON se importan o generan un aviso concreto, y se cumplen las metas de la fase 0.

### Fase 3: editor web · grande

- [ ] API y seguridad de la sección 8, con pruebas, **antes de permitir cambios**.
- [ ] Réplica, formularios, vista JSON, archivos, importación y aprobaciones.
- [ ] Deshacer, historial, conflictos, plantillas, prueba de acciones y vista previa.
- [ ] Pruebas en Chrome, Safari y Firefox.

**Lista cuando:** creas un perfil de 10 teclas en menos de 3 minutos sin tocar JSON, y las solicitudes de otro origen o sin sesión se rechazan.

### Fase 4: instalación cómoda · mediana

- [ ] App para Apple Silicon con .NET y las bibliotecas nativas incluidas.
- [ ] Identidad de firma estable, para reducir pedidos repetidos de permisos. Para distribuirla: Developer ID y notarización.
- [ ] Icono en la barra de menús e inicio opcional como **LaunchAgent**, dentro de tu sesión.
- [ ] Asistente de permisos, copias automáticas, actualización con vuelta atrás y desinstalación que conserve tus perfiles.

**Lista cuando:** funciona en un Mac sin .NET ni Homebrew, y sobrevive a reinicios y actualizaciones sin perder la configuración.

### Fase 5: ampliar · según el uso

Elegir según lo que uses: OBS, Home Assistant, HTTP, widgets, plugins, Windows, Linux u otros modelos. Un modelo figura como **compatible** solo tras probarlo con el equipo; hasta entonces, **experimental**.

## 10. Pruebas

- **Protocolo:** comparar bytes exactos y reproducir eventos capturados, incluidos paquetes cortos o desconocidos.
- **Configuración:** casos válidos e inválidos, migraciones, ida y vuelta, y cortes durante el guardado.
- **Acciones:** argumentos con espacios, comillas y Unicode; tiempo límite, cancelación, procesos hijos y permisos denegados.
- **Seguridad:** `Host` y `Origin` falsos, CSRF, sesión vencida, WebSocket ajeno, ZIP maliciosos y cambios tras una aprobación.
- **Imágenes:** GIF dañados, enormes, transparentes o con tiempos de 0 ms.
- **Equipo:** lista manual antes de cada versión. La integración continua usa el simulador.

Los tests usarán perfiles inventados. **Tus perfiles no se suben al repositorio**, porque pueden contener rutas, URL o datos personales.

## 11. Riesgos

| Riesgo | Qué haremos |
|---|---|
| El N4E se comporta distinto según el firmware | Fase 0, mapa por firmware y modo de 4 zonas |
| La pantalla queda sin responder | Reproducir la secuencia de recuperación de FreeDock; si falla, avisar que hay que reconectar el cable |
| StreamDock y `ren4` compiten por el equipo | Detectar StreamDock y pedir que se cierre; nunca cerrarlo por la fuerza |
| macOS bloquea atajos o automatizaciones | Diagnóstico por permiso; el resto sigue funcionando |
| `terminal.run` depende de la terminal elegida | Empezar con Terminal.app y agregar adaptadores |
| El proyecto crece demasiado | Plugins, Elgato y otros sistemas quedan fuera de la v1 |
| Una actualización cambia el formato oficial | Importador separado, con versiones y ejemplos inventados para tests |

## 12. Siguiente paso

Terminar la fase 0 con tu ayuda: mirar los patrones y presionar cada control. Con eso, el mapa del N4E deja de ser experimental.

Después, la fase 1. Necesita paquetes que no están en tu caché: Blazor WebAssembly (fase 3) y quizás SkiaSharp. Antes de descargarlos indicaré nombre, origen y tamaño.

### Cómo correr la sonda

```bash
dotnet build ReN4.slnx
```

```bash
dotnet tools/ReN4.Probe/bin/Debug/net11.0/ren4-probe.dll help
```
