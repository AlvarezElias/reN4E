# T34 · Plan de rediseño del editor

24 de diciembre de 2026, segunda versión. **Aprobada: opción A.** Preparada con `ren4-ux` y `ren4-motion`.

**Primero, la maqueta:** [rediseno-maqueta.html](rediseno-maqueta.html). Se abre en el navegador y compara tres formas de configurar un control. Usa datos inventados y no guarda nada.

## Qué se busca

El editor funciona, pero cansa. Configurar un control a mano tiene que ser agradable: es la razón de ser de reN4 y lo que falla en la app original.

**Regla central: una cosa a la vez.** Si vas a cambiar la imagen, no ves las acciones. Si vas a cambiar la acción, no ves la imagen.

## Cómo se revisó

- Editor de `main` y `develop`, que hoy son iguales, con datos temporales y sin equipo, a 1350×900 y 600×900.
- La ventana de Safari del usuario, solo mirando, y su captura de una tecla vacía.
- La maqueta: las cinco tareas se completaron en las tres versiones con eventos simulados en Chromium.

Falta probar resultados reales de Iconify y GIPHY, VoiceOver, Safari, zoom al 200 %, pantalla táctil y el N4E. **Visto** significa reproducido; **código**, deducido al leerlo.

## Problemas

### Lo que dijo el usuario

| Problema | Qué se encontró |
|---|---|
| Editar una tecla parece WordPress: todo junto, cansa leerlo. | Visto. Una tecla que abre Spotify muestra 10 títulos y más de 40 campos y botones. El panel mide 1858 px y se ven 790. |
| Aunque esté agrupado, ve las acciones cuando solo quiere cambiar la imagen. | Visto en su captura: una tecla **vacía** ya muestra cinco campos para escribir, tres de ellos «Buscar una acción…». |
| «Texto e imagen» y debajo «Texto de la tecla», sin un límite claro. | Visto. Son dos títulos para un campo, que además no avisa cuándo el texto se achica o se corta. |
| Elegir una acción obliga a conocer los términos. | Visto. El buscador no encuentra «spotify», «subir volumen», «mute» ni «cmd shift m». |
| La réplica no cambia cuando cambia la página del N4E. | Código y Safari. El editor solo cambia de página con sus pestañas o las flechas. Con cambios sin guardar, además, deja de marcar qué página muestra el equipo (`EditorContext.IsActivePage`). |
| No se entiende a qué aplican los botones de mover. | Visto. Están en la otra punta de la pantalla, sin relación con la página elegida. |
| Los botones 3D y Plana están mal representados. | Visto. Son texto suelto debajo de la réplica. |
| En «Buscar GIF» no se entiende qué pestaña está elegida. | Visto. La elegida usa `disabled` y se ve apagada (`GifPicker.razor:7`). |
| Termina buscando los GIF de GIPHY en otro buscador. | Visto. El único campo a la vista es el de Iconify; GIPHY está detrás de un botón y de una segunda pestaña. |

### Lo que apareció en la revisión

| N.º | Problema | Evidencia |
|---|---|---|
| 1 | **Las páginas del perfil tienen el mismo fallo.** Ninguna se ve elegida, y «+ Nueva página» parece la activa por su borde azul. | Visto. `PageTabs.razor` no usa la clase `active`, la única con estilo; `app.css:505`. |
| 2 | **Escape deja de cerrar «Buscar GIF»** después de pulsar «GIPHY». | Visto. Al deshabilitarse el botón, el foco sale del diálogo. |
| 3 | **Buscar una acción exige las tildes.** «pagina» no encuentra nada; «página» da tres resultados. | Visto. `ActionSlot.razor:45`; causa probable, `InvariantGlobalization`, que también explicaría las fechas en inglés del historial. |
| 4 | **Las acciones quedan fuera de la vista.** El panel de una tecla mide 1858 px y se ven 790. | Visto. El orden de los botones de salto tampoco coincide con el del contenido. |
| 5 | **«Guardar perfil» parece disponible** cuando no hay nada que guardar. | Visto. `app.css:500`. |
| 6 | **Aprobaciones, Problemas e Historial quedan bajo el pliegue.** El aviso «2 por aprobar» no es un enlace. | Visto. `MainLayout.razor:26`. |
| 7 | **«Perfil guardado.» tapa controles durante 12 segundos** y repite lo que ya dice la barra. | Visto. Es T20a. |
| 8 | **En 3D, usar una tecla oculta que está elegida:** el ámbar reemplaza al azul. | Visto al simularlo. `deck3d.js:351`. |
| 9 | **Al cambiar una imagen, la tecla queda vacía un instante.** Cada subida cambia además la dirección de todas las imágenes del perfil. | Visto al simularlo; código en `EditorContext.cs:30`. |
| 10 | **A 600 px se edita sin ver la réplica** y sin forma rápida de volver a ella. El título del perfil se parte. | Visto. |
| 11 | **Las flechas en las páginas** cambian la elegida, pero el foco queda en la anterior. | Visto. |
| 12 | **Perfiles muestra seis botones casi iguales por tarjeta** y mezcla «Elegí» con «Elige». | Visto. |
| 13 | **«Volumen» en los dos giros de una perilla sube para los dos lados.** Hay que saber que se escribe −5. | Visto. |
| 14 | **Elegir una acción genera un error al instante**, antes de poder completarla. | Visto por `ren4-ux`. |
| 15 | **En 3D, al cambiar de página las teclas aparecen un momento sin icono** y las imágenes se vuelven a descargar. | Medido por `ren4-motion`. |
| 16 | **La réplica no siempre achica el texto igual que el equipo**, porque supone que todas las letras miden lo mismo. | Código: `KeyPreview.cs:30`. |

## Propuesta

### 1. Configurar un control

La maqueta compara tres formas:

| | Idea | A favor | En contra |
|---|---|---|---|
| **A. Resumen** (elegida) | El panel resume lo que hace la tecla. Tocás una parte y queda solo esa. | Se entiende de un vistazo. Sirve igual para teclas, perillas y pantalla. | Un clic para entrar a cada parte. |
| **B. Directo en la tecla** | La tecla se abre en grande ahí mismo, con una sección a la vez. | Es la más visual. | Tapa a las vecinas y no deja ver de entrada qué hace la tecla. |
| **C. Pedilo** | Una barra: escribís «spotify», «texto Música» o «fondo rojo». | Es la más rápida cuando ya sabés qué querés. | Hay que saber qué escribir. |

**Se recomienda A**, con el buscador de C como forma de elegir acciones y el doble clic de B para ir directo al texto.

```text
TECLA VACÍA                          TECLA CONFIGURADA
┌──────────────────────────────────┐ ┌──────────────────────────────────┐
│ [mini] Tecla vacía               │ │ [mini] Spotify                   │
│        Fila 2, tecla 5           │ │        Fila 1, tecla 5           │
│                                  │ │ Al presionar   Abre Spotify    › │
│ ¿Qué querés que haga?            │ │ ──────────────────────────────── │
│ [ spotify, subir volumen…      ] │ │ Texto          Spotify         › │
│                                  │ │ Imagen         ◉               › │
│ Recientes e ideas                │ │ Fondo          Negro           › │
│                                  │ │ ──────────────────────────────── │
│ Solo quiero texto o imagen       │ │ ＋ Otra cosa al mantenerla        │
└──────────────────────────────────┘ │ Más                            › │
                                     └──────────────────────────────────┘
AL TOCAR «TEXTO»
┌──────────────────────────────────┐
│ ‹ Listo   Texto           [mini] │
│ [ Configuración                ] │
│ ▓▓▓▓▓▓▓▓░ Se achica para entrar. │
│ Tamaño y lugar del texto         │
└──────────────────────────────────┘
```

- **Tecla vacía:** una sola pregunta. Eso reemplaza al asistente por pasos.
- **Cada parte ocupa todo el panel** y muestra la tecla en vivo. «Listo» o Escape vuelven al resumen.
- **Lo que no se usa no aparece** hasta agregarlo. Lo avanzado va en «Más».
- **Perillas y zonas** usan el mismo panel: «Perilla 1 y su pantalla».

**Buscador de acciones.** Entiende lo que uno quiere hacer, sin internet ni IA:

| Escribís | Ofrece |
|---|---|
| spotify | Abrir Spotify, con su icono y su texto |
| subir volumen, mas fuerte | Subir el volumen. En una perilla: izquierda baja, derecha sube |
| cmd shift m, ⌘⇧M | Apretar ⌘⇧M |
| mute | Silenciar el sonido o el micrófono |
| github.com | Abrir github.com |

- Cada resultado es una acción completa. La réplica muestra cómo quedaría antes de elegir.
- El texto y la imagen se completan **solo si estaban vacíos**, y todo se deshace de una vez.
- Los atajos se graban apretándolos. También se pueden escribir, porque el navegador se queda con algunas combinaciones.
- Para usar el icono de cada app, `ren4` tiene que poder entregarlo: hoy solo da el nombre y el identificador.

**Texto.** El campo se llama «Texto». No hay una cantidad fija de letras, porque depende de cuáles sean: a tamaño normal entran unas 11 por línea, en dos líneas. Un medidor avisa si se achica o se corta, con el mismo cálculo que el equipo. Avisa, no bloquea.

**Nombres.** Primero se cambia el nombre; la ayuda al pasar el puntero queda para lo que aun así no se entienda.

| Hoy | Propuesto |
|---|---|
| Tecla 1,5 | El texto de la tecla y, debajo, «Fila 1, tecla 5» |
| Pulsación larga | Al mantener presionada |
| Estados | Cambia de aspecto |
| Común | En todas las páginas |
| Requiere aprobación | Necesita tu permiso |
| Alternar visibilidad | Si ya está al frente, ocultarla |
| Velocidad máxima (cuadros por segundo) | Movimiento: suave, normal o rápido |
| Secuencia (multiacción) | Hacer varias cosas seguidas |

**Ideas del usuario que se resuelven de otra manera**

| Idea | Propuesta | Por qué |
|---|---|---|
| Armar el panel a mano | Mostrar solo lo que ya configuraste y tus acciones recientes | Evita tener que configurar la configuración |
| Asistente por pasos | Una sola pregunta en las teclas vacías | Un asistente estorba para cambiar un detalle |
| Un límite fijo de letras | El medidor | Entran 5 «W» o 20 «i» |

### 2. Páginas y vista

```text
┌──────────────┐
│▣ Inicio    ⋯ │  Reuniones   Música   ＋        [✓] Misma página que el N4E
└━━━━━━━━━━━━━━┘
```

- `▣` marca la página que muestra el equipo, también con cambios sin guardar.
- El menú `⋯` está dentro de la página elegida: renombrar, mover, duplicar y borrar. También se renombra con doble clic y se mueve arrastrando.
- **El editor sigue al N4E.** Si estás editando una parte o arrastrando, no se mueve: avisa «El N4E pasó a Música · Ir». Los cambios sin guardar no lo impiden, porque el borrador incluye todas las páginas.
- **Un clic en una página del editor también cambia el equipo**, que muestra la versión guardada. El motor ya lo permite; hoy lo bloquea el editor. Hace falta un comando que cambie solo la página, sin tocar la activación por app. Una página nueva aparece en el equipo al guardar.
- Nunca cambia de perfil por su cuenta. Se compara por identificador, porque el orden puede ser distinto.
- **Vista:** dos iconos unidos arriba a la derecha de la réplica, un cubo y una cuadrícula, con su nombre al pasar el puntero.

### 3. Una sola forma de mostrar lo elegido

Elegido = **fondo teñido + contorno de acento + una marca de forma** (barra o ✓). Nunca depende solo del color.

| Estado | Cómo se ve |
|---|---|
| Pestaña elegida | Fondo teñido y barra inferior |
| Filtro elegido | Fondo teñido, contorno y ✓ |
| Imagen en uso | Contorno y ✓ «En uso» |
| Control elegido en la réplica | Contorno azul y etiqueta con su nombre |
| Uso en el equipo | Marca ámbar **interior**, junto con la de elegido |
| Foco de teclado | Anillo neutro, separado del borde |
| Deshabilitado | Atenuado. **Nunca significa «elegido»** |

El relleno sólido de acento queda para la acción principal. El estilo se aplica desde los atributos ARIA (`aria-selected`, `aria-pressed`, `aria-checked`), para que no se pueda olvidar una clase.

### 4. Un solo selector de imágenes

Es lo que se ve al tocar «Imagen» en el resumen: aparece **dentro del panel**, no en una ventana, y sin acciones ni texto alrededor. La réplica muestra cada elección al lado.

```text
┌ ‹ Listo   Imagen                    [mini]┐
│ [ fuego____________ ] [Buscar en internet]│
│ (✓ Todo) (Iconos) (GIF)                   │
│ Escribir busca en tu Mac. El botón envía  │
│ el texto a Iconify y GIPHY.               │
│                                           │
│ En este perfil · 2                        │
│ [ ][ ]                                    │
│ En mis packs · 34        Pack: [Todos ▾]  │
│ [ ][ ][ ][ ]                     Ver más  │
│ Iconify · «fire»    Color[■]  □ Animados  │
│ [ ][ ][ ][ ]                     Ver más  │
│ Powered by GIPHY                          │
│ [ ][ ][ ][ ]                              │
│                                           │
│ Arrastrá o pegá una imagen acá            │
│ [Subir archivo]  [Importar un pack]       │
│ ▸ Fuentes en internet                     │
└───────────────────────────────────────────┘
```

**Búsqueda.** Un solo campo. Escribir busca en el perfil y en todos los packs, sin internet. Enter o el botón consultan las fuentes en línea. El texto se conserva al cambiar de filtro, de tecla o al conectar GIPHY.

**Filtros por tipo, no por fuente.** «Todo» consulta Iconify y GIPHY; «Iconos», solo Iconify; «GIF», solo GIPHY. Cada fuente tiene su sección y llega a su ritmo, sin mover las demás. Esto reemplaza las pestañas Iconos / Packs / Mis packs de la [propuesta anterior](revision-n4e/plan.md#5--biblioteca-propia-estilos-y-animaciones), que obligaban a saber dónde buscar.

**Elegir.** Un clic aplica la imagen al borrador y el selector sigue abierto para probar otra. Mientras se copia, la tecla conserva la imagen anterior. **Deshacer** la recupera y **Listo** vuelve al panel. Si se elige B mientras A se descarga, queda B.

**Qué sale a internet.** Nada al abrir ni al escribir. Solo con Enter, el botón, una sugerencia o «Ver más». El aviso bajo el campo nombra siempre a quién se envía. Iconify recibe el término traducido y GIPHY, el original.

**GIF.** Las miniaturas están quietas y se mueve una a la vez, al pasar el puntero o enfocarla. La réplica muestra la elegida en movimiento.

**Color y «Animados»** aparecen solo junto a los resultados de Iconify.

| Situación | Texto |
|---|---|
| No hay nada guardado | «Todavía no tenés imágenes guardadas. Buscá una en internet, arrastrá un archivo o importá un pack.» |
| Nada en el Mac | «No hay nada en tu Mac para “fuego”. Podés buscarlo en internet.» |
| Una fuente falla | «GIPHY no respondió. Los demás resultados siguen disponibles.» · **Reintentar** |
| GIPHY sin clave | «Para buscar GIF en internet, conectá GIPHY con tu clave.» · **Conectar GIPHY** |
| Iconify desactivado | «La búsqueda en Iconify está desactivada.» · **Activar** |
| Más de 50 caracteres | «GIPHY acepta hasta 50 caracteres. Acortá el texto para incluirlo.» |
| Aplicada | «Imagen aplicada a la tecla 1,4. Guardá el perfil para conservarla.» · **Deshacer** |

Desactivar Iconify y borrar la clave de GIPHY pasan a «Fuentes en internet», lejos del botón de buscar. Borrar la clave pide confirmación.

**Teclado.** Al abrir, el foco va al campo. ↓ pasa a los resultados, las flechas recorren la sección y Escape vuelve al panel. Mientras se aplica una imagen se usa `aria-disabled`, para no perder el foco.

### 5. Barra y movimiento

- **Guardado.** «Guardado ✓» aparece en la barra solo cuando el guardado termina bien, sin aviso flotante. Los errores y conflictos se siguen avisando.
- **Herramientas.** Aprobaciones, Problemas, Historial y Ajustes suben a la barra. «2 por aprobar» lleva a las acciones pendientes.
- **Perfiles.** Quedan a la vista «Editar» y «Activar en el equipo»; el resto pasa a «Más ▾».
- **La tecla en la mano.** En 3D, la tecla que editás se levanta apenas. Levantada: la estás editando. Hundida: la están apretando en el N4E.
- **Cambio de página en 3D.** Las teclas conservan su imagen hasta tener la nueva y se funden en unos 160 ms. Si llegan varios cambios seguidos, el cambio es directo.
- Escribir no se anima. Con movimiento reducido, todo es instantáneo.

## Etapas

Cada una se integra y se prueba por separado. Todas incluyen tests, foco, contraste, zoom al 200 %, 600 px, claro y oscuro, y movimiento reducido.

### Etapa 1 · Páginas, vista y correcciones (hecha, falta probarla con el N4E)

Lo que falta marcar necesita el equipo conectado o una revisión a mano. La lógica de esos puntos tiene tests.

No depende de la maqueta elegida. Corrige los problemas 1, 2, 3, 5, 11, 13 y 15.

- [ ] El N4E pasa a otra página y coinciden pestaña, marca y réplica, en 3D y plana, con y sin cambios guardados.
- [ ] Mientras se edita un campo o se arrastra una tecla, la página no cambia y aparece el aviso con «Ir».
- [ ] Cinco cambios en un segundo terminan en la última página.
- [ ] Un clic en una página cambia el equipo sin guardar ni cambiar de perfil. Una página sin guardar lo explica.
- [ ] Mover, renombrar, duplicar y borrar están en el menú de la página y funcionan con el teclado.
- [ ] La página, la vista y la pestaña de GIF elegidas se reconocen en blanco y negro. Escape cierra «Buscar GIF».
- [x] «pagina» encuentra «página». El volumen en una perilla baja hacia la izquierda y sube hacia la derecha.
- [x] Al volver a una página en 3D no hay teclas sin icono ni descargas repetidas.

### Etapa 2 · Panel nuevo (hecha)

- [x] A 1350×900, una tecla configurada se ve completa sin desplazarse, con un título y hasta ocho renglones.
- [x] Al editar una parte no se ve ningún campo de las otras.
- [ ] Todo lo que hoy se puede configurar sigue disponible, incluidos estados, secuencias y permisos.
- [x] El medidor de texto coincide con el dibujo del equipo, comprobado con un test.
- [x] Zona y perilla se editan juntas y se distingue qué vale para todas las páginas.
- [ ] A 600 px, la tecla editada sigue a la vista.

### Etapa 3 · Buscador de acciones (hecha)

- [x] Los ejemplos de la tabla dan el resultado esperado como primera opción.
- [ ] Una tecla vacía queda abriendo Spotify, con icono y texto, con un clic y una búsqueda.
- [x] Elegir una acción nunca pisa un texto o una imagen existentes, y un solo Deshacer revierte todo.
- [x] Un atajo se cambia apretándolo o escribiéndolo.
- [x] Una acción a medio completar no muestra errores hasta salir de ella.

### Etapa 4 · Imágenes del Mac (hecha)

La API busca cualquier imagen en todos los packs (`GET /api/iconpacks/search`).

- [x] Abrir y escribir no genera solicitudes a internet, comprobado con proveedores simulados.
- [x] «musica» encuentra «Música» y también «music» en un icono guardado desde Iconify.
- [x] Subir, arrastrar y pegar dan el mismo resultado. Pegar texto en el campo sigue funcionando.
- [x] «Deshacer» recupera la imagen anterior.
- [x] Con dos segundos de demora, la tecla nunca queda vacía y las demás no parpadean.
- [x] Todo se completa con el teclado.

### Etapa 5 · Imágenes de internet (hecha)

Suma Iconify y GIPHY al mismo selector y elimina las entradas viejas.

- [x] Con «Todo», una búsqueda de «fuego» muestra las secciones de Iconify y GIPHY.
- [x] «Iconos» no consulta GIPHY y «GIF» no consulta Iconify.
- [x] Con GIPHY caído, los iconos se pueden elegir.
- [ ] Conectar GIPHY conserva el texto. Su logo queda visible junto a sus resultados.
- [x] Con respuestas a 0, 400 y 2500 ms, la imagen bajo el puntero no se mueve y el foco no cambia.
- [x] Nunca se mueve más de una miniatura a la vez.
- [x] Elegir A y enseguida B termina en B.

### Etapa 6 · Barra, avisos y Perfiles

- [ ] A 1350×900, Aprobaciones se ve sin desplazarse y «2 por aprobar» lleva a las pendientes.
- [ ] Con tres avisos a la vez, se puede pulsar cualquier control visible.
- [ ] Con una demora, un error o un conflicto, «Guardado ✓» no aparece antes de tiempo.
- [ ] «Probar» explica por qué está bloqueado en una acción pendiente.
- [ ] A 600 px se va y se vuelve entre réplica y panel, y el título no se parte.
- [ ] Todos los textos usan español rioplatense.
- [ ] El historial muestra «24 dic 2026».

### Etapa 7 · Réplica 3D

- [ ] La tecla en edición queda levantada y baja si la aprietan en el equipo.
- [ ] Una tecla elegida y en uso muestra las dos marcas a la vez.
- [ ] Tres pasos a la derecha muestran `↷ 3` sobre la perilla, como en la vista plana.
- [ ] En reposo y sin GIF no se redibuja nada.
- [ ] Con las 14 pantallas animadas, la escena se dibuja como máximo 30 veces por segundo. En la revisión se midieron 113.

**Prueba final en el N4E, con el usuario:** girar rápido la perilla de páginas, apretar la tecla que se está editando, comprobar el texto más chico que se lee y ver que las imágenes guardadas se vean igual.

## Qué absorbe de los planes anteriores

| Plan anterior | En este plan | Queda fuera |
|---|---|---|
| [Etapa 5](revision-n4e/plan.md#orden-de-ejecución), biblioteca local | **En parte**, etapas 4 y 5 | Colección inicial, descarga de packs completos, Iconify a color, iconos animados derivados y packs de pago |
| Etapa 6, profundidad de la réplica | **Se reemplaza** por la etapa 7 | El volumen en CSS de la vista plana |
| Etapa 7, zona y perilla | **Completa**, etapa 2 | — |
| T20a, avisos | Etapa 6 | — |
| T20b, revisar antes de guardar | Bloqueo de «Probar», etapa 6 | El resumen de Pegar JSON, que no se volvió a probar |
| T20c, contexto | Etapas 1, 2 y 6 | — |
| T20d, entradas | Etapas 3, 5 y 6 | — |
| T20e, errores e historial | Fechas, etapa 6 | Las rutas en Problemas, que no se volvieron a probar |

## Riesgos

- **Páginas unidas.** Si alguien usa el N4E mientras edita, un clic en el editor le cambia las teclas. Se puede desactivar con «Misma página que el N4E».
- **Perfiles por app.** Un perfil que se activa con una app deja de estar activo al pasar al navegador. En ese caso no hay página que seguir y hay que decirlo.
- **Imágenes sin usar.** Cada imagen que se prueba se copia al perfil y no hay limpieza de las que se descartan. Conviene una tarea aparte.
- **Miniaturas quietas.** Para packs y perfil, `ren4` tiene que generar el primer cuadro de cada GIF.
- **Paquetes nuevos.** Ninguno previsto.

## Decisiones

**Del usuario, 24 de diciembre de 2026, después de probar la maqueta:**

1. **Se hace la opción A.** La B se descarta: un recuadro que aparece sobre cada tecla termina siendo pesado y se pierde al mover el mouse, aun con un botón para fijarlo.
2. **La C queda como opción a futuro, solo si de verdad permite pedir.** Como un buscador más no aporta. El buscador de A tiene que resolver sin IA pedidos como «abrir finder» o «quiero que este botón abra la carpeta download usando finder». Pedir con frases libres necesita una IA y se apoyaría en «Configurar con IA», que ya existe.
3. **El modelo 3D real se mantiene.** El de la maqueta era un dibujo simple. En general, el rediseño conserva todo lo que hoy funciona: se mejora, no se saca.

**Se siguen las recomendaciones, porque el usuario no pidió otra cosa.** Se pueden cambiar:

4. Un clic en una página del editor cambia también el N4E. Se desactiva con «Misma página que el N4E».
5. reN4 lee los iconos de las apps instaladas, con el mismo permiso que la lista de apps. No sale nada del Mac.
6. Enter busca imágenes en Iconify y GIPHY a la vez, con el aviso a la vista (etapa 5).
7. Se siguen guardando copias de los GIF de GIPHY, solo para uso personal. La [guía de GIPHY](https://developers.giphy.com/docs/api/) lo prohíbe: hay que resolverlo antes de distribuir reN4 o compartir perfiles con esos GIF.
