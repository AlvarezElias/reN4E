# reN4

reN4 es software libre para controlar macOS desde una botonera **MiraBox N4E** sin depender de StreamDock. Desde el navegador se configura qué hace cada tecla, perilla o zona táctil. Por ejemplo, una tecla puede recorrer las ventanas de una app y una perilla puede ajustar el volumen con el indicador de macOS en pantalla.

![Editor de reN4 con el perfil Escritorio, sus diez teclas, cuatro zonas táctiles y cuatro perillas](docs/editor-escritorio.png)

## Cómo se desarrolló

**Del dispositivo al Mac.** Una sonda registró los eventos USB del N4E para [verificar el protocolo](docs/protocolo-n4e.md). El motor en C# y .NET 11 los recibe mediante IOKit, consulta el perfil JSON y ejecuta la acción en macOS. SkiaSharp prepara imágenes y GIF para las pantallas. El editor usa Blazor WebAssembly y se comunica con una API local en ASP.NET Core. SQLite guarda usuarios y preferencias.

**Desarrollo con IA.** El trabajo se dividió en [tareas por módulo](TAREAS.md), cada una con criterios de aceptación. Agentes de IA implementaron funciones y escribieron pruebas. Las pruebas con el equipo físico permitieron detectar errores y ajustar el comportamiento.

**Un problema de integración.** Al importar un perfil de StreamDock, reN4 interpretaba la cuadrícula de 5 × 3 como quince teclas y creaba una página extra. La primera fila correspondía a las perillas. Al separar esa fila, las diez teclas conservaron su posición en una sola página.

**Pruebas.** La suite de xUnit simula el dispositivo para comprobar eventos, cambios de página y reconexiones. En el N4E real se verificaron el orden de las teclas, el volumen, el brillo, la navegación y la reproducción de GIF.

## Funciones

- Perfiles JSON validados, con importación desde StreamDock y exportación en paquetes `.ren4`.
- [Plantillas](docs/editor.md#plantillas-plantillas) con vista previa, incluidas y propias.
- Apps, comandos con parámetros, atajos y controles multimedia.
- GIF en las teclas y las cuatro zonas de la franja. El [selector de imágenes](docs/editor.md#gif-en-teclas-y-zonas) reúne los del perfil y los packs instalados. El motor los adapta a cada pantalla. [GIPHY](docs/editor.md#gif-de-giphy) permite buscar y reproducir GIF en línea con tu clave.
- [Estados al tocar o según el sistema](docs/estados.md) para teclas y perillas.
- Selector de apps instaladas, búsqueda de iconos estáticos y animados de Iconify y configuración desde un chat de IA.

> Estado: **en construcción, pero ya se usa**. Con `ren4 run` el equipo funciona y el editor web permite crear, importar y probar perfiles. Ya se puede [instalar como app](#instalación) (T09). El uso diario está probado en el equipo; queda la suspensión del Mac. Ver el estado actual en [TAREAS.md](TAREAS.md).

## Plantilla de escritorio

En **Plantillas**, elige **Escritorio** para empezar con tres páginas, nueve teclas y controles comunes de volumen, brillo y navegación. La [guía de la plantilla](docs/escritorio.md) explica los permisos y cómo adaptar las aplicaciones.

## Cómo funciona

`ren4` es un programa local que hace dos cosas a la vez:

1. **Maneja el N4E**: dibuja las teclas, escucha teclas, perillas y franja, y ejecuta las acciones.
2. **Sirve el editor web** en `http://127.0.0.1:47821`. El editor se usa desde el navegador **del mismo Mac**: por seguridad, `ren4` solo escucha en `127.0.0.1` y pide una sesión que abre `ren4 open`. No se puede abrir desde otra computadora.

Los perfiles se guardan en `~/Library/Application Support/reN4`.

## Requisitos

- Mac con Apple Silicon (probado en macOS 27).
- [.NET SDK 11](https://dotnet.microsoft.com/download). Con Homebrew queda en `/opt/homebrew/bin/dotnet`.
- MiraBox N4E (`6603:1007`). Sin el equipo se puede usar el editor con `--offline`.
- **StreamDock cerrado**: el equipo lo puede usar un solo programa a la vez.

## Compilar

```bash
git clone https://github.com/AlvarezElias/reN4E.git
```

```bash
cd reN4E
```

```bash
dotnet restore ReN4.slnx
```

```bash
dotnet build ReN4.slnx --no-restore
```

```bash
dotnet test ReN4.slnx --no-build
```

> En la máquina de desarrollo los paquetes se restauran desde la caché local: `dotnet restore ReN4.slnx --source ~/.nuget/packages`.

Ramas: `main` tiene la última versión probada; el trabajo en curso se integra en `develop` y pasa a `main` cuando se verifica.

## Ejecutar desde el código

Después de compilar, el programa queda en `src/ReN4.Host/bin/Debug/net11.0/ren4.dll`.

**Ejecútalo siempre con `dotnet ren4.dll`.** El ejecutable `ren4` que genera la compilación busca otra instalación de .NET y no arranca.

### 1. Arrancar

Cierra StreamDock y, desde la carpeta del repositorio:

```bash
dotnet src/ReN4.Host/bin/Debug/net11.0/ren4.dll run
```

Esto:

- conecta el N4E y activa el último perfil usado;
- levanta el editor en `http://127.0.0.1:47821`;
- abre el navegador con una sesión ya iniciada.

Deja esa terminal abierta: `ren4` corre mientras ella esté abierta. **Ctrl+C** lo cierra y devuelve el equipo. Cerrar la pestaña de Terminal también lo cierra bien (recibe SIGHUP: devuelve el equipo y borra `run/host.json`).

Opciones de `run`:

| Opción | Para qué |
|---|---|
| `--offline` | Sin el equipo: solo el editor y los perfiles. Útil para configurar con el N4E desconectado. |
| `--no-browser` | No abre el navegador al arrancar. |
| `--port <n>` | Otro puerto (por defecto 47821). |
| `--user <id>` | Otro usuario local (ver `ren4 users`). |

### 2. Abrir el editor

Si cerraste la pestaña, o el editor dice **"Ejecuta `ren4 open`"**, abre otra terminal y ejecuta:

```bash
dotnet src/ReN4.Host/bin/Debug/net11.0/ren4.dll open
```

Copiar `http://127.0.0.1:47821` a mano no alcanza: la sesión la entrega `ren4 open` con un código de un solo uso. Cada vez que reinicias `ren4` hay que volver a abrirla.

### 3. Atajo opcional

Para no escribir la ruta entera, agrega a `~/.zshrc` (cambia la ruta por la de tu copia):

```bash
alias ren4='dotnet ~/ruta/a/reN4E/src/ReN4.Host/bin/Debug/net11.0/ren4.dll'
```

Desde aquí, los ejemplos usan `ren4` a secas.

## Primeros pasos

1. **Importar tus perfiles de StreamDock**: en el editor, **Importar… → StreamDock**, con la carpeta de perfiles de StreamDock. También desde la terminal:

   ```bash
   ren4 import streamdock ~/Library/Application\ Support/HotSpot/StreamDock/profiles --dry-run
   ```

   `--dry-run` muestra el informe sin escribir nada; quítalo para importar. Los originales nunca se modifican.

2. **Aprobar las acciones sensibles.** Comandos, Terminal, atajos de teclado, escribir texto, Atajos de Apple y AppleScript **no se ejecutan hasta que los apruebas**: el editor muestra un candado y el registro dice "Acción bloqueada". Apruébalas en el editor o con:

   ```bash
   ren4 approve <perfil> --all
   ```

   También se revisan las acciones de los estados que no se ven al abrir un perfil. Si editas una acción sensible en el editor, al guardar se aprueba esa versión para tu usuario. Mover una acción importada pendiente entre estados conserva la revisión pendiente.

3. **Dar los permisos de macOS.** Atajos de teclado, escribir texto y teclas multimedia (play/pausa, siguiente, anterior) necesitan que macOS deje a `ren4` controlar el teclado. Sin ese permiso fallan con "Falta el permiso de Accesibilidad".

   1. Abre **Ajustes del Sistema → Privacidad y seguridad → Device Control and Data Access**. En macOS anteriores a la 27 esa sección se llama **Accesibilidad**. No es la sección **Accesibilidad** de la barra lateral de Ajustes: esa es para funciones como el zoom o VoiceOver.
   2. Activa **la app desde la que arrancas `ren4`**, no `dotnet`: Terminal si lo arrancas desde Terminal, iTerm si es iTerm, etc. Si no aparece en la lista, agrégala con **+** (Terminal está en Aplicaciones → Utilidades).
   3. **Cierra `ren4` con Ctrl+C y vuelve a arrancarlo.** macOS no aplica el permiso a un proceso que ya estaba corriendo.

   Ojo: si arrancas `ren4` desde la terminal integrada de otra app (un editor, la app de Claude), macOS le pide el permiso a esa app.

   La acción "comando en Terminal" necesita además **Automatización → Terminal**. macOS lo pregunta la primera vez.

   `ren4 doctor` revisa estos permisos y las herramientas del sistema que usa ren4 (`OK` o `AVISO` con cómo darlos). Solo los lee: nunca los pide. El permiso es de la app desde la que ejecutas `ren4` (por ejemplo Terminal). Si una acción falla, el editor muestra el aviso y `logs/ren4.log` registra el motivo.

## Probar los estados

En el editor, pulsa **Pegar JSON** y pega el contenido del [perfil de ejemplo](examples/profiles/estados/profile.json). Revisa el perfil antes de guardar. Si ya tienes uno llamado `estados`, cambia el `id` del ejemplo para conservar ambos.

- La primera tecla alterna entre Libre, Ocupado y Pausa. Solo cambia el dibujo.
- La segunda se ilumina cuando Finder está al frente.
- La primera perilla indica si el Mac está en silencio. Girarla cambia el volumen y presionarla o tocar su zona alterna el silencio.

En [la guía del editor](docs/editor.md#según-el-sistema) se explica cómo elegir otra app o seguir la reproducción de Música o Spotify. Los reproductores pueden pedir permiso de Automatización.

Si vienes de StreamDock, revisa el [informe de estados importados](docs/formato-streamdock.md#estados-de-teclas-y-perillas) antes de aprobar atajos.

## Configurar con un asistente de IA

1. En el editor, pulsa **Configurar con IA** y **Copiar instrucciones**. Si agregas el perfil abierto, revisa sus rutas, variables y comandos antes de compartirlos.
2. Pega la [guía](docs/guia-para-ia.md) en tu chat y pide el cambio. Por ejemplo, «Quiero una perilla para volumen con indicador de macOS y otra para el brillo del Mac».
3. Vuelve al editor, elige **Pegar JSON**, pega la respuesta completa y pulsa **Revisar**. Comprueba las páginas y las acciones. Si hay errores, puedes copiarlos al chat para que los corrija.
4. Guarda el perfil o confirma el reemplazo. reN4 respalda los perfiles reemplazados en un archivo `.ren4`. Revisa las acciones pendientes en **Aprobaciones** antes de usarlas.

El editor no envía el perfil a ningún chat. Tú eliges qué copiar. La importación nunca concede aprobaciones.

## Comandos

| Comando | Para qué |
|---|---|
| `ren4 run` | Arranca el equipo y el editor. |
| `ren4 open` | Abre el editor con una sesión (con `run` en marcha). |
| `ren4 doctor` | Revisa carpeta de datos, base, registro, puerto, equipo, si StreamDock está abierto y los permisos de macOS. |
| `ren4 guide` | Imprime las instrucciones para el chat. |
| `ren4 actions [--json]` | Lista acciones, parámetros y ejemplos. |
| `ren4 validate <carpeta> [--json]` | Valida perfiles sin ejecutarlos. También acepta un archivo `profile.json`. |
| `ren4 import json <archivo> [--dry-run] [--replace]` | Revisa o importa la respuesta del chat. El reemplazo requiere `--replace`. |
| `ren4 approve <perfil>` | Lista (`--list`) o aprueba (`--all`, `--path`) acciones sensibles. |
| `ren4 import streamdock <carpeta>` | Importa perfiles de StreamDock. |
| `ren4 import ren4 <archivo.ren4>` | Importa un paquete exportado por reN4. |
| `ren4 users` | Lista o crea usuarios locales. |
| `ren4 service <acción>` | Arranque automático de `ren4.app`: `install`, `uninstall`, `start`, `stop`, `status`. |
| `ren4 app` | Lo que hace abrir `ren4.app`: pone reN4 en marcha y abre el editor. |

`ren4 --help` y `ren4 <comando> --help` muestran todas las opciones.

## Datos

| Qué | Dónde |
|---|---|
| Perfiles | `~/Library/Application Support/reN4/users/<usuario>/profiles/<perfil>/profile.json` |
| Base (aprobaciones, preferencias, historial) | `~/Library/Application Support/reN4/ren4.db` |
| Registro | `~/Library/Application Support/reN4/logs/ren4.log` |
| Perfiles borrados | `~/Library/Application Support/reN4/backups/` |

Para probar sin tocar tus datos, apunta `REN4_HOME` a otra carpeta:

```bash
REN4_HOME=/tmp/ren4-prueba ren4 run --offline
```

Más detalles en [docs/datos-y-usuarios.md](docs/datos-y-usuarios.md).

## Instalación

```bash
tools/macos/build-app.sh --install
```

Deja `ren4.app` en `~/Applications`, con su propio .NET. Al abrirla desde Spotlight arranca sola con la sesión y abre el editor. Los permisos, el servicio y la firma están en [docs/app-macos.md](docs/app-macos.md). Desde el icono de la barra de menús puedes consultar el perfil activo, abrir el editor y salir de reN4.

Para que se actualice sola cuando algo se fusiona a `main`, ejecuta `tools/macos/auto-update.sh enable`. Los permisos de macOS se conservan ([cómo funciona](docs/app-macos.md#actualización-automática)).

## Sonda de hardware

Herramienta de diagnóstico del protocolo. Cierra StreamDock y `ren4` primero.

```bash
dotnet tools/ReN4.Probe/bin/Debug/net11.0/ren4-probe.dll list
```

## Documentación

| Documento | Contenido |
|---|---|
| [docs/plan.md](docs/plan.md) | Objetivo, decisiones, arquitectura, formato, acciones, seguridad y fases |
| [docs/editor.md](docs/editor.md) | El editor web, pantalla por pantalla |
| [docs/app-macos.md](docs/app-macos.md) | Instalar reN4 como app, permisos, servicio y firma |
| [docs/api-local.md](docs/api-local.md) | API local, sesión, seguridad y CLI |
| [docs/macos-integracion.md](docs/macos-integracion.md) | Cómo se ejecuta cada acción y qué permiso de macOS necesita |
| [docs/datos-y-usuarios.md](docs/datos-y-usuarios.md) | SQLite, carpetas y usuarios locales |
| [docs/protocolo-n4e.md](docs/protocolo-n4e.md) | Protocolo USB verificado en el equipo real |
| [docs/estados.md](docs/estados.md) | Estados al tocar y según el sistema |
| [docs/formato-streamdock.md](docs/formato-streamdock.md) | Formato de los perfiles de StreamDock |
| [docs/investigacion.md](docs/investigacion.md) | Proyectos existentes, licencias y por qué construimos el nuestro |
| [TAREAS.md](TAREAS.md) | Tablero de tareas y estado |
| [CLAUDE.md](CLAUDE.md) | Reglas para los agentes que programan |

## Estructura

```text
src/
  ReN4.Device/          protocolo USB, mapa del N4E y acceso por IOKit
  ReN4.Core/            modelo de perfiles, JSON y validación (también corre en el navegador)
  ReN4.Storage/         SQLite: usuarios, preferencias, aprobaciones e historial
  ReN4.Rendering/       imágenes de teclas y GIF (SkiaSharp)
  ReN4.Platform.MacOS/  acciones del sistema: apps, comandos, teclado y multimedia
  ReN4.Engine/          motor: perfiles activos, entradas del equipo y acciones
  ReN4.Interchange/     importar y exportar: .ren4 y StreamDock
  ReN4.Host/            programa ren4: CLI, API local y servidor del editor
  ReN4.Web/             editor Blazor WebAssembly
tests/                  un proyecto de tests por módulo
tools/ReN4.Probe/       sonda de hardware y capturas de eventos
examples/               perfiles de ejemplo
schemas/                JSON Schema del formato de perfiles
docs/                   documentación
```

## Licencias

Incluye código portado de [FreeDock](https://github.com/agentkyo/freedock) (MIT). Ver [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).
