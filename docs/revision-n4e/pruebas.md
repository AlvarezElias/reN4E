# Pruebas de la revisión del N4E

[Análisis](README.md) · [Concepto](concepto.md) · [Plan](plan.md)

## Alcance de la verificación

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
