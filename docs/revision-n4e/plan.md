# Plan de implementación del editor N4E

[Análisis](README.md) · [Pruebas](pruebas.md) · [Concepto](concepto.md)

## Tres propuestas

| N.º | Propuesta | Beneficio | Esfuerzo estimado |
|---|---|---|---|
| 1 | Réplica física interactiva con respuesta diferenciada | Reconocer qué se seleccionó, qué se accionó y cómo respondió el equipo. | Medio |
| 2 | Guardar y mostrar en el N4E | Evitar pérdidas de cambios y cerrar el recorrido con una confirmación verificable. | Medio |
| 3 | Vinculación visual entre zona y perilla | Entender la relación física y configurar los cuatro gestos desde un mismo lugar. | Bajo–medio |

## Orden de ejecución

Los números identifican las propuestas del concepto. Las etapas se ordenan por dependencia y riesgo.

1. **Proteger el borrador (P0).** En ProfileSession y EditorState capturar la versión enviada y cortar la agrupación de deshacer al guardar. Agregar una prueba con respuesta demorada en SessionAndLiveTests. Confirmar A debe dejar B pendiente y permitir deshacer hasta A. Verificar también error y conflicto.
2. **Confirmar qué se muestra (P1).** En EditorPage distinguir guardado, activación y conexión según la [propuesta 2](concepto.md#propuesta-2--guardar-y-mostrar-en-el-n4e). Bloquear activación de cambios pendientes y comprobar perfil y página con estado actualizado. Corregir los mensajes de selección física y aprobación en EditorPage y ActionSlot. Probar una página nueva y una acción importada pendiente.
3. **Corregir la actividad (P1).** En LiveState y EditorContext separar teclas mantenidas y pulsos temporales. Limpiar al cambiar de contexto o perder conexión. Preservar dirección y cantidad de pasos. Cubrir con pruebas automatizadas los casos de la [simulación](pruebas.md) y la reconexión sin eventos nuevos.
4. **Dar profundidad a la réplica (P2).** Implementar la propuesta 1 en DeckView y app.css. Empezar por una tecla y una perilla, comprobar interrupciones y extender a las demás piezas. Completar la lista de aceptación del concepto. Comparar cuadros perdidos y actividad en reposo antes y después en el mismo navegador.
5. **Vincular zona y perilla (P2).** Aplicar la propuesta 3 en la réplica y el inspector. Comprobar imagen común con toque local, toque heredado y toque explícito. Validar que la selección de una pieza preserve la identidad y el alcance de la otra.

## Cierre

Registrar los resultados de compilación y tests por etapa. Antes de publicar, verificar en navegador foco, contraste, teclado, zoom al 200 %, ancho de 600 px o menos y movimiento reducido. Reservar la validación física para una prueba manual coordinada con el N4E, incluido el deslizamiento de la franja.
