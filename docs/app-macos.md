# reN4 como app de macOS

`ren4.app` lleva su propio .NET y se ejecuta sola dentro de tu sesión, sin terminal. Solo Apple Silicon.

## Instalar o actualizar

Para compilar la app necesitas el SDK de .NET 11 y las herramientas de línea de comandos de Xcode (`xcrun clang`). Ejecuta este comando desde la carpeta del repositorio.

```bash
tools/macos/build-app.sh --install
```

La primera vez, abre **reN4** desde Spotlight o desde `~/Applications`. Eso instala el arranque automático, pone reN4 en marcha y abre el editor. Las siguientes veces solo abre el editor.

Antes, cierra StreamDock y cualquier `ren4 run` que tengas en una terminal: el equipo lo usa un solo programa a la vez.

Al actualizar, el instalador copia la nueva versión en una carpeta temporal de `~/Applications` y comprueba su firma antes de detener reN4. Si falla el reemplazo o el comando de arranque, restaura la versión anterior e intenta reiniciarla. Si el servicio estaba detenido, lo deja detenido.

## Permisos

macOS se los pide a la app, no a la terminal, así que hay que darlos otra vez:

1. **Ajustes del Sistema → Privacidad y seguridad → Device Control and Data Access**: agrega `~/Applications/ren4.app` y actívala.
2. Reinicia reN4: `service stop` y `service start` (abajo).
3. **Automatización** (Terminal, System Events, Música, Spotify): macOS pregunta la primera vez que una tecla lo necesita.

## Usar la barra de menús

Haz clic en el icono de cuadrícula de reN4. La primera línea muestra el nombre del perfil activo en ese momento o «Sin perfil activo».

- **Abrir editor** abre el navegador con un enlace de acceso de un solo uso. Puedes cerrar la pestaña y seguir usando el N4E.
- **Salir de reN4** detiene el servicio y libera el N4E. El inicio automático se conserva. Para volver a usarlo antes de la próxima sesión, abre reN4 desde Spotlight o Finder.

## Manejar el servicio

```bash
~/Applications/ren4.app/Contents/MacOS/ren4 service status
```

`status` se puede cambiar por `stop`, `start`, `install` o `uninstall`. `stop` lo detiene hasta el próximo inicio de sesión. `uninstall` quita el arranque automático y no toca tus perfiles.

Si reN4 se cierra con un error, macOS lo vuelve a arrancar a los 15 segundos. El registro está en `~/Library/Application Support/reN4/logs/` (`ren4.log` y `servicio.log`).

## Firma

macOS asocia los permisos a la firma. Con una identidad estable se conservan al actualizar; con firma ad hoc hay que darlos de nuevo cada vez.

```bash
security find-identity -v -p codesigning
```

```bash
git config ren4.signingIdentity <huella de tu identidad>
```

La app no está notarizada: sirve en el Mac donde se compila, no para distribuirla.

## Por qué no Docker

En macOS los contenedores corren dentro de una máquina virtual Linux: no llegan al N4E por USB ni pueden enviar teclas, cambiar el volumen o abrir apps del Mac.
