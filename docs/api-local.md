# API local de ren4

`ren4 run` levanta un servidor HTTP **solo en `127.0.0.1`** (puerto por defecto **47821**, cambia con `--port`). Sirve el editor (archivos estáticos) y una API JSON con la que el editor lee y guarda perfiles, aprueba acciones sensibles y controla el equipo. El código está en `src/ReN4.Host/`.

Como la API puede ejecutar comandos en el Mac, está protegida contra otras páginas web y otros procesos locales. Es la implementación de [plan.md §8](plan.md).

## Modelo de seguridad

Cada solicitud pasa por las mismas comprobaciones, en este orden:

| # | Comprobación | Resultado si falla |
|---|---|---|
| 1 | `Host` debe ser exactamente `127.0.0.1:<puerto>` o `localhost:<puerto>` (contra *DNS rebinding*) | **421** |
| 2 | Si hay `Origin`, debe ser `http://127.0.0.1:<puerto>` o `http://localhost:<puerto>`. Se aplica también a `GET` | **403** |
| 3 | Los métodos que cambian datos (`POST`, `PUT`, `DELETE`) y los WebSocket **exigen** `Origin` | **403** |
| 4 | Todo lo que está bajo `/api` exige la cookie de sesión | **401** |
| 5 | Los métodos que cambian datos exigen `X-ReN4-CSRF` con el token de la sesión | **403** |

No hay CORS: ninguna respuesta lleva `Access-Control-*`, así que una página de otro origen no puede leer la API aunque el navegador envíe la cookie.

### Inicio de sesión

El editor no recibe nunca un secreto permanente en la URL:

1. `ren4 run` genera un **secreto** aleatorio (256 bits) y lo escribe en `<REN4_HOME>/run/host.json`, junto con el puerto, el PID y la hora de inicio. La carpeta `run/` tiene modo `0700` y el archivo `0600` (se crea con ese modo desde el principio). Se borra al cerrar. Cada arranque genera un secreto nuevo.
2. `ren4 open` (u otro proceso local del mismo usuario) lee ese archivo y llama a `POST /auth/code` con `{ "secret": "..." }`. No lleva `Origin`: el secreto es la prueba. Recibe `{ "code": "...", "expiresInSeconds": 60 }`.
3. El navegador abre `http://127.0.0.1:<puerto>/auth?code=<código>`. El código **sirve una sola vez** y **vence a los 60 segundos**. El servidor responde con una cookie y redirige a `/`, así el código no queda en la barra de direcciones.
4. La cookie es `ren4_session`, `HttpOnly`, `SameSite=Strict`, `Path=/`. La sesión vive en memoria y dura 12 horas; al reiniciar `ren4` hay que volver a entrar con `ren4 open`.
5. `GET /api/session` devuelve el **token CSRF** de esa sesión. El editor lo manda en la cabecera `X-ReN4-CSRF` en cada `POST`, `PUT` y `DELETE`.

Si hay más de 32 códigos pendientes, `POST /auth/code` responde 429.

### Cabeceras de respuesta

Todas las respuestas llevan:

- `Content-Security-Policy`: `default-src 'self'`, `script-src 'self' 'wasm-unsafe-eval'` (Blazor WebAssembly), `style-src 'self'` (sin estilos en línea), `img-src 'self' data: blob:`, `connect-src 'self'` más `ws://127.0.0.1:<puerto>` y `ws://localhost:<puerto>`, `object-src 'none'`, `base-uri 'self'` (Blazor necesita la etiqueta `<base>`), `frame-ancestors 'none'`, `form-action 'self'`. No se cargan scripts externos.
- `X-Content-Type-Options: nosniff`, `Referrer-Policy: no-referrer` y `X-Frame-Options: DENY`.
- `Cache-Control: no-store` en `/api` y `/auth`; `no-cache` en los archivos estáticos del editor, para que una actualización de `ren4` no deje a un navegador con una versión vieja.

### Límites

| Qué | Límite |
|---|---|
| Cuerpo de perfil (`POST /api/profiles`, `PUT`, `validate`) | 2 MB |
| Imagen (`PUT .../assets/...`) | 32 MB |
| Paquete `.ren4` (`POST /api/import/ren4`) | 64 MB (`HostOptions.MaxPackageBytes`) |
| Cualquier otro cuerpo JSON | 64 KB |
| Conexiones WebSocket abiertas | 16 |

Las respuestas JSON escriben tildes, eñes y emoji tal cual (no como `\u00F3`) y dejan `<`, `>` y `&` sin escapar. Es seguro porque la API siempre responde `application/json` con `nosniff`: un navegador nunca la interpreta como HTML. Los `profile.json` que guarda reN4 se escriben igual.

Un cuerpo demasiado grande responde **413**. El servidor lo lee y descarta (hasta 4 veces el límite) para que el cliente reciba la respuesta y no una conexión cortada.

### Acciones sensibles

La aprobación vive en la base (`approvals`), **fuera del perfil**, ligada a `ApprovalKey.Compute(acción, variables)`: el JSON de la acción más el valor de las variables que usa. Por eso:

- Editar la acción, o cambiar una variable que usa, invalida la aprobación. Volver al texto aprobado la vuelve a validar.
- Mover la tecla a otra coordenada la conserva.
- Es por usuario: lo aprobado por `owner` no vale para `ana`.
- Una secuencia con pasos sensibles se aprueba como **una sola** acción (la que dispara el control).
- Las acciones de tipo desconocido se listan, pero no se pueden aprobar.
- Guardar un perfil **no** aprueba nada, salvo con `?approveEdited=true` (abajo), que solo envía el editor. Los demás clientes aprueban con `POST /api/approvals` después de mostrar al usuario lo que hará la acción.
- El resumen guardado no incluye el texto de `text.type`.

#### Aprobar al guardar (`approveEdited`)

`PUT /api/profiles/{id}?approveEdited=true` y `POST /api/profiles?approveEdited=true` existen para una sola cosa: que **el editor** apruebe al guardar lo que el usuario acaba de escribir en él, sin pedirle un segundo paso por una acción que él mismo creó (plan §8). **Ningún otro cliente debe usarlo**: ni scripts, ni la CLI, ni un asistente que configure por el usuario (T25). Esos aprueban con `POST /api/approvals`, después de mostrar al usuario lo que hará cada acción. Un valor distinto de `true`, o sin el parámetro, no aprueba nada.

Con el parámetro, tras guardar con éxito (un 409 o un 422 no aprueban nada) se aprueban las acciones sensibles aprobables del perfil nuevo que cumplan **las dos** condiciones:

- su clave de aprobación no está aprobada y no existía en la versión anterior del archivo (la que coincide con `If-Match`, leída bajo el mismo bloqueo que el guardado);
- su JSON, sin expandir variables, no coincide con el de ninguna acción sensible **pendiente** de la versión anterior ni de las versiones del historial del perfil (cuya clave, con las variables de esa versión, no esté aprobada hoy). Así, mover una acción importada o editada a mano a otra tecla, copiarla, cambiar una variable que usa, o borrarla y volver a ponerla con deshacer en otro guardado, no la aprueba.

Límites conocidos:

- El historial guarda las últimas 50 versiones. Una acción pendiente que se retiene en deshacer a lo largo de más de 50 guardados y se vuelve a poner sí se aprueba.
- Salvo al reemplazar con `/api/import/json`, importar y editar a mano no agregan entradas al historial; la versión externa entra como `file` recién cuando el editor guarda encima. El editor vacía su portapapeles cada vez que recarga el archivo, para que una acción copiada de una versión que nunca llegó al historial no se apruebe al pegarla.
- Editar una acción pendiente en el editor la aprueba con el texto nuevo. En una secuencia, cualquier cambio (también reordenar pasos) aprueba la secuencia entera con sus pasos; el aviso del editor lista lo aprobado.

En `POST` no hay versión anterior: se aprueban todas las aprobables. Las de tipo desconocido nunca. Si la versión anterior no se puede leer, no se aprueba nada. Importar, duplicar, restaurar del historial, `ren4 import` y los archivos editados a mano nunca aprueban: esos endpoints ignoran el parámetro.

La respuesta trae `approved: [{ path, summary }]` y cada aprobación queda en `logs/ren4.log` con el perfil, la ruta, el tipo de acción y el origen "editor", sin el resumen (que puede traer comandos o URL con secretos).

## Errores

Todos los errores de la API tienen la misma forma, con el mensaje en español:

```json
{ "error": "El perfil tiene errores y no se guardó.", "issues": [
  { "severity": "Error", "path": "/pages/0/keys/9,9", "code": "key.out-of-range", "message": "..." } ] }
```

`issues` solo aparece cuando hay problemas de un perfil; `path` es un JSON Pointer.

| Código | Cuándo |
|---|---|
| 400 | Cuerpo no válido, ruta de imagen no permitida, parámetros que faltan |
| 401 | Sin sesión |
| 403 | `Origin` no permitido o ausente, falta el token CSRF o es incorrecto |
| 404 | No existe el perfil, la imagen, la entrada del historial o la ruta |
| 409 | Conflicto de revisión, el perfil ya existe, o el equipo no puede ejecutar el comando (por ejemplo, no está conectado) |
| 413 | Cuerpo demasiado grande |
| 421 | `Host` no permitido |
| 422 | El perfil tiene errores (con `issues`), o la imagen no coincide con su extensión |
| 428 | Falta `If-Match` al guardar |
| 429 | Demasiados códigos de inicio de sesión pendientes |
| 503 | Demasiadas conexiones WebSocket |

## Endpoints

### Sesión

| Método y ruta | Descripción |
|---|---|
| `POST /auth/code` | Cuerpo `{ "secret" }`. Devuelve un código de un solo uso. Sin cookie ni `Origin`. |
| `GET /auth?code=...` | Canjea el código, pone la cookie y redirige (302) a `/`. Con un código malo, 403. |
| `GET /api/session` | `{ userId, displayName, csrfToken, port, version }` |
| `DELETE /api/session` | Cierra la sesión actual (cookie, `Origin` y token CSRF como cualquier escritura). Responde 204 y borra la cookie; la sesión deja de valer. La CLI lo llama al terminar cada comando que abrió sesión (`ren4 approve`), para que no se acumulen: el host guarda como máximo 64 sesiones y, al llenarse, descarta la que vence antes. Si la llamada falla, la CLI no lo trata como error. |

### Estado y eventos

| Método y ruta | Descripción |
|---|---|
| `GET /api/status` | `RuntimeStatus`: usuario, estado del equipo, perfil y página activos, aplicación al frente y resumen de perfiles (errores, avisos y aprobaciones pendientes). |
| `WS /api/events` | Exige cookie y `Origin`. Primero envía un evento `status` con el estado actual; después, cada `RuntimeEvent` como un mensaje JSON de texto, con el discriminador `kind`: `status`, `input`, `action`, `profile`. Si el cliente es lento, se descartan los eventos más viejos (cola de 256). |

Los tipos de `status` y de los eventos son los de `ReN4.Core.Runtime` (`RuntimeStatus`, `RuntimeEvent`).

### Perfiles

Los perfiles son los del usuario activo (`users/<id>/profiles/<perfil>/profile.json`).

| Método y ruta | Descripción |
|---|---|
| `GET /api/profiles` | Lista de `ProfileSummary`: `id`, `name`, `revision`, `errors`, `warnings`, `pendingApprovals`. |
| `GET /api/profiles/{id}` | `{ id, status, revision, profile, issues, raw }`. `status` es `loaded`, `usingLastValid` (el archivo en disco tiene errores y se muestra la última versión válida) o `failed` (sin versión válida; `profile` no viene). En los dos últimos casos `raw` trae el texto del archivo para poder repararlo. Lleva `ETag` con la revisión (SHA-256 del archivo). |
| `POST /api/profiles` | Crea un perfil (el `id` va en el cuerpo). **201** con `Location`; 409 si ya existe; 422 si tiene errores. Acepta `?approveEdited=true` (ver [Aprobar al guardar](#aprobar-al-guardar-approveedited)). |
| `PUT /api/profiles/{id}` | Guarda. Exige `If-Match: <revisión>` (con o sin comillas). **409** si el archivo cambió en disco desde esa revisión, **422** si tiene errores (no se escribe nada), **428** si falta `If-Match`. Devuelve `{ id, revision, issues, approved }` con los avisos y las acciones aprobadas al guardar (vacío si no hubo). Acepta `?approveEdited=true` (ver [Aprobar al guardar](#aprobar-al-guardar-approveedited)). |
| `DELETE /api/profiles/{id}` | **Mueve** la carpeta a `<REN4_HOME>/backups/profiles-eliminados/<usuario>-<id>-<fecha>/`. Nunca borra. Devuelve `{ backup }`. |
| `POST /api/profiles/{id}/duplicate` | Copia el perfil. Cuerpo `{ id, name? }`: `id` es el id del perfil nuevo (obligatorio y válido) y `name` su nombre (si falta, el original más " (copia)"). Copia `profile.json` y las imágenes; **no copia aprobaciones ni historial**: la copia empieza sin acciones aprobadas. **201** con `Location`; 409 si el id existe. |
| `POST /api/profiles/{id}/validate` | Valida el cuerpo sin guardar. Devuelve `{ valid, issues }` (siempre 200). |
| `GET /api/profiles/{id}/history` | Entradas del historial, de la más nueva a la más vieja: `{ id, revision, source, createdAt }`. Se conservan las últimas 50. |
| `POST /api/profiles/{id}/history/{entrada}/restore` | Vuelve a guardar esa versión (si sigue siendo válida) y agrega una entrada nueva. |

Cada guardado agrega una entrada con `source: "editor"`. Antes de reemplazar un archivo, si su versión anterior no estaba en el historial (por ejemplo, la editaste a mano), también se guarda, con `source: "file"`.

### Plantillas

`source` es `builtin` (incluidas en el programa, de solo lectura) o `user` (las del usuario activo, en `users/<id>/templates/`).

| Método y ruta | Descripción |
|---|---|
| `GET /api/templates` | `{ appsChecked, templates: [{ source, id, name, description, profile, sensitive, apps, error }] }`. `sensitive` tiene la forma de las [aprobaciones](#aprobaciones). `apps` es `[{ path, app, installed }]`: `installed` solo viene si el usuario permitió leer las apps instaladas (`appsChecked`). Una plantilla ilegible viene con `error` y sin `profile`. |
| `GET /api/templates/{source}/{id}/assets/{ruta}` | Una imagen que la plantilla usa. **404** para cualquier otro archivo y para los enlaces simbólicos. |
| `POST /api/templates/{source}/{id}/use` | Crea un perfil. Cuerpo `{ id, name }`, los dos obligatorios. **201** con `Location`; **409** si el id existe: nunca reemplaza. No aprueba nada. |
| `POST /api/templates` | Guarda un perfil como plantilla. Cuerpo `{ profileId, id, name, includeValues? }`. Sin `includeValues: true`, los valores de las variables y del entorno de los comandos se guardan vacíos. Nunca copia `activateWhen`, aprobaciones ni historial. **201**; **409** si el id existe. |
| `DELETE /api/templates/user/{id}` | **Mueve** la carpeta a `<REN4_HOME>/backups/plantillas-eliminadas/<usuario>-<id>-<fecha>-<azar>/`. Devuelve `{ backup }`. |

### Importar y exportar

| Método y ruta | Descripción |
|---|---|
| `GET /api/profiles/{id}/export` | Descarga el perfil como `<id>.ren4` (ZIP; `Content-Disposition: attachment`). No incluye aprobaciones ni historial. |
| `GET /api/export` | Todos los perfiles del usuario activo en un solo `.ren4`. |
| `POST /api/import/json` | Cuerpo `{ text, replace?, dryRun? }`. Los dos indicadores valen `false` por defecto. Acepta hasta 2 MiB de texto UTF-8 (`MaxProfileBytes`, **413** si se supera). Devuelve **200** con `{ success, profiles, error?, backup? }`. |
| `POST /api/import/ren4` | Cuerpo: los bytes del `.ren4` (hasta `MaxPackageBytes`). Si un perfil ya existe se importa con otro id (`id-2`…); un `.ren4` nunca reemplaza nada. Devuelve **200** con `ImportResponse`: `{ success, profiles: [{ id, name, renamed }], messages: [{ severity, code, text, location }], sensitiveActions }`. Si el paquete es inválido, `success` es `false` y los motivos van en `messages`. |
| `POST /api/import/streamdock/analyze` | Cuerpo `{ path }` (ruta absoluta de este Mac; admite `~/`). **No escribe nada.** Devuelve **200** con `{ success, candidates, messages }`. Cada candidato: `{ sourceId, name, deviceType, deviceName, isN4Family, pages, keys, knobs, apps, assignedToN4E }`. `deviceType` es el `DeviceUUID` del manifiesto (el **tipo** de equipo, sin espacios sobrantes); `isN4Family` es cierto para `MBox-N4E`, `MBox-N4`, `N4ProE` y `N4Pro` (misma rejilla); `connected` es cierto si el tipo es de un equipo que el usuario conectó a StreamDock (los `DeviceUUID` de las secciones `...DeviceConfig` de `config/StreamDockConfig.plist`; si no se puede leer, `MBox-N4E`/`MBox-N4`, y `MBox-N4` cuenta como N4E): esos son los que se importan por defecto, y los N4 Pro que no lo son quedan como compatibles; `assignedToN4E` marca el perfil que StreamDock tiene asignado al N4E (sale de `config/StreamDockConfig.plist`; si no está, ninguno). Primero van los conectados. El número de serie nunca se lee. Sin perfiles: `success: false` y `streamdock.not-found` en `messages`. |
| `POST /api/import/streamdock` | Cuerpo `{ path, reflow?, profiles?, replace? }`. `path` es una ruta absoluta de este Mac (admite `~/`) a la carpeta de perfiles de StreamDock o a un perfil. Los originales no se tocan. `profiles` es la lista de `sourceId` a importar (los del análisis); **sin lista solo se importan los perfiles del equipo conectado (`connected`)** y el resto se omite con un único mensaje (`streamdock.omitted`) agrupado por equipo. `reflow` (por defecto `true`) solo afecta a los perfiles de otros equipos. Con `replace: true`, si ya existe un perfil con el id que tocaría, se **reemplaza** en lugar de crear `id-2`: antes se guarda un `.ren4` de esos perfiles en `backups/importacion-<fecha y hora>.ren4` (permisos `0600`) y, si el respaldo falla, no se escribe nada. Si la conversión de un perfil falla, el perfil existente no se toca. Los avisos de la respuesta son como mucho 500 (los errores nunca se recortan; una línea final `import.messages-omitted` dice cuántos se dejaron fuera). Si la escritura falla a mitad, `success` es `false`, `profiles` lista solo los que sí se escribieron (y se recargan) y el mensaje apunta al respaldo. Devuelve `ImportResponse` y además `actions` (conteos), `actionDetails` (solo las que no se convirtieron limpiamente, hasta 2000; las no soportadas pueden traer `group`, por ejemplo "Integración no soportada: OBS") y `backup` (ruta relativa a la carpeta de datos) cuando hubo reemplazos. Cada perfil importado trae `replaced` y sus propios conteos en `actions`. |

Las acciones sensibles importadas llegan **sin aprobar**.

#### Revisar e importar JSON

`text` admite un perfil, una lista o `{ "profiles": [...] }`, incluso en un bloque Markdown rodeado de texto. El límite es de 50 perfiles por respuesta. Cada elemento de `profiles` en la respuesta incluye `id`, `name`, `exists`, el perfil normalizado si se pudo leer (`profile`), `issues`, `pending` (ruta y resumen de cada acción pendiente) y los conteos `keys`, `knobs` y `zones`. Los controles comunes cuentan una sola vez.

Con `dryRun: true` se revisa el lote sin guardar, respaldar ni recargar. Un id existente requiere `replace: true`, incluso al revisar. Si hay errores de validación en cualquier perfil, el lote entero queda sin guardar. Un tipo de acción desconocido bloquea la importación. Los campos desconocidos generan avisos.

Al reemplazar, primero se crea un paquete `.ren4` en `backups/`. Si falla el respaldo se cancela la importación. El historial guarda la versión anterior como `file`. Cada escritura es atómica por perfil y el motor recarga cada perfil guardado. Si falla la escritura a mitad del lote, el mensaje indica cuáles se guardaron. La importación no concede aprobaciones. Las aprobaciones previas del usuario para acciones idénticas se conservan.

### Imágenes

`GET` y `PUT /api/profiles/{id}/assets/{*ruta}`

- La ruta es relativa a la carpeta del perfil, por ejemplo `assets/logo.png`.
- Se rechaza (400) una ruta con `..`, absoluta, con `\`, `%`, `:` ni caracteres de control, con segmentos vacíos u ocultos (que empiezan con `.`), de más de 200 caracteres, o sin extensión `png`, `jpg`, `jpeg`, `gif`, `webp` o `bmp`.
- No se sigue ningún enlace simbólico dentro del perfil.
- `PUT` comprueba además los primeros bytes: un archivo `.png` que no es PNG da 422. Responde 204.
- `GET` con `?still=true` entrega la miniatura quieta de la imagen.

#### Miniaturas quietas

`?still=true` en la imagen de un perfil o de un pack devuelve un cuadro quieto en PNG, de hasta 128 px de lado y sin agrandar. Es el primero salvo que esté en blanco o casi vacío (menos de la mitad de lo dibujado en el cuadro más lleno, como en los dibujos que se trazan solos): entonces es el primero que llega al 90 %. Si la animación supera los límites para decodificarla entera (300 cuadros o 64 MB), se entrega el primer cuadro aunque esté en blanco: la miniatura queda vacía. Valen las mismas reglas de rutas y la misma sesión que para la imagen. El encabezado `X-ReN4-Animated` (`true` o `false`) dice si el original se mueve. Se respetan los límites de tamaño de `ImageLimits`; una imagen vacía, demasiado grande o que no se puede leer da **422** con el motivo en `error`.

### Packs de iconos

Packs `.sdIconPack` de StreamDock (formato en [formato-streamdock.md](formato-streamdock.md)). Se instalan por usuario en `users/<id>/iconpacks/<id-del-pack>/` (permisos 0700). El id sale del nombre de la carpeta sin la extensión, en minúsculas y solo con `a-z`, `0-9`, `.` y `-`. Todo va detrás de la sesión y, los cambios, del token CSRF. reN4 muestra la licencia de cada pack y nunca los redistribuye.

| Método y ruta | Descripción |
|---|---|
| `POST /api/iconpacks/import` | Cuerpo `{ path }`: ruta absoluta (admite `~/`) a una carpeta `.sdIconPack` o a una carpeta que los contiene (la de StreamDock es `~/Library/Application Support/HotSpot/StreamDock/icons`). Devuelve **200** con `{ success, imported: [{ id, name, icons }], omitted: [{ pack, item, reason }], summary }`. 400 si la ruta falta o no es absoluta; 404 si no existe la carpeta. Un pack con errores no impide importar los demás: va en `omitted`. |
| `GET /api/iconpacks` | `{ packs: [{ id, name, author, version, url, description, iconCount, iconUrl, hasLicense }], problems: [{ id, message }] }`. Un pack instalado con errores va en `problems`. `url` solo es una dirección `http` o `https`. |
| `GET /api/iconpacks/search?q=&alt=&type=&pack=&offset=&limit=` | `{ total, offset, items: [{ packId, packName, path, name, animated }] }`. Busca imágenes en todos los packs instalados, o en `pack`. Compara nombre, etiquetas, ruta y nombre del pack sin distinguir mayúsculas ni tildes: tienen que estar todas las palabras de `q` **o** todas las de `alt` (la misma búsqueda en otro idioma, para que «musica» encuentre «music»). De `q` y `alt` se usan los primeros 200 caracteres. `type` es `all` (por defecto), `gifs` (animadas: GIF y WebP animado) o `icons` (el resto). `offset` empieza en 0 y `limit` vale 24 por defecto (1 a 100). Un valor no válido da 400 y un pack que no existe, 404. Un pack con errores, o que sea un enlace simbólico, se saltea. No consulta internet. |
| `GET /api/iconpacks/{id}/icons?q=&offset=&limit=` | `{ total, offset, icons: [{ path, name, tags }] }`. `q` busca palabras en el nombre y las etiquetas, sin distinguir mayúsculas ni tildes (todas las palabras deben aparecer). `limit` por defecto 100, máximo 500; un valor fuera de rango da 400. `path` es relativa a la carpeta del pack (por ejemplo `icons/gato.png`). |
| `GET /api/iconpacks/{id}/files/{*ruta}` | La imagen, con su tipo. Solo sirve imágenes de la carpeta de imágenes del pack y el icono del pack; el resto (manifiesto, lista, licencia, rutas con `..`) da 404. Con `?still=true` entrega su [miniatura quieta](#miniaturas-quietas). |
| `GET /api/iconpacks/{id}/license` | El texto de la licencia, siempre como `text/plain`. 404 si el pack no trae una. |
| `DELETE /api/iconpacks/{id}` | Borra el pack del usuario. 204; 404 si no existe. |

Al importar:

- Se copian solo `manifest.json`, una `icons.json` normalizada (con lo que sí se copió y las etiquetas recortadas; si el pack no traía lista, se arma con las imágenes de su carpeta), la licencia, el icono del pack y las imágenes PNG, JPG, GIF o WebP.
- Se omite, con su motivo, todo lo que sea un enlace simbólico, una ruta que escapa del pack, un formato no permitido o un archivo que no es la imagen que dice ser.
- Límites por pack: 10 000 iconos, 300 MB y 32 MB por imagen.
- Se arma en una carpeta temporal y se mueve al final: si el pack ya existía, lo reemplaza entero.

Para usar un icono en un perfil, el editor descarga la imagen y la sube con `PUT /api/profiles/{id}/assets/...`: el perfil no depende del pack instalado.

### Apps instaladas

- `GET /api/apps` devuelve `{ enabled, apps: [{ name, bundleId }] }` con `Cache-Control: no-store`. Sin permiso devuelve `enabled: false` y una lista vacía sin explorar carpetas.
- `GET /api/apps/{id}/icon` devuelve el icono de esa app como PNG de 224×224, con lugar abajo para el texto. Usa el mismo permiso: sin él responde **403** y no explora carpetas. Responde **404** si la app no está o su icono no se puede leer.
- `PUT /api/apps/settings` recibe y devuelve `{ enabled }`. Requiere la sesión local, el origen y el token CSRF. La preferencia `apps.installed` pertenece al usuario activo. La interfaz solicita aceptación explícita antes de activarla.

Se buscan paquetes `.app` en `/Applications`, `/System/Applications` y `~/Applications`, hasta tres niveles de subcarpetas. Se omiten directorios ocultos, enlaces, apps auxiliares dentro de otros paquetes de aplicación e identificadores incompatibles. CoreFoundation lee los metadatos. Solo se devuelve un resultado por identificador. No se envían rutas ni se guarda el inventario en la base. Un perfil conserva el identificador elegido.

### GIPHY

El cliente de escritorio consulta directamente la API y descarga el GIF para el panel. El navegador carga las miniaturas desde los servidores de imágenes de GIPHY. La [guía de integración](https://developers.giphy.com/docs/api/) restringe el almacenamiento de copias. La selección nueva guarda una copia en los recursos del perfil mediante la API de imágenes, en conflicto con esa restricción. Las referencias anteriores siguen disponibles en línea.

| Ruta | Resultado |
| --- | --- |
| `GET /api/giphy/settings` | Devuelve `{enabled}` para el usuario activo. Por defecto está desactivado. |
| `PUT /api/giphy/settings` | Recibe `{"key":"…"}` para activar o `{"key":null}` para desactivar y eliminar la clave del Llavero. Devuelve solo `{enabled}`. |
| `GET /api/giphy/search?q=…` | Hasta 24 resultados en `items`, con `id`, `preview`, `still` (miniatura quieta, con las mismas reglas de dirección que `preview`), `credit` y `title`. Los resultados sin alguna de las dos miniaturas válidas se omiten. Consulta de hasta 50 caracteres y clasificación G. |
| `POST /api/giphy/select/{id}` | Autoriza ese identificador para el usuario local. Los perfiles solo pueden usar identificadores alfanuméricos de 1 a 64 caracteres, excluyentes con `icon.file`. |
| `GET /api/giphy/download/{id}` | Devuelve `image/gif` para una selección autorizada del usuario activo. Requiere GIPHY habilitado. |

### Iconos desde internet (Iconify)

El editor busca solo cuando el usuario lo pide (Enter, **Buscar en internet** o una sugerencia). Antes [interpreta el texto](editor.md#qué-entiende-la-búsqueda-de-iconos) sin salir a la red y pide hasta 6 nombres repartidos en 3 ideas, cada uno con `limit=64` y `prefixes` con la lista corta de colecciones (`ReN4.Web/Editing/IconCollections.cs`); como mucho 3 búsquedas a la vez. Si una idea no encuentra nada ahí, pide su primer nombre sin `prefixes`. Si la corrección de una sola palabra es dudosa, uno de los 6 nombres es la palabra tal como se escribió (y las ideas son como mucho 2), pedida con la lista corta más `simple-icons`, sin ampliar. Con **Solo animados** usa `prefixes=svg-spinners,line-md`. Descarta las respuestas obsoletas. El host consulta hasta cuatro colecciones en paralelo por búsqueda y conserva el orden de los resultados.

**Solicitudes a Iconify por cada búsqueda del usuario:** hasta 6 búsquedas y hasta 8 descargas de cuerpos por cada una (una por colección de la lista, más una si alguna supera los 40 nombres de un lote), 54 solicitudes en el peor caso y menos cuando los iconos ya están en memoria, más la lista de colecciones una vez por día. Con una corrección dudosa, la búsqueda de lo escrito tiene una colección más (hasta 9 descargas) y el peor caso es 55. Cada idea sin resultados en la lista corta, y cada idea al ampliar con **Buscar en todas las colecciones**, suma una búsqueda general (hasta 3), cada una con descargas de las colecciones que aparezcan entre sus 84 primeros resultados.

Los cuerpos se guardan en memoria durante una hora, hasta 4000; al pasar el límite salen los más viejos.

Búsqueda de iconos en el catálogo público **Iconify** (`https://api.iconify.design`) para guardarlos como un pack local. Las respuestas de errores de red no son excepciones: son un mensaje en español (por ejemplo "No se pudo conectar con Iconify…") con **502**.

Reglas de la salida a internet (`src/ReN4.Host/OnlineIcons/`):

- Solo `https` y solo el host `api.iconify.design`, fijo en el código. No se siguen redirecciones; una respuesta de otra dirección se descarta.
- Plazo de 10 s por solicitud y respuesta de hasta 2 MB. User-Agent `reN4`, sin cookies ni datos del usuario.
- Los prefijos y nombres de iconos solo admiten `a-z`, `0-9` y guiones; cualquier otra cosa se rechaza antes de armar la dirección.
- Solo se ofrecen colecciones **monocromas** (`palette: false`) con licencia MIT, Apache-2.0, ISC, BSD-2-Clause, BSD-3-Clause, CC0-1.0, CC-BY-3.0, CC-BY-4.0, OFL-1.1 o Unlicense. La lista se guarda 24 h en memoria.
- Los SVG no se entregan al navegador: el host los dibuja con un rasterizador propio (`ReN4.Rendering/SvgIconRasterizer`) que solo entiende `path`, `circle`, `ellipse`, `rect`, `line`, `polyline`, `polygon` y `g`. Para los animados admite un subconjunto numérico de `animate` y `animateTransform` con rotación, escala, traslación, opacidad, geometría y trazos. Se limita a 32 animaciones por icono, seis segundos y 72 cuadros. Un icono con cualquier otro elemento (`script`, `image`, `use`, `style`, `foreignObject`, gradientes...) o con un DTD se rechaza, y la búsqueda lo omite.

| Método y ruta | Descripción |
|---|---|
| `GET /api/icons/online/settings` | `{ enabled }`. Preferencia `icons.online` del usuario; por defecto `true`. Responde aunque esté desactivada. |
| `PUT /api/icons/online/settings` | Cuerpo `{ enabled }`. Activa o desactiva la búsqueda para el usuario activo. |
| `GET /api/icons/online/collections` | `{ collections: [{ prefix, name, author: { name, url }, license: { title, spdx, url }, total }] }`, ordenadas por nombre. |
| `GET /api/icons/online/search?q=&prefix=&prefixes=&limit=` | `{ icons: [{ prefix, name, animated }] }`. `q` es obligatorio (hasta 100 caracteres); `prefix` filtra por una colección (404 si no está entre las ofrecidas); `prefixes` filtra por varias, separadas por comas (hasta 16; 400 si alguna está mal escrita o la lista es más larga; las que no se ofrecen se ignoran, y sin ninguna devuelve una lista vacía sin consultar). No se admiten los dos a la vez. `limit` por defecto 60, máximo 200. Deja fuera los iconos que no se pueden dibujar. |
| `GET /api/icons/online/preview/{prefix}/{nombre}.png?size=&color=` | Miniatura PNG dibujada por el host. Cuando `animated` es verdadero usa la extensión `.webp` y devuelve WebP animado. `size` de 32 a 256 (por defecto 64); `color` es `RRGGBB` o `#RRGGBB` (codifica el `#` como `%23`; por defecto blanco). 404 si no existe o la colección no se ofrece; 422 si el icono no es compatible. Con `?still=true`, la variante `.webp` entrega su [miniatura quieta](#miniaturas-quietas) en PNG. |
| `POST /api/icons/online/save` | Cuerpo `{ prefix, name, color }` (`color` opcional, blanco por defecto). Dibuja el icono a 256 px y lo guarda en el pack `iconify-<prefix>` del usuario. Devuelve `{ packId, path }`: `path` es relativa al pack (`icons/<nombre>-<rrggbb>.png` o `.webp`) y va después de `/api/iconpacks/{packId}/files/`; desde ahí el editor sigue el mismo flujo que con cualquier pack. |

Con la preferencia desactivada, todos menos `settings` responden **403** con "La búsqueda de iconos en internet está desactivada." y se detienen las consultas a Iconify. GIPHY tiene su propia preferencia.

Un pack `iconify-<prefix>` sigue el formato de los demás (ver arriba) y se amplía icono a icono: `manifest.json` (nombre `"<colección> (Iconify)"`, autor y `URL` de la colección en `icon-sets.iconify.design`), `icons.json` (nombre y etiquetas) y `license.txt` (colección, autor, licencia con su SPDX y URL, origen y fecha de descarga). El mismo icono con otro color es otro archivo (`<nombre>-<color>.png` o `.webp`); con el mismo color, no se repite. Mismos límites y misma escritura atómica que la importación (la imagen se escribe antes que la lista, así la lista nunca nombra un archivo que no está). Los errores de validación dan 400, un icono o colección que no existe 404, uno no compatible 422.

### Aprobaciones

| Método y ruta | Descripción |
|---|---|
| `GET /api/profiles/{id}/approvals` | Acciones sensibles: `{ path, pageId, control, slot, type, summary, approved, approvable }`. `path` es el JSON Pointer de la acción, por ejemplo `/pages/0/keys/1,1/onPress`. |
| `POST /api/approvals` | Cuerpo `{ "profileId", "path" }`. Aprueba esa acción. |
| `DELETE /api/approvals` | Mismo cuerpo. Revoca la aprobación. |

Después de aprobar o revocar se llama a `IDeckRuntime.ReloadProfileAsync`. El perfil debe estar sin errores.

### Usuarios y equipo

| Método y ruta | Descripción |
|---|---|
| `GET /api/users` | `{ id, displayName, active, createdAt, lastUsedAt }` |
| `PUT /api/users/active` | Cuerpo `{ "id" }`. Cambia el usuario activo (pasa por `IDeckRuntime.SwitchUserAsync`) y lo recuerda. |
| `POST /api/profiles/{id}/activate` | Cuerpo opcional `{ "pageId" }`. Activa el perfil en el equipo. |
| `PUT /api/device/brightness` | Cuerpo `{ "value": 0-100 }`. |
| `POST /api/profiles/{id}/test-action` | Cuerpo `{ "pointer": "/pages/0/keys/1,1/onPress" }`. Ejecuta esa acción con las mismas reglas de seguridad que una pulsación. |

Los comandos de equipo responden 200 si el runtime los acepta, y **409** con el mensaje del runtime si no puede (por ejemplo, "El equipo no está conectado").

## Runtime

El host no depende del motor: recibe un `IDeckRuntime` en `HostOptions.RuntimeFactory`. Sin fábrica usa `OfflineDeckRuntime`, que informa el equipo como no conectado, lee los perfiles del disco y responde los comandos de equipo con un mensaje claro. También observa la carpeta de perfiles del usuario (con 300 ms de espera): si un `profile.json` cambia fuera del editor, emite `ProfileReloadedEvent` con la revisión nueva, así que el editor avisa de "archivo cambiado" también con `--offline`. Si aparece o desaparece una carpeta de perfil, emite además `StatusChangedEvent` con la lista nueva, para que el editor la actualice sin recargar. Lo que guarda el propio editor no se anuncia dos veces. Para conectar el motor, basta con pasar `RuntimeFactory = services => new DeckEngine(...)`; el host libera el runtime al cerrar.

## Línea de comandos

```text
ren4 run [--user id] [--port n] [--no-browser] [--offline]
ren4 guide
ren4 actions [--json]
ren4 validate <carpeta|profile.json> [--json]
ren4 import json <archivo> [--replace] [--dry-run]
ren4 doctor [--port n]
ren4 approve <perfil> [--list | --all | --path <puntero>]
ren4 open
ren4 import streamdock <carpeta> [--dry-run] [--all] [--replace]
ren4 import ren4 <archivo.ren4> [--dry-run]
ren4 users [list | add <id> <nombre>]
```

`--user <id>` vale en todos los comandos. Códigos de salida: **0** correcto, **1** error de uso, **2** se encontraron problemas. Ejecuta el programa con `dotnet ruta/ren4.dll ...`.

### `ren4 approve` con `ren4 run` en marcha

Si `ren4 run` está en marcha (`run/host.json` existe y su PID vive), `ren4 approve` **no escribe en la base**: abre una sesión con el host igual que el editor (el secreto de `host.json` compra un código en `POST /auth/code`, `/auth?code=…` entrega la cookie y `GET /api/session` el token CSRF) y usa `GET /api/profiles/{id}/approvals` y `POST /api/approvals`. Así el host llama a `ReloadProfileAsync` y el motor recarga el perfil en el momento. `--all` aprueba una por una las acciones pendientes.

Sin el host en marcha escribe directo en la base, y el motor lee las aprobaciones cuando arranque. `--list`, `--all` y `--path` dan los mismos mensajes y códigos de salida por los dos caminos. Si indicas con `--user` a un usuario distinto del que sirve el host, también se escribe directo en la base: no afecta al perfil que está en pantalla. Al terminar cierra su sesión con `DELETE /api/session`. Si el host no responde o rechaza el secreto, sale con 2 sin tocar la base y sugiere cerrar `ren4 run` o borrar `run/host.json` (por ejemplo, si ese archivo es viejo y su PID lo reutilizó otro programa). Un `host.json` con un puerto fuera de 1–65535 se trata como si no hubiera host. Si `--all` falla a mitad de camino, el mensaje lista las acciones que sí quedaron aprobadas.

### Configuración con IA

`ren4 guide` imprime la [guía generada](guia-para-ia.md). `ren4 actions --json` entrega el catálogo. `ren4 validate --json` devuelve una lista de problemas con `path`, `code`, `severity` y `message`. Sale con 2 si hay errores de validación.

### `ren4 import`

- `ren4 import json <archivo> [--dry-run] [--replace]` usa la API si el host está en marcha para el mismo usuario. En otro caso importa directamente. Conserva los ids y rechaza colisiones salvo con `--replace`.

- `ren4 import streamdock <carpeta>` convierte los perfiles `.sdProfile` de esa carpeta con el mismo importador que `POST /api/import/streamdock`. **Por defecto importa solo los perfiles del equipo que conectaste a StreamDock** (normalmente el N4E; los N4 Pro de fábrica se ofrecen como compatibles pero no se importan) y avisa en una línea de cuántos de otros equipos omitió; `--all` importa todos. Muestra el informe resumido (perfiles, conteos de acciones, acciones no soportadas por tipo o integración y avisos, con los repetidos agrupados). El origen nunca se modifica.
- `--replace` (con `streamdock` y `json`): si ya existe un perfil con el id que tocaría, lo reemplaza en lugar de crear `id-2`. Antes guarda un `.ren4` de esos perfiles en `backups/importacion-<fecha y hora>.ren4` (permisos `0600`) y muestra su ruta; si el respaldo falla, no escribe nada.
- `ren4 import ren4 <archivo.ren4>` importa un paquete exportado por reN4 (mismo importador que `POST /api/import/ren4`).
- Importa en la carpeta de perfiles del usuario (`--user` para otro). Con paquetes y StreamDock, si un id ya existe se usa otro (`id-2`…): solo `--replace` reemplaza, y con respaldo. Las acciones sensibles llegan sin aprobar; `ren4 approve` las revisa.
- `--dry-run` hace todo el trabajo y muestra el mismo informe (con `streamdock`, antes lista cada perfil de la carpeta con su equipo y si se importaría o se omitiría; con `--replace` no escribe ni el respaldo), pero no escribe nada en `REN4_HOME` cuando todavía no existe `ren4.db`: entonces no lo crea ni abre, y una carpeta de perfiles que no existe cuenta como vacía (solo existe `owner`; otro `--user` sale con 1, igual que la importación real). Con una base existente puede abrirla.
- Código de salida **0** si todo se convirtió; **1** por uso incorrecto o usuario desconocido; **2** si el origen no existe o no es válido, o si hubo errores o acciones no soportadas (en ese caso los perfiles igualmente se importan, salvo con `--dry-run`).

### `ren4 doctor`

Además de la carpeta de datos, la base, el registro, el puerto, el equipo y StreamDock, muestra los permisos de macOS y las herramientas del sistema que usan las acciones (`PermissionsReport`): `[OK]` si están y `[AVISO]` con el texto de cómo darlos si no. Solo lee su estado: nunca pide un permiso ni abre avisos de macOS. El permiso pertenece a la app desde la que se ejecuta `ren4` (por ejemplo Terminal), y hay que reiniciar `ren4` después de darlo. Fuera de macOS avisa que no se puede comprobar. Los permisos que faltan son avisos: no cambian el código de salida.

### Cierre de `ren4 run`

Ctrl+C (SIGINT) y las señales SIGTERM, SIGHUP (se cierra la pestaña de Terminal) y SIGQUIT cierran igual: devuelven el equipo, borran `run/host.json` y registran "ren4 se está cerrando". Si la terminal ya no existe, los errores al escribir en ella se ignoran y el cierre sigue. Al arrancar, un `run/host.json` de un proceso que ya no existe se reemplaza sin error.

### Registro (`ren4 run`)

`ren4 run` escribe en `<REN4_HOME>/logs/ren4.log` (carpeta `0700`, archivo `0600`). `ren4 doctor` muestra la ruta.

- Rota a los 5 MB y conserva como máximo 5 archivos: `ren4.log`, `ren4.1.log` … `ren4.4.log` (el más nuevo es `ren4.log`).
- Escribir no bloquea a quien registra: las líneas pasan por una cola y las escribe otro hilo. Si la cola se llena, se descartan.
- Registra: arranque y cierre, equipo conectado y desconectado, perfil activado, recargas con problemas y acciones fallidas, sin respuesta a tiempo o bloqueadas (tipo de acción, ruta y el motivo en español que da el motor, `Motivo: ...`, de hasta 300 caracteres; no argumentos) y los mensajes del propio motor (categoría `Motor`), que además siguen yendo a la consola.
- **Nunca** registra el secreto de `host.json`, códigos de sesión, cookies, tokens CSRF, el texto de `text.type` ni la salida de comandos. Además, un filtro final reemplaza por `[oculto]` el secreto del host y los valores que siguen a `code=`, `ren4_session=`, `X-ReN4-CSRF` y `"secret":`.
- Cada línea es un solo evento: los saltos de línea de un mensaje se reemplazan por espacios.
