# reN4

Software libre para el **MiraBox N4E** en macOS, pensado para reemplazar la app oficial StreamDock:

- perfiles en archivos JSON validados;
- acciones ricas: apps, comandos con parámetros, atajos y multimedia;
- GIF en las teclas;
- importación y exportación;
- un editor que se abre en el navegador.

> Estado: **en construcción**. El protocolo del equipo está verificado; los módulos de la app se están construyendo (ver [TAREAS.md](TAREAS.md)).

## Documentación

| Documento | Contenido |
|---|---|
| [docs/plan.md](docs/plan.md) | Objetivo, decisiones, arquitectura, formato, acciones, seguridad y fases |
| [docs/investigacion.md](docs/investigacion.md) | Proyectos existentes, licencias y por qué construimos el nuestro |
| [docs/protocolo-n4e.md](docs/protocolo-n4e.md) | Protocolo USB verificado en el equipo real |
| [docs/datos-y-usuarios.md](docs/datos-y-usuarios.md) | SQLite, carpetas y usuarios locales |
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
tests/                  un proyecto de tests por módulo
tools/ReN4.Probe/       sonda de hardware (fase 0) y capturas de eventos
docs/                   documentación
```

## Compilar

Requiere .NET SDK 11.

```bash
dotnet restore ReN4.slnx --source ~/.nuget/packages
```

```bash
dotnet build ReN4.slnx --no-restore && dotnet test ReN4.slnx --no-build
```

Sonda de hardware: cierra StreamDock primero.

```bash
dotnet tools/ReN4.Probe/bin/Debug/net11.0/ren4-probe.dll list
```

## Licencias

Incluye código portado de [FreeDock](https://github.com/agentkyo/freedock) (MIT). Ver [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).
