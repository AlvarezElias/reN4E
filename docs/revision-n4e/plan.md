# Plan de implementación del editor N4E

[Análisis](README.md) · [Pruebas](pruebas.md) · [Concepto](concepto.md)

## Propuestas

| N.º | Propuesta | Beneficio | Esfuerzo estimado |
|---|---|---|---|
| 1 | Réplica física interactiva con respuesta diferenciada | Reconocer qué se seleccionó, qué se accionó y cómo respondió el equipo. | Medio |
| 2 | Guardar y mostrar en el N4E | Evitar pérdidas de cambios y cerrar el recorrido con una confirmación verificable. | Medio |
| 3 | Vinculación visual entre zona y perilla | Entender la relación física y configurar los cuatro gestos desde un mismo lugar. | Bajo–medio |
| 4 | GIF visible desde la selección y medición del primer cuadro físico | Comprobar la elección antes de guardar y localizar la espera. | Medio |
| 5 | Biblioteca local y exploración de packs | Encontrar iconos a color y animados que combinen entre sí. | Medio–alto |

## Orden de ejecución

Las propuestas 1 a 3 se desarrollan en el concepto. Las propuestas 4 y 5 se detallan abajo. Las etapas se ordenan por dependencia y riesgo.

1. **Proteger el borrador (P0).** [Verificado en T32a](pruebas.md#verificación-de-t32a). En ProfileSession y EditorState capturar la versión enviada y cortar la agrupación de deshacer al guardar. Agregar una prueba con respuesta demorada en SessionAndLiveTests. Confirmar A debe dejar B pendiente y permitir deshacer hasta A. Verificar también error y conflicto.
2. **Confirmar qué se muestra (P1).** [Implementado con pruebas automatizadas](pruebas.md#verificación-de-la-etapa-2). En EditorPage distinguir guardado, activación y conexión según la [propuesta 2](concepto.md#propuesta-2--guardar-y-mostrar-en-el-n4e). Bloquear activación de cambios pendientes y comprobar perfil y página con estado actualizado. Corregir los mensajes de selección física y aprobación en EditorPage y ActionSlot. Probar una página nueva y una acción importada pendiente.
3. **Corregir la actividad (P1).** [Implementado y simulado](pruebas.md#verificación-de-la-etapa-3). En LiveState y EditorContext separar teclas mantenidas y pulsos temporales. Limpiar al cambiar de contexto o perder conexión. Preservar dirección y cantidad de pasos. Cubrir con pruebas automatizadas los casos de la [simulación](pruebas.md) y la reconexión sin eventos nuevos.
4. **Recuperar la vista previa y medir la demora (P1).** Selector y diagnóstico implementados. Cerrada con la prueba del usuario del 21 de diciembre (unos 3 s en el equipo).
5. **Abrir la biblioteca local (P2).** Entregar primero los packs y la búsqueda de la propuesta 5. Ampliar después las fuentes y animaciones.
6. **Dar profundidad a la réplica (P2).** Implementar la propuesta 1 en DeckView y app.css. Empezar por una tecla y una perilla, comprobar interrupciones y extender a las demás piezas. Completar la lista de aceptación del concepto. Comparar cuadros perdidos y actividad en reposo antes y después en el mismo navegador.
7. **Vincular zona y perilla (P2).** Aplicar la propuesta 3 en la réplica y el inspector. Comprobar imagen común con toque local, toque heredado y toque explícito. Validar que la selección de una pieza preserve la identidad y el alcance de la otra.

## Imagen en la réplica y en el N4E

### 4 · Vista previa de GIPHY y demora física

**Persistencia implementada.** Al elegir un resultado, descargar el GIF una vez, subirlo como recurso local y asignar `icon.file` al borrador. La réplica y el inspector usan ese archivo antes de guardar. Guardar el perfil conserva la asignación para el motor sin depender de la red. Para referencias anteriores se ofrece **Guardar GIF en el perfil** por control. Mantener el original si falla la descarga o la subida. La [guía de integración de GIPHY](https://developers.giphy.com/docs/api/) prohíbe almacenar copias. Esta decisión de uso local contradice la guía y supone un riesgo para el acceso a la API. Revisar antes de distribuir o compartir perfiles.

**Selector implementado.** La miniatura elegida acompaña los estados de descarga y copia local. Cambiar la selección o cerrar cancela la operación. Un fallo permite reintentar. La réplica conserva la imagen anterior hasta que termina la copia. El guardado del perfil y la activación siguen siendo pasos separados.

**Medir antes de optimizar.** Comparar el mismo GIF como referencia anterior y como copia local. Cronometrar la descarga inicial por separado de las siguientes activaciones. Distinguir perfil activo de página que requiere activación. Registrar cantidad de pasadas, mediana, máximo y errores antes y después, sin claves ni URL privadas.

| Intervalo | Qué comprobar |
|---|---|
| Selección → primer cuadro web | Tiempo de respuesta del selector y dibujo de la tecla, antes de guardar. |
| Guardar o activar → inicio de carga en el motor | Separar la espera del usuario entre clics del trabajo de la aplicación. |
| Carga → primer cuadro enviado | Cronometrar metadatos, descarga, decodificación, composición, cola de repintado y escritura USB por separado. |
| Envío → primer cuadro visible | Verificar en el N4E con una grabación coordinada. Registrar por separado cuándo empieza a moverse. |

Según los resultados, comparar una variante más pequeña que conserve el detalle y preparar el primer cuadro antes del resto de la animación. Verificar que mejore la demora medida sin perder nitidez ni respuesta al pulsar otras teclas.

**Aceptación.** Con red simulada lenta, elegir A y luego B, deshacer, recargar el perfil y probar desconexión, reintento y revocación. La imagen debe corresponder siempre al borrador vigente. Comprobar tecla de 112×112 y zona de 176×112 con imagen propia y heredada. Dejar la comprobación física abierta hasta medir en el N4E.

### 5 · Biblioteca propia, estilos y animaciones

**Recorrido principal.** Alguien con su primera botonera abre **Imagen**, escribe «música» una vez y puede cambiar de pestaña sin perder la consulta, los filtros ni el control que está editando. No hace falta tener archivos ni conocer el nombre de un pack.

| Pestaña | Qué muestra «música» | Qué se puede hacer |
|---|---|---|
| **Iconos** | Notas, auriculares, reproductores y ecualizadores de distintas fuentes, con el estilo y el origen visibles. | Un clic aplica el icono al borrador y conserva una copia local agrupada por pack. Deshacer recupera la imagen anterior. |
| **Packs** | Una tarjeta por pack que **contenga** una coincidencia, aunque se llame «Estudio neón». Mostrar el icono musical encontrado, nombre del pack, autor, cantidad de iconos y disponibilidad. | Al pasar el puntero, enfocar o tocar «Vista previa», mostrar también otros iconos del pack, por ejemplo cámara, micrófono y brillo. Ofrecer «Descargar pack completo», «Abrir» si está instalado o «Ver pack de pago ↗». |
| **Mis packs** | Buscar dentro de todas las descargas del usuario, incluso sin red. Distinguir «Solo guardados» de «Pack completo». | Reutilizar un icono, explorar la colección o completar una descarga parcial. Dejar «Importar» como opción secundaria. |

**Fuentes y búsqueda.** Consultar el índice local y, al habilitar internet, combinar Iconify con catálogos de autores y packs publicados por reN4. Buscar por función, etiquetas, sinónimos, estilo, autor y nombre de colección. Normalizar «música», «musica» y «music». Deduplicar por fuente, pack e icono, priorizar los ya disponibles y conservar resultados útiles si falla un proveedor. Mantener GIPHY separado.

**Descarga completa.** Mostrar tamaño y licencia antes de descargar, progreso, cancelación y reintento. Instalar por usuario solo tras validar los archivos. Preservar lo ya guardado si se interrumpe. Descargar un pack deja intacta la tecla. Si el proveedor solo permite descargas individuales, mostrar «Ver colección» y explicar esa limitación.

**Etapas de implementación**

1. **Abrir Imagen sin depender de internet.** Reutilizar Mis packs y el importador de T24. Incluir una selección inicial para audio, reuniones, brillo, navegación y reproducción. Probar tres estilos reconocibles a tamaño real, por ejemplo plano multicolor, degradado y pixel art. Evaluar [Fluent Emoji](https://github.com/microsoft/fluentui-emoji) y [Noto Emoji](https://github.com/googlefonts/noto-emoji) como fuentes complementarias. Registrar autor, origen, licencia, atribución y permisos de modificación y redistribución por recurso antes de incluirlo.
2. **Buscar por función o por estilo.** Indexar nombres y sinónimos en español e inglés. Agrupar variantes repetidas, mostrar muestras de cada pack y ofrecer «Más de este pack». Filtrar por estilo, color, animación y disponibilidad local. Mantener la búsqueda web como acción explícita y GIPHY en su propia grilla.
3. **Ampliar Iconify.** Admitir progresivamente colecciones con paleta propia. Probar que la conversión de SVG conserve colores y transparencias en miniatura, perfil y panel. Mantener filtros de licencia, validaciones y límites de recursos. Ofrecer el tinte solo para símbolos compatibles.
4. **Dar movimiento opcional.** Reutilizar los WebP animados de T28b. Para iconos estáticos que permitan derivados, ofrecer una variante local con pulso o giro y conservar el original. Mostrar la animación al enfocar o pasar el puntero, con reproducción manual si se solicita movimiento reducido. Comprobar el resultado en la réplica y el equipo.
5. **Explorar packs de pago.** Mostrar autor, formatos compatibles y «Ver pack de pago ↗» con enlace a la tienda del creador. Usar únicamente muestras autorizadas. La compra ocurre fuera de reN4 y deja intacto el borrador. Al volver, permitir importar el archivo adquirido compatible, por ejemplo `.sdIconPack`, e indicar cualquier incompatibilidad antes de aplicarlo.

**Aceptación.** Con un usuario sin importaciones, buscar «música», aplicar una nota en un clic y encontrarla en Mis packs. Volver a Packs, previsualizar con teclado y descargar una colección cuyo nombre no incluya «música». Reiniciar sin red y aplicar otro icono del pack sin repetir la descarga. Simular una transferencia interrumpida y un proveedor caído.

Buscar «micrófono», «silencio» y «volumen» sin conexión. Para cada término, encontrar al menos dos estilos a color entre los primeros ocho resultados y una opción animada o animable. Completar una página con una sola familia, guardar, reiniciar sin red y verificar colores, recorte y movimiento. Probar también que abrir una tienda y volver sin comprar conserve la selección.

## Cierre

Registrar los resultados de compilación y tests por etapa. Antes de publicar, verificar en navegador foco, contraste, teclado, zoom al 200 %, ancho de 600 px o menos y movimiento reducido. Reservar la validación física para una prueba manual coordinada con el N4E, incluido el deslizamiento de la franja.
