# T20 · Revisión del editor de reN4

16 de diciembre de 2026. La prioridad es que se pueda revisar, guardar y recuperar un perfil sin perder el contexto ni confundir un cambio local con uno aplicado al equipo.

## Recorrido y límites

Se probó el editor Blazor en Chrome con un servidor local en modo `--offline`, datos temporales y el ejemplo de reuniones de la guía. Se agregó una tecla para una app ficticia. Se revisaron las pantallas a 1350 × 900 y el editor de perillas también a 1024 × 800 y 390 × 800. El ancho de 390 sirve para comprobar la redistribución en una ventana angosta.

Se probaron teclado, ratón, importación JSON, cambios, reemplazo y restauración. No se ejecutaron acciones del Mac, no se usaron perfiles personales ni se consultó Iconify. La revisión no cubre VoiceOver, Safari, hardware, resultados de búsquedas reales ni todos los estados de error.

## Problemas corregidos durante la revisión

| Problema reproducido | Cambio y verificación |
|---|---|
| Tras reemplazar por JSON, Historial trataba el primer registro como actual aunque contuviera el perfil anterior. No ofrecía restaurarlo. | Cada registro se compara con la revisión en disco. Se reemplazó el perfil con otro nombre, se restauró el anterior y se comprobó el título. |
| Mayús+Tab alcanzaba botones de fondo en Nuevo perfil, Importar y Configurar con IA. Ctrl+S podía guardar el editor de fondo. | Los diálogos usan la modalidad nativa del navegador. Escape devolvió el foco al disparador en los tres casos. Ctrl+S dejó intactos los cambios sin guardar durante la configuración con IA. |
| Guardar en modo sin conexión anunciaba que el equipo ya usaba la versión nueva. | Se conserva la confirmación del guardado. Se verificó que ya no aparezca el mensaje sobre el equipo. |

## Tareas por prioridad

### T20a · Alta · Evitar que los avisos cubran los controles

En el recorrido de importar, reemplazar, restaurar y guardar, los avisos se apilan sobre el panel derecho. En Aprobaciones cubren parte del último bloque y en una ventana angosta llegan a ocultar la franja y las perillas. Cada aviso dura hasta 12 segundos y pueden coexistir cinco.

Agrupar confirmaciones repetidas en una línea de estado y reservar avisos persistentes para problemas que exijan intervención. Mantener el anuncio accesible de los cambios. Probar con tres avisos simultáneos y verificar que se pueda pulsar cada control visible, sin cerrar avisos primero.

### T20b · Alta · Revisar las acciones antes de guardar

En Pegar JSON, a 1350 × 900 el cuerpo de la vista previa requiere 1028 píxeles y dispone de 691. El botón Guardar queda visible mientras la lista de acciones pendientes está fuera de la vista. En Aprobaciones se ofrece Probar junto a una acción todavía bloqueada.

Mostrar junto al botón de guardado cuántos perfiles se reemplazan y cuántas acciones quedan pendientes. Agregar un enlace al primer pendiente y explicar el bloqueo de Probar. Comprobar que el resumen se actualice al modificar el texto y que se pueda llegar a los detalles con teclado.

### T20c · Media · Mantener el contexto en el editor

A 1024 píxeles la pestaña Historial queda sola en una segunda fila y las pestañas pasan de 43 a 80 píxeles de alto. A 390, la barra de edición mide 120 píxeles y la página con la perilla seleccionada mide 1481. No se detectó desbordamiento horizontal de la página. En la réplica, la marca «común» puede superponerse al título de la zona.

Mantener una fila de pestañas desplazable con la selección visible y navegación por flechas. Separar la marca de alcance del título. En la disposición vertical, ofrecer un salto del control seleccionado a sus campos y otro para volver. Verificar con una perilla común cuyo título tenga dos líneas.

### T20d · Media · Unificar los puntos de entrada

La pantalla vacía repite Crear e Importar. El diálogo Importar solo ofrece paquetes y StreamDock, aunque Pegar JSON también importa perfiles. En Imagen, «Elegir de un pack» es la única entrada a la búsqueda en internet. La pestaña Perfil pide identificadores técnicos de apps y variables.

Conservar una sola acción principal en el estado vacío. Enlazar Pegar JSON desde Importar y renombrar el selector de imágenes a «Buscar iconos». Añadir un ejemplo de identificador en Perfil. Conservar la búsqueda en internet como opción explícita y no leer apps instaladas sin el consentimiento previsto en T25c.

### T20e · Media · Errores e historial comprensibles

Problemas indica correctamente cuándo el perfil es válido. Las rutas internas de controles comunes son difíciles de relacionar con la réplica. En Historial, una fecha como «16 Dec» mezcla idiomas y los identificadores de revisión no explican qué cambió.

Mostrar el control y el campo junto a la ruta técnica copiable. Usar fechas en español y distinguir la versión en disco de las versiones restaurables. Verificar una perilla común reemplazada en una página y dos versiones guardadas en el mismo minuto.
