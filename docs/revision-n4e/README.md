# Análisis de UX y movimiento del editor N4E

Revisión del 19 de diciembre de 2026 sobre `11e9e10` con cambios locales en el editor y los agentes. Este informe describe esa copia de trabajo. Algunos controles y mensajes pueden diferir de los del commit base.

[Pruebas y resultados](pruebas.md) · [Concepto de interacción](concepto.md) · [Plan de implementación](plan.md)

**Actualización del 20 de diciembre de 2026.** T32a corrigió el P0 de guardado. El diagnóstico original se conserva abajo para comparar con la [verificación de T32a](pruebas.md#verificación-de-t32a).

**Actualización del 21 de diciembre.** El usuario probó los GIF en el N4E: tardan unos 3 segundos en el equipo y 4 en la app, a ojo. La demora reportada antes queda cerrada sin medición instrumentada. Siguen las etapas 5 a 7.

**Etapa 4 · GIF.** El selector muestra la miniatura mientras descarga y permite cambiar de elección, cancelar o reintentar. El registro opcional distingue la preparación, la cola y la escritura USB. La [medición instrumentada](pruebas.md#medición-en-el-n4e) queda disponible si la demora vuelve.

**Etapa 3 · Actividad física.** La presión de una perilla se apaga sola. La réplica muestra la dirección y los pasos netos de cada giro. Los indicadores se limpian al cambiar de usuario, perfil o página activa y al perder conexión. La [simulación de la etapa 3](pruebas.md#verificación-de-la-etapa-3) confirma la corrección en memoria.

**Etapa 2 · Activación y página visible.** El editor espera que el motor confirme la revisión guardada antes de ofrecer la activación. La barra identifica la página activa y permite mostrar otra. También se corrigieron los avisos sobre pulsaciones físicas y aprobación al guardar. Ver la [verificación de la etapa 2](pruebas.md#verificación-de-la-etapa-2).

**Ampliación del 20 de diciembre con ren4-ux y ren4-dev.** Incorporamos al [plan de implementación](plan.md#imagen-en-la-réplica-y-en-el-n4e) la vista previa de GIF, la medición de la demora física y una biblioteca propia de iconos. La selección nueva de GIPHY ya guarda un archivo local. Quedan pendientes la medición física y la biblioteca. El recorrido original se conserva como referencia.

La réplica puede servir para configurar el equipo y comprobar su respuesta. Los hallazgos y el recorrido que siguen describen el diagnóstico inicial.

## 1. Hallazgos priorizados

| Prioridad | Hallazgo | Impacto | Esfuerzo |
|---|---|---|---|
| P0 | Una edición realizada durante el guardado puede quedar marcada como guardada sin haberse enviado. | Crítico | Medio |
| P1 | Activar permite mostrar una versión anterior y no distingue correctamente la página activa. | Alto | Bajo–medio |
| P1 | Presionar una perilla puede dejarla iluminada indefinidamente. | Alto | Bajo |
| P1 | El editor invita a seleccionar controles desde el equipo físico, pero presionarlos puede ejecutar acciones reales. | Alto | Bajo |
| P1 | El mensaje de aprobación de acciones sensibles contradice el comportamiento del guardado. | Alto | Bajo |
| P1 | El GIF elegido en GIPHY desaparece de la vista previa. Se reporta demora en el N4E. | Alto | Medio |
| P2 | La búsqueda descarta colecciones con colores propios y dificulta encontrar un estilo coherente. | Alto | Medio–alto |
| P2 | La selección y la actividad física compiten por el mismo indicador visual. | Medio | Bajo |
| P2 | La relación entre cada zona y su perilla todavía depende demasiado de leer explicaciones. | Medio | Medio |
| P2 | El editor pierde información disponible sobre la dirección y cantidad de pasos del giro. | Medio | Medio |

### P0 · Guardado que puede perder cambios

Pude reproducir el problema con un perfil ficticio en memoria y las clases compiladas del editor.

1. Edito el perfil y queda en la versión A.
2. Inicio el guardado de A.
3. Antes de recibir la respuesta, hago otra edición y queda B.
4. Llega la confirmación de A.
5. El editor considera que B está guardada.

Resultado obtenido:

```text
sent=A saved=B current=B dirty=false
```

Esto puede desactivar el guardado, eliminar el aviso al salir y permitir que **Probar** ejecute una versión diferente de la visible.

La causa está en [ProfileSession.cs y 213](../../src/ReN4.Web/Editing/ProfileSession.cs) y [EditorState.cs](../../src/ReN4.Web/Editing/EditorState.cs). Al recibir la respuesta se marca como guardada la versión actual del editor.

### P1 · Guardar, activar y comprobar son operaciones distintas

La barra superior mejoró mucho con el botón de guardado persistente. Todavía hay situaciones ambiguas.

- **Activar en el equipo** permanece disponible con cambios pendientes o durante el guardado.
- Si el perfil está activo en la página 1 y edito la página 2, el botón desaparece porque solo se compara el identificador del perfil.
- Una pérdida de conexión puede conservar la indicación de perfil activo.
- Una página recién creada puede fallar al activarse porque el motor todavía desconoce esa página.

Evidencia en [EditorPage.razor](../../src/ReN4.Web/Pages/EditorPage.razor), [LiveState.cs](../../src/ReN4.Web/Live/LiveState.cs) y [DeckEngine.Commands.cs](../../src/ReN4.Engine/DeckEngine.Commands.cs).

### P1 · Una perilla puede quedar pulsada para siempre

El protocolo del N4E confirma que las perillas emiten una pulsación sin evento de liberación. El editor registra esa pulsación como mantenida.

Simulé cuatro interacciones y dejé transcurrir un segundo antes de expirar los indicadores.

| Interacción | Resultado esperado | Resultado obtenido |
|---|---|---|
| Presionar perilla 1 | Apagada | **Sigue encendida** |
| Girar perilla 2 | Apagada | Apagada |
| Tocar zona 1 | Apagada | Apagada |
| Presionar y soltar tecla 1 | Apagada | Apagada |

También comprobé que una tecla mantenida puede conservar su iluminación al cambiar de página o desconectar el USB. Al perder el WebSocket se limpia la iluminación, aunque permanece el estado anterior del perfil activo.

Evidencia en [InputRouter.cs](../../src/ReN4.Engine/Input/InputRouter.cs), [LiveState.cs](../../src/ReN4.Web/Live/LiveState.cs) y [protocolo-n4e.md](../../docs/protocolo-n4e.md).

### P1 · Dos mensajes generan expectativas incorrectas

El panel inicial dice «Elegí un control en la vista previa o presionalo en el equipo». La entrada física actualmente ilumina el control y puede ejecutar su acción asignada. No abre su editor.

Reemplazaría ese texto por:

> Elegí un control en la réplica para editarlo. Cuando uses el N4E, vas a ver acá qué control accionaste.

Además, las acciones sensibles nuevas muestran «Guarda el perfil para poder aprobarla», aunque el guardado normal solicita la aprobación automática de las acciones editadas elegibles.

Conviene anticipar ese efecto antes de guardar y distinguirlo de las acciones importadas que permanecen pendientes.

Evidencia en [EditorPage.razor](../../src/ReN4.Web/Pages/EditorPage.razor), [ActionSlot.razor](../../src/ReN4.Web/Components/ActionSlot.razor) y [ProfileSession.cs](../../src/ReN4.Web/Editing/ProfileSession.cs).

## 2. Recorrido de configuración

Tomé como escenario una persona que acaba de enchufar el N4E y quiere configurar una tecla para reuniones y una perilla de volumen con silencio al presionarla.

| Paso | Recorrido actual | Evaluación |
|---|---|---|
| 1 | Perfiles → Nuevo perfil → nombre | Directo. |
| 2 | Elegir una tecla vacía con `+` | Buen descubrimiento visual. |
| 3 | Configurar acciones → buscar acción → elegir resultado | La búsqueda incorporada mejora considerablemente el recorrido. |
| 4 | Texto e imagen → escribir título → subir imagen o buscar icono | Bien resuelto. Hay alternativas locales y en línea. |
| 5 | Elegir perilla → configurar giro izquierdo, derecho y presión | Los tres gestos están diferenciados, pero cuesta verlos juntos en la réplica. |
| 6 | Elegir zona superior → configurar toque o dejarlo heredado | La herencia funcional y el alcance compartido requieren atención. |
| 7 | Guardar perfil | Visible permanentemente, con el riesgo de concurrencia mencionado. |
| 8 | Activar en el equipo | Falta identificar claramente la versión y página que se mostrarán. |
| 9 | Usar el equipo y comprobar el resultado | La iluminación aporta información parcial y puede quedar desactualizada. |

### Lo que conservaría de los cambios locales

- El `+` de las teclas vacías.
- La barra persistente de guardado.
- Los accesos directos a acciones, texto, imagen y estilo.
- La búsqueda de acciones dentro de cada gesto disponible.
- La carga local y la búsqueda de iconos desde el mismo panel.
- Los símbolos automáticos de volumen, brillo y navegación compartidos entre la vista previa y el motor.
- La edición directa de la pantalla táctil y el acceso a su perilla asociada.

## 3. Imágenes y animaciones

### P1 · El GIF elegido debe verse en la tecla antes de guardar

**Diagnóstico inicial.** La miniatura de los resultados y la vista previa de la tecla siguen caminos distintos. Al elegir un GIF, [IconEditor](../../src/ReN4.Web/Components/IconEditor.razor) guarda `GiphyId`, quita `File` y muestra «GIPHY». [DeckView](../../src/ReN4.Web/Components/DeckView.razor) solo obtiene la imagen desde `File`. Eso explica por qué la tecla queda sin imagen incluso cuando funciona la búsqueda.

**Cambio aplicado.** La selección ahora descarga el GIF y lo asocia como imagen local. Las referencias anteriores se pueden convertir desde el inspector. Falta verificar el resultado en el N4E.

El usuario estima que el GIF tarda **entre 15 segundos y un minuto** en aparecer en el N4E. Falta medir desde qué momento y cuánto tarda cada etapa. El [servicio de GIPHY](../../src/ReN4.Host/Api/GiphyEndpoints.cs) ya descarga el GIF para reproducirlo en memoria. Consulta primero los metadatos y luego el archivo, con un límite de 12 segundos por solicitud. [ArtBuilder](../../src/ReN4.Engine/Painting/ArtBuilder.cs) solicita el repintado al completar la preparación. Estos datos por sí solos no explican la demora.

### P2 · Elegir un estilo para toda la botonera

[OnlineIconCatalog](../../src/ReN4.Host/OnlineIcons/OnlineIconCatalog.cs) exige `Palette == false`. Esto excluye las colecciones multicolor antes de mostrar resultados. El selector de color permite teñir los símbolos admitidos. Para armar una página con un estilo común proponemos abrir **Imagen** con packs locales a color, buscar por función y explorar variantes del mismo pack.

La búsqueda parte de una intención como «música». **Iconos** permite aplicar un resultado en un clic. **Packs** encuentra colecciones por su contenido, permite ver el resto de los iconos y descargar el pack entero. **Mis packs** reúne las descargas para reutilizarlas sin conexión. Importar archivos sigue disponible como alternativa secundaria.

El [plan de imagen](plan.md#imagen-en-la-réplica-y-en-el-n4e) detalla las alternativas animadas, los enlaces de compra y qué se puede conservar sin conexión.
