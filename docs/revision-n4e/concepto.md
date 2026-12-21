# Concepto de interacción del N4E

[Análisis](README.md) · [Pruebas](pruebas.md) · [Plan](plan.md)

## Propuesta 1 · Réplica física interactiva

Ficha para `ren4-dev`. Los valores de movimiento son propuestas para validar en navegador.

La interacción distintiva de reN4 podría ser una réplica que se sienta como un pequeño dispositivo de escritorio. Cada pieza responde según su construcción y según los eventos que realmente admite el hardware.

### Correspondencia física

```text
┌──────────────────────────────────────────────┐
│  [ 1 ]   [ 2 ]   [ 3 ]   [ 4 ]   [ 5 ]    │
│  [ 6 ]   [ 7 ]   [ 8 ]   [ 9 ]   [10 ]    │
│                                              │
│  [ Zona 1 ] [ Zona 2 ] [ Zona 3 ] [ Zona 4 ]│
│       ↕          ↕          ↕          ↕     │
│      ( 1 )      ( 2 )      ( 3 )      ( 4 ) │
└──────────────────────────────────────────────┘
```

Conservaría la distribución frontal y las proporciones actuales, con profundidad visual aplicada a las piezas internas.

| Elemento | Respuesta local | Respuesta física |
|---|---|---|
| Tecla | Hundimiento y selección | Hundimiento mientras esté presionada, retorno al soltar. |
| Zona | Selección y marca de contacto | Pulso único al recibir el toque. |
| Perilla | Presión breve y selección | Presión breve o giro incremental según el evento recibido. |
| Franja | Acceso a configuración | Indicador direccional únicamente cuando exista el evento. |

La interacción local debe seguir siendo segura. Tocar la réplica selecciona y edita. Ejecutar una acción requiere una intención explícita.

### Estados independientes

Separaría seis estados que hoy se superponen parcialmente.

| Estado | Señal visual | Finalización |
|---|---|---|
| Reposo | Bisel, superficie y sombra de contacto | Inicio de interacción. |
| Presión local | Desplazamiento de la superficie interior | Soltar, cancelar o iniciar arrastre. |
| Selección | Contorno exterior persistente y nombre en el inspector | Elegir otro control o cerrar. |
| Actividad física | Marca interior de actividad y gesto correspondiente | Liberación o vencimiento del pulso. |
| Destino de arrastre | Contorno discontinuo y destino destacado | Soltar o cancelar. |
| Pendiente de aprobación | Insignia independiente con nombre accesible | Confirmación de aprobación o cambio de acción. |

El foco de teclado debe quedar visible en todos esos estados.

Actualmente `.selected` y `.lit` modifican propiedades coincidentes. Según el orden de las reglas, una señal puede ocultar la otra. Véase [app.css](../../src/ReN4.Web/wwwroot/css/app.css).

### Movimiento y tiempos

| Interacción | Movimiento | Duración |
|---|---|---:|
| Presionar tecla | Cara interior baja 2 px y se acorta la sombra | 70 ms |
| Soltar tecla | Regresa desde la posición visible | 130 ms |
| Tocar zona | Aparece una marca interior de contacto | 80 ms |
| Finalizar toque | Desaparece la marca suavemente | 160 ms |
| Presionar perilla | Tapa baja 1,5 px con reducción sutil de sombra | 80 ms |
| Retorno de perilla | Recupera la altura | 130 ms |
| Girar perilla | Estría radial gira 10° por paso recibido | 100 ms |
| Cambiar selección | Aparece el contorno y se asienta el inspector | 160 ms |

Curva recomendada para el retorno y asentamiento `cubic-bezier(.2,0,0,1)`.

El botón HTML permanece inmóvil. Se transforma únicamente su cara interior. El número, el título, las insignias y el área interactiva mantienen su posición.

### Perillas incrementales

El motor ya envía `RotateLeft`, `RotateRight` y `Count`. Esa información se puede aprovechar sin modificar el protocolo.

[InputRouter.cs](../../src/ReN4.Engine/Input/InputRouter.cs) · [DeckRuntime.cs](../../src/ReN4.Core/Runtime/DeckRuntime.cs)

- Giro derecho de tres pasos → `+30°`.
- Giro izquierdo de dos pasos → `−20°`.
- Si llega otro evento durante el movimiento, actualizar el destino desde la posición visible.
- Mantener el ángulo acumulado para evitar saltos al cruzar 360°.
- Ante una ráfaga, consolidar los pasos sin reproducir una cola de animaciones.
- Mantener fijo el número central.

La estría representa el movimiento incremental. El volumen o el brillo absolutos solo deberían aparecer cuando exista un dato real del sistema.

### Tratamiento 3D

Empezaría con **CSS y SVG**.

- Perspectiva compartida y frontal.
- Teclas con bisel de aproximadamente 2 px y sombra corta.
- Perillas con cuerpo cilíndrico, anillo estriado y tapa independiente.
- Iluminación común desde arriba a la izquierda.
- Zonas táctiles planas, con acabado de pantalla.
- Chasis estable, sin movimiento de cámara durante la edición.

La profundidad ayuda a identificar qué se puede presionar, girar o tocar. WebGL agregaría complejidad de renderizado, accesibilidad y mantenimiento para una vista que funciona principalmente de frente. Lo reservaría para una futura exploración tridimensional del equipo si aparece una necesidad concreta de rotarlo.

### Interrupciones y reconexión

- Solo las teclas pueden permanecer en estado presionado.
- Una pulsación de perilla genera un pulso temporal, aunque nunca llegue `Up`.
- `pointercancel`, pérdida de captura e inicio de arrastre restauran la superficie local.
- Cambiar de perfil o página activa limpia la actividad anterior.
- Desconectar USB o WebSocket limpia los indicadores físicos.
- Reconectar requiere recibir un estado actualizado.
- Un render de Blazor por otro motivo conserva la selección y no reinicia el gesto.
- Ninguna transición depende de `animationend` para finalizar una operación funcional.

En la etapa 3 se mantuvo el pulso de 450 ms. El temporizador se programa para el próximo vencimiento y se detiene cuando ya no hay pulsos ni avisos pendientes. Queda medir la duración visible en navegador.

### Movimiento reducido y accesibilidad

Con `prefers-reduced-motion: reduce` aplicamos estos cambios.

- Sustituir hundimientos por cambios instantáneos de bisel.
- Sustituir giros por flechas estáticas `↶` y `↷`.
- Mantener indicaciones de actividad mediante forma y texto.
- Eliminar desplazamientos del inspector y efectos de perspectiva dinámica.
- Conservar la navegación con Tab, Enter y Espacio.
- Evitar anuncios repetitivos del lector de pantalla durante una ráfaga de giros.

A 600 px o menos, el CSS actual oculta los identificadores de las teclas y la insignia de zona común. Mantendría esa información disponible en el inspector y en el nombre accesible.

### Rendimiento

- Usar `transform` y `opacity` en las capas internas.
- Evitar cambios de geometría por cuadro.
- Mantener el estado funcional en Razor.
- Utilizar JavaScript únicamente si hace falta interpolar giros consecutivos.
- Evitar llamadas entre JavaScript y .NET por cuadro.
- Detener toda actividad continua en reposo o cuando la pestaña esté oculta.
- Liberar listeners y animaciones al desmontar el componente.

Objetivo de medición a 60 Hz con un presupuesto de 16,7 ms para el cuadro completo. Es un objetivo pendiente de medir en navegador.

### Archivos involucrados

| Archivo | Responsabilidad |
|---|---|
| [DeckView.razor](../../src/ReN4.Web/Components/DeckView.razor) | Capas visuales, gesto local, selección y arrastre. |
| [LiveState.cs](../../src/ReN4.Web/Live/LiveState.cs) | Pulsaciones, dirección, conteo y limpieza de actividad. |
| [EditorContext.cs](../../src/ReN4.Web/Services/EditorContext.cs) | Correspondencia entre actividad y página visible. |
| [app.css](../../src/ReN4.Web/wwwroot/css/app.css) | Volumen, movimiento, foco y alternativa estática. |
| [MainLayout.razor](../../src/ReN4.Web/Layout/MainLayout.razor) | Expiración de los indicadores. |
| [SessionAndLiveTests.cs](../../tests/ReN4.Web.Tests/SessionAndLiveTests.cs) | Regresiones de interacción física y conexión. |

### Criterios de aceptación

- [ ] Las diez teclas responden al presionar y liberar.
- [ ] Ninguna perilla queda hundida o encendida después de una pulsación.
- [ ] Las cuatro zonas responden con un único pulso.
- [ ] Un giro de tres pasos seguido por dos inversos representa un paso neto.
- [ ] La selección sigue visible durante la actividad física.
- [ ] Arrastrar una tecla no deja superficies hundidas ni provoca una selección accidental.
- [ ] Cambiar de página durante una interacción elimina la actividad anterior.
- [ ] Desconectar y reconectar no recupera pulsaciones antiguas.
- [ ] La réplica no ejecuta acciones del Mac al seleccionarla.
- [ ] La experiencia permanece operable con teclado, movimiento reducido, zoom al 200 % y pantalla angosta.
- [ ] No hay animaciones continuas de la réplica en reposo.

---

## Propuesta 2 · Guardar y mostrar en el N4E

Convertiría la barra superior en una indicación explícita del recorrido completo.

| Situación | Mensaje | Acción principal |
|---|---|---|
| Borrador modificado | Cambios sin guardar | Guardar perfil |
| Guardado en curso | Guardando… | Esperar respuesta |
| Guardado con nuevas ediciones | Hay cambios posteriores sin guardar | Guardar perfil |
| Perfil guardado e inactivo | Guardado | Activar en el equipo |
| Perfil activo en otra página | Activa la página 1 | Mostrar página 2 |
| Perfil y página confirmados | Página 2 activa en el N4E | Ver estado |
| Equipo desconectado | Guardado · N4E desconectado | Conservar edición |
| Sin comunicación | Sin señal de reN4 | Esperar reconexión |

La corrección central es conservar la identidad de la versión enviada y marcar exclusivamente esa versión como guardada. También hay que interrumpir la agrupación de deshacer al iniciar el guardado.

Ofrecería **Guardar y activar** como acción explícita cuando corresponda. Si falla el guardado, aparece un conflicto o se hacen nuevas ediciones durante la operación, la activación queda pendiente.

La confirmación visual de activación debe depender del estado recibido del motor y de la conexión del equipo. Un mensaje exitoso de la API por sí solo no demuestra que la pantalla física se haya actualizado.

## Propuesta 3 · Zona y perilla como conjunto visual

Seleccionar una zona debería destacar discretamente su perilla asociada. Seleccionar la perilla debería destacar la pantalla superior.

En el inspector mostraría un resumen de la pareja.

```text
Perilla 1 · Volumen
─────────────────────────────
Pantalla       Volumen  🔊
Girar ↶        Bajar volumen 5 %
Girar ↷        Subir volumen 5 %
Presionar      Silenciar
Tocar zona     Igual que presionar

Imagen         Compartida
Toque          Solo esta página
```

Cada fila abriría directamente su configuración.

Esto permitiría entender rápidamente qué se modifica al editar la imagen de una zona y qué sucede cuando su toque queda vacío.

En la implementación actual, [DeckView.razor](../../src/ReN4.Web/Components/DeckView.razor) combina el alcance compartido de la zona y de la perilla en una sola insignia. Conviene separar ambos conceptos, especialmente cuando la imagen es común y el toque es local.

También cambiaría la indicación de deslizamiento para aclarar que su funcionamiento físico todavía figura como pendiente de verificación en el protocolo.
