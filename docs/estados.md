# T27 · Teclas y perillas con estados

La primera etapa está integrada en el editor actual. Las etapas T27b y T27c están pendientes. Una tecla de reproducción puede mostrar «Pausa» mientras suena música y «Reproducir» cuando está detenida. En una perilla, el cambio de aspecto se ve en la zona de arriba.

## T27a · Al tocar · integrada

El editor ofrece [Cambiar al tocar](editor.md#cambiar-al-tocar). Al activarlo crea dos estados que heredan la base. Permite previsualizar, añadir, duplicar, reordenar y quitar estados. La vista previa no ejecuta acciones.

- El perfil admite una lista opcional `states` con al menos dos elementos. Cada elemento puede cambiar título, icono, estilo y `onPress`. Los campos ausentes heredan el valor del control. Sin lista se conserva el comportamiento actual.
- Una pulsación corta ejecuta la acción del estado visible y avanza al siguiente, incluso en una tecla solo visual. El último vuelve al primero. Una pulsación larga con acción propia, un giro y una acción propia de la zona mantienen el estado. El toque que se delega a la perilla cuenta como pulsación de esa perilla.
- La posición se conserva en memoria por usuario, perfil, página y control. Las perillas comunes conservan la posición entre páginas. Al recargar el perfil se vuelve al estado inicial. El motor captura la acción y su ruta antes de cambiar el dibujo. Una pulsación ignorada por estar ocupado el control conserva el estado. El ciclo local avanza al aceptar la pulsación, independientemente del resultado de la acción.
- Cada acción se valida y revisa por su ruta, por ejemplo `/pages/0/keys/1,1/states/1/onPress`. Las aprobaciones siguen dependiendo de la acción y sus variables. Importar JSON o cambiar de estado nunca concede aprobación.
- El motor actualiza solo la superficie afectada. El planificador de GIF conserva la animación si la imagen sigue siendo la misma.

## T27b · Según el sistema

Añadir «Según el sistema» con dos aspectos, inactivo y activo. Empezar por silencio y app al frente. Seguir con app abierta y reproducción en Música o Spotify. Para elegir una app se reutiliza el selector con consentimiento. Otras fuentes de reproducción quedan en T29.

Compartir una lectura por fuente y app entre los controles visibles. Suspender las consultas cuando se desconecta el equipo o duermen las pantallas. Si una lectura falla, conservar el último valor conocido. Sin lectura inicial usar el aspecto y la acción base. Un toque ejecuta la acción visible y solicita una lectura nueva. Solo una lectura confirmada cambia el estado.

## T27c · Importación de StreamDock

T27a ya actualizó el esquema, el validador, la guía de IA y los recorridos de aprobación e imágenes. Cada estado utiliza el catálogo de acciones existente. Al importar StreamDock, conservar el estado visible como inicial y traducir las acciones compatibles. Si se desconoce cómo cambia un estado, mantener el aspecto actual y avisar en el informe de importación.

Probar pulsaciones rápidas, vuelta al primer estado, perillas comunes, cambios de usuario, GIF, reposo y acciones sensibles sin aprobar en estados inicialmente ocultos.
