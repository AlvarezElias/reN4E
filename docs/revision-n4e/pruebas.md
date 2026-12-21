# Pruebas de la revisión del N4E

[Análisis](README.md) · [Concepto](concepto.md) · [Plan](plan.md)

## Alcance de la verificación inicial

La tabla corresponde al diagnóstico original. Las verificaciones por etapa figuran al final.

| Verificación | Resultado |
|---|---|
| Código actual y cambios sin commit | Revisados |
| Correspondencia con el protocolo N4E | Revisada |
| Guardado concurrente con perfil ficticio | Problema reproducido en memoria |
| Pulsaciones, giros y zonas simuladas | Problema de perilla reproducido |
| Cambio de página y desconexión simulados | Persistencia de actividad reproducida |
| Navegador, contraste y zoom reales | Pendiente |
| Rendimiento y cuadros perdidos | Pendiente |
| Equipo físico | Pendiente |
| Compilación y suite completa de tests | No ejecutadas |

Las simulaciones utilizaron los binarios locales existentes y datos ficticios en memoria. No constituyen una compilación nueva de todos los cambios pendientes. La revisión visual se basa en Razor y CSS, por lo que las conclusiones sobre apariencia y legibilidad necesitan comprobación en navegador.

## Repetir la simulación

Desde la raíz, con el SDK .NET 11 y los binarios Debug de ReN4.Web disponibles, ejecutá el [script de diagnóstico](simulacion.fsx). Para regenerar los binarios, seguí las instrucciones de [compilación](../../CLAUDE.md). Anotá la revisión y los cambios locales usados en cada corrida.

```sh
REN4_HOME="$(mktemp -d)" dotnet fsi docs/revision-n4e/simulacion.fsx
```

El script imprime observaciones. Un código de salida cero indica que terminó la simulación. Compará los valores con los criterios de la tabla para determinar si persiste cada problema.

| Caso | Secuencia | Resultado esperado tras la corrección |
|---|---|---|
| Actividad | Presionar perilla 1, girar la 2, tocar zona 1 y pulsar y soltar tecla 1. Expirar al segundo. | Cuatro valores falsos en ese orden. |
| Edición concurrente | Capturar A, editar B y confirmar la revisión de A. | `sent=A saved=A current=B dirty=true`. Deshacer debe permitir volver a A. |
| Página | Mantener una tecla en A y pasar a B. | La tecla queda apagada en B. |
| USB y WebSocket | Desconectar primero el equipo y después el canal de eventos. | Sin actividad ni confirmación de pantalla activa en ambos casos. |

El script comprueba el estado y el primer paso de deshacer. La prueba automatizada de T32a también verifica el cuerpo de la petición HTTP y la pila de rehacer.

## Salida original

Repetición del 19 de diciembre de 2026 sobre los binarios Debug locales existentes.

```text
lit 1s [true; false; false; false]
sent=A saved=B current=B dirty=false
page b lit=true
usb off lit=true showing=true
ws off lit=false showing=true
```

La perilla 1 sigue iluminada al segundo. La confirmación de A marca B como guardada. La tecla persiste al cambiar de página y al desconectar USB. Al perder el WebSocket se apaga, pero la consulta de perfil activo sigue devolviendo verdadero.

## Verificación de T32a

El 20 de diciembre de 2026 se reprodujo el fallo en `411a257` con los cambios locales del editor. Con la corrección `39957db`, la misma secuencia de ediciones dio este resultado.

```text
sent=A saved=A current=B dirty=true
undo current=A dirty=false
```

En [SessionAndLiveTests.cs](../../tests/ReN4.Web.Tests/SessionAndLiveTests.cs), el servidor simulado recibe A y permite editar B antes de responder. La prueba cubre éxito, conflicto, error del servidor y rechazo de validación. En los cuatro casos, rehacer recupera B pendiente. Los errores de validación de A no se aplican a B.

La compilación de `ec254fc` con los cambios locales terminó sin advertencias ni errores. Pasaron 2.139 pruebas y se omitieron 12 manuales. Durante la revisión aislada, una prueba de concurrencia del motor agotó el tiempo una vez y pasó en las repeticiones. La simulación todavía reproduce los fallos de actividad y desconexión. Esta etapa no incluyó navegador ni equipo físico.

## Verificación de la etapa 2

Sobre `462c392` con cambios locales, la compilación terminó sin advertencias ni errores. Pasaron 2.143 pruebas y se omitieron 12 manuales.

En [SessionAndLiveTests.cs](../../tests/ReN4.Web.Tests/SessionAndLiveTests.cs) se agregaron tres pruebas con un servidor simulado.

- Cambiar de pestaña y solicitar la otra página conserva la indicación anterior hasta recibir el estado actualizado del motor.
- Crear una página bloquea la activación hasta guardar y recibir del motor la misma revisión. La solicitud incluye el identificador de la página nueva.
- Perder la señal, reconectar sin eventos o recibir un estado de equipo desconectado impide mostrar la confirmación anterior.

[ApproveOnSaveTests.cs](../../tests/ReN4.Host.Tests/ApproveOnSaveTests.cs) confirma que guardar otro cambio deja pendiente una acción importada sin modificar.

La confirmación corresponde al estado comunicado por el motor. Quedan pendientes la revisión visual en navegador y la comparación con la pantalla física del N4E.

## Verificación de la etapa 3

Sobre `462c392` con los cambios locales, la compilación terminó sin advertencias ni errores. Pasaron 2.149 pruebas y se omitieron 12 manuales.

La [simulación](simulacion.fsx) encendió los cuatro indicadores de presión de perilla, giro, toque y tecla liberada. Al segundo, los cuatro estaban apagados. Antes de cada desconexión se volvió a presionar una tecla para comprobar la limpieza de forma independiente.

```text
lit before [true; true; true; true]
lit 1s [false; false; false; false]
page b lit=false
usb off lit=false showing=false
ws off lit=false showing=false
```

Las [pruebas con reloj simulado](../../tests/ReN4.Web.Tests/SessionAndLiveTests.cs) también verifican los pasos netos por perilla, el vencimiento de la ráfaga, la liberación tardía de una tecla, los cambios de usuario y perfil, y la reconexión sin estado nuevo. Queda comprobar en navegador el borde interior junto a la selección y medir la duración visible del pulso con el N4E.

## Verificación de la etapa 4

Sobre `462c392` con cambios locales, la compilación terminó sin errores ni advertencias. Pasaron 2.159 pruebas y se omitieron 12 manuales.

- [Editor](../../tests/ReN4.Web.Tests/SessionAndLiveTests.cs). Con respuestas demoradas a propósito, elegir B durante la descarga o la subida de A aplica solo B. Cerrar, deshacer, recargar y cambiar de página descartan la respuesta pendiente. Un fallo permite reintentar. Si la subida ya llegó al servidor, puede quedar un archivo sin asignar.
- [GIPHY](../../tests/ReN4.Host.Tests/GiphyTests.cs). El servicio simulado pierde la autorización mientras descarga. La respuesta se descarta y el registro solo contiene duraciones y tamaño.
- [Motor](../../tests/ReN4.Engine.Tests/GifTests.cs). Una tecla y una zona con imagen local producen una medición por superficie. Una referencia en línea genera la medición al terminar la preparación. Las pruebas usan imágenes sintéticas y un panel simulado.
- [Transporte](../../tests/ReN4.Device.Tests/CapturedSessionTests.cs). Dos imágenes para el mismo destino entran en un lote. La primera queda descartada y la última completa la escritura con un único cierre de lote en el transporte simulado.

### Medición en el N4E

No se hizo la medición instrumentada: el 21 de diciembre el usuario estimó unos 3 segundos en el equipo y lo dio por bueno. Si la demora vuelve, en una sesión coordinada hay que iniciar la compilación actual con `REN4_TRACE_GIF=1 ren4 run`. El diagnóstico queda desactivado por defecto. Consultar las entradas `gif` de `logs/ren4.log` en la carpeta de datos.

1. Grabar juntos el navegador y el panel. Probar un GIF por vez para asociar cada consulta de red con su superficie. Comparar la referencia en línea y la copia local del mismo GIF. Separar la primera carga de las repeticiones con caché.
2. Registrar la selección, la miniatura, el primer cuadro en la réplica, el guardado y, cuando corresponda, la activación. Probar una tecla de 112 × 112 y una zona de 176 × 112 con imagen propia y heredada.
3. Anotar el primer cuadro visible y el inicio del movimiento por separado. Registrar el número de pasadas, mediana, máximo, descartes y errores por escenario.

| Campo | Intervalo |
|---|---|
| `metadata_ms`, `download_ms` | Consulta de metadatos y descarga desde GIPHY. |
| `prepare_ms` | Desde el inicio de la carga en el motor hasta preparar la animación completa. Incluye la red cuando se usa una referencia remota. |
| `decode_ms`, `compose_ms` | Partes de la preparación. Lectura y muestreo de cuadros, y composición con codificación JPEG, respectivamente. |
| `repaint_ms` | Desde el final de la preparación hasta armar el primer envío. Incluye la espera de repintado y el trabajo restante del lote. |
| `queue_ms`, `write_flush_ms` | Espera en la cola USB y tiempo desde el primer paquete de la imagen hasta enviar el cierre del lote. Puede incluir otras imágenes. |
| `total_ms` | Desde el inicio de carga en el motor hasta el cierre del lote. Con `cache=hit` empieza al repintar la página. |

Los intervalos se superponen. El total excluye la espera previa del editor y el tiempo del panel para mostrar los píxeles. Una entrada `status=dropped` indica que el primer cuadro se reemplazó o se interrumpió antes de completar el envío. El diagnóstico se aplica a animaciones de varios cuadros. No registra los cuadros periódicos posteriores.
