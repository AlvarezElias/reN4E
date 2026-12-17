# T27 · Teclas y perillas con estados

T27a y T27b están integradas en el editor. Queda pendiente T27c. Una tecla de reproducción puede mostrar «Pausa» mientras suena música y «Reproducir» cuando está detenida. En una perilla, el cambio de aspecto se ve en la zona de arriba.

## T27a · Al tocar · integrada

El editor ofrece [Cambiar al tocar](editor.md#cambiar-al-tocar). Al activarlo crea dos estados que heredan la base. Permite previsualizar, añadir, duplicar, reordenar y quitar estados. La vista previa no ejecuta acciones.

- El perfil admite una lista opcional `states` con al menos dos elementos. Cada elemento puede cambiar título, icono, estilo y `onPress`. Los campos ausentes heredan el valor del control. Sin lista se conserva el comportamiento actual.
- Una pulsación corta ejecuta la acción del estado visible y avanza al siguiente, incluso en una tecla solo visual. El último vuelve al primero. Una pulsación larga con acción propia, un giro y una acción propia de la zona mantienen el estado. El toque que se delega a la perilla cuenta como pulsación de esa perilla.
- La posición se conserva en memoria por usuario, perfil, página y control. Las perillas comunes conservan la posición entre páginas. Al recargar el perfil se vuelve al estado inicial. El motor captura la acción y su ruta antes de cambiar el dibujo. Una pulsación ignorada por estar ocupado el control conserva el estado. El ciclo local avanza al aceptar la pulsación, independientemente del resultado de la acción.
- Cada acción se valida y revisa por su ruta, por ejemplo `/pages/0/keys/1,1/states/1/onPress`. Las aprobaciones siguen dependiendo de la acción y sus variables. Importar JSON o cambiar de estado nunca concede aprobación.
- El motor actualiza solo la superficie afectada. El planificador de GIF conserva la animación si la imagen sigue siendo la misma.

## T27b · Según el sistema · integrada

Una tecla o perilla con `stateSource` requiere dos estados, en orden inactivo y activo. Sin lectura inicial se usa la base. La fuente es un objeto con `type` y, cuando corresponde, `bundleId`. Ejemplo de una tecla de silencio que refleja los cambios hechos fuera de reN4.

```json
{
  "title": "Sonido",
  "onPress": { "type": "audio.mute", "mode": "toggle" },
  "stateSource": { "type": "audio.muted" },
  "states": [ { "title": "Silenciar" }, { "title": "Activar" } ]
}
```

`app.frontmost` y `app.running` siguen la app seleccionada por identificador. `media.playing` acepta únicamente `com.apple.Music` y `com.spotify.client`. Para otras apps queda T29. El motor comparte las consultas de los controles visibles y cancela las pendientes al cambiar de página, usuario o equipo, o al dormir las pantallas. La [guía del editor](editor.md#según-el-sistema) incluye una prueba manual.

## T27c · Importación de StreamDock

T27a ya actualizó el esquema, el validador, la guía de IA y los recorridos de aprobación e imágenes. Cada estado utiliza el catálogo de acciones existente. Al importar StreamDock, conservar el estado visible como inicial y traducir las acciones compatibles. Si se desconoce cómo cambia un estado, mantener el aspecto actual y avisar en el informe de importación.

Probar pulsaciones rápidas, vuelta al primer estado, perillas comunes, cambios de usuario, GIF, reposo y acciones sensibles sin aprobar en estados inicialmente ocultos.
