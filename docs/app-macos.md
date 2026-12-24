# reN4 como app de macOS

`ren4.app` lleva su propio .NET y se ejecuta sola dentro de tu sesión, sin terminal. Solo Apple Silicon.

## Instalar o actualizar

Para compilar la app necesitas el SDK de .NET 11 y las herramientas de línea de comandos de Xcode (`xcrun clang`). Ejecuta este comando desde la carpeta del repositorio.

```bash
tools/macos/build-app.sh --install
```

La primera vez, abre **reN4** desde Spotlight o desde `~/Applications`. Eso instala el arranque automático, pone reN4 en marcha y abre el editor. Las siguientes veces solo abre el editor.

Antes, cierra StreamDock y cualquier `ren4 run` que tengas en una terminal: el equipo lo usa un solo programa a la vez.

Al actualizar, el instalador copia la nueva versión en una carpeta temporal de `~/Applications`. Antes de detener reN4 comprueba que la firma sea válida y que conserve los permisos. Después la pone en marcha y espera unos segundos: si no se mantiene en ejecución, restaura la versión anterior e intenta reiniciarla. Si el servicio estaba detenido, lo deja detenido.

## Actualización automática

Cuando algo se fusiona a `main`, tu Mac puede compilarlo, probarlo e instalarlo solo. Se activa una vez, con reN4 ya instalado:

```bash
tools/macos/auto-update.sh enable
```

Cada 5 minutos un agente de tu sesión revisa `main`. Si cambió:

1. Descarga el código en su propia copia, en `~/Library/Application Support/reN4-actualizador`. Nunca usa tu carpeta de trabajo ni los worktrees.
2. Compila, pasa todos los tests, arma la app y la firma con la misma identidad que la instalada.
3. La arranca aislada: datos vacíos, otro puerto y sin usar el N4E. Durante unos segundos puede aparecer un segundo icono en la barra de menús.
4. Espera a que lleves 2 minutos sin tocar el teclado ni el mouse y la instala. reN4 se reinicia y el N4E deja de responder unos segundos.
5. Te avisa con una notificación, tanto si salió bien como si falló.

Si algo falla, sigue la versión que tenías. Esa versión de `main` no se reintenta sola: espera al próximo cambio o a que uses `now`. Si solo cambiaron documentos o tests, no reinstala nada. Una versión que instales a mano se queda hasta la próxima fusión.

```bash
tools/macos/auto-update.sh status
```

`status` muestra la versión instalada, el último resultado, cuándo vence el certificado y dónde está el registro. Se puede cambiar por:

- `now`: actualiza ya, sin esperar a que dejes de usar el Mac. También reintenta una versión que falló.
- `check`: compila y prueba `main` sin instalar.
- `disable`: desactiva la actualización automática. reN4 queda como está.

Límites:

- La espera del paso 4 no detecta el uso del N4E, solo el del teclado y el mouse.
- Todo lo que llega a `main` se ejecuta en tu Mac sin preguntar. Protege quién puede fusionar en `main`.
- Si una versión nueva cambia la estructura de la base de datos y después hay que volver a la anterior, la anterior no podrá abrirla. Hoy existe una sola estructura, así que todavía no puede pasar.
- Los paquetes de .NET salen de `~/.nuget/packages`. Si `main` usa uno que no está ahí, la compilación falla y te avisa.

### Por qué un agente local

| Opción | Resultado |
|---|---|
| Agente local que revisa `main` | **Elegida.** Usa la clave de firma que ya está en tu llavero, no abre puertos y no guarda credenciales: solo lee el repositorio |
| Runner propio de GitHub Actions | Descartada. El repositorio es público y un pull request ajeno podría llegar a ejecutar código en tu Mac |
| Botón «Actualizar» en reN4 | Descartada por ahora. Necesita el mismo mecanismo por detrás y además que te acuerdes de pulsarlo |

## Permisos

**Los permisos se dan una sola vez.** Se conservan al actualizar mientras la app se firme con la misma identidad.

La primera vez que instalas `ren4.app` hay que dárselos a la app, aunque ya se los hubieras dado a la terminal:

1. **Ajustes del Sistema → Privacidad y seguridad → Device Control and Data Access** (antes, Accesibilidad): agrega `~/Applications/ren4.app` y actívala. Permite enviar atajos, escribir texto y usar las teclas multimedia.
2. Reinicia reN4: `service stop` y `service start` (abajo).
3. **Automatización** (Terminal, System Events, Música, Spotify): macOS pregunta la primera vez que una tecla lo necesita.

Solo tendrías que darlos otra vez si cambia la firma. Por eso el instalador rechaza una versión sin identidad o firmada con otra y deja la que tenías. Si quieres cambiar de identidad a propósito, usa `REN4_ACCEPT_NEW_SIGNATURE=1` y vuelve a dar los permisos.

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

macOS guarda cada permiso junto con el *requisito* de la app: su identificador y el nombre de su certificado. No incluye el contenido del programa, así que una versión nueva firmada igual lo cumple. Una firma ad hoc, sin identidad, solo vale para esa compilación exacta.

`build-app.sh` elige la identidad en este orden: `REN4_SIGN_IDENTITY`, la configuración de git, la de la app instalada y, si no hay ninguna, ad hoc. Para la primera instalación, elige una:

```bash
security find-identity -v -p codesigning
```

```bash
git config ren4.signingIdentity <huella de tu identidad>
```

**Cuando vence el certificado** (los de desarrollo duran un año; `auto-update.sh status` muestra la fecha), la app instalada debería seguir funcionando con sus permisos, pero no se pueden firmar versiones nuevas: la actualización automática se detiene y te avisa. Renuévalo en Xcode con la misma cuenta (**Settings → Accounts → Manage Certificates**) y ejecuta `auto-update.sh now`. Si el certificado nuevo tiene el mismo nombre, los permisos se conservan. Si no, el instalador se detiene antes de cambiar nada.

Para ver el requisito de la app instalada:

```bash
codesign -d --requirements - ~/Applications/ren4.app
```

Para saber con qué commit se armó:

```bash
~/Applications/ren4.app/Contents/MacOS/ren4 --version
```

La app no está notarizada: sirve en el Mac donde se compila, no para distribuirla.

## Por qué no Docker

En macOS los contenedores corren dentro de una máquina virtual Linux: no llegan al N4E por USB ni pueden enviar teclas, cambiar el volumen o abrir apps del Mac.
