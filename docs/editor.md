# El editor de reN4

El editor es una aplicación Blazor WebAssembly (`src/ReN4.Web`) que `ren4 run` sirve en `/`. Habla con el programa local solo por la [API local](api-local.md): lee y guarda perfiles, y recibe el estado del equipo por WebSocket. No necesita Node ni nada más que el SDK de .NET para compilarse.

## Cómo abrirlo

1. `dotnet ren4.dll run` deja el programa escuchando en `127.0.0.1`.
2. `ren4 open` abre el navegador con una sesión (ver "Inicio de sesión" en la API). Si abres la dirección a mano, o reiniciaste `ren4`, el editor muestra **"Ejecuta `ren4 open`"** y un botón para reintentar.

## Pantallas

### Barra superior (todas las pantallas)

- Marca y enlace a **Perfiles**, con el total de acciones **por aprobar** en todos los perfiles.
- **Estado del equipo**: conectado o no, modelo, y el perfil y la página activos en el equipo. Con el equipo conectado hay un control de **brillo**. Si el editor pierde la conexión en vivo con `ren4` aparece "sin señal de ren4" y reintenta solo.
- **Tema**: cambia los colores del editor. Hay tres: **Lima**, **Medianoche** y **Brasa**, cada uno en claro y oscuro según macOS. El navegador recuerda la elección.
- **Usuario**: selector del usuario local activo. Cambiarlo recarga todo, porque los perfiles son de cada usuario.
- Los avisos (guardado, acción bloqueada o fallida, perfil recargado, resultado de "Probar") salen abajo a la derecha y se leen en voz alta con `aria-live`.

### Perfiles (`/`)

Una tarjeta por perfil, con insignias: **Activo en el equipo**, errores, avisos y acciones por aprobar.

Se puede ver **con miniaturas** o **como lista**, con los dos iconos de arriba a la derecha. La miniatura muestra las teclas y la franja de la primera página. Se dibuja en el momento a partir del perfil guardado: no hay capturas que guardar ni que puedan quedar viejas.

**Editar** y **Activar en el equipo** están a la vista. El resto está en **Más**.

- **Editar**: abre el editor del perfil.
- **Activar en el equipo**: no se permite si el perfil tiene errores.
- **Duplicar**: pide un nombre; el id se deriva solo. Copia las imágenes y **no** las aprobaciones.
- **Exportar**: descarga `<id>.ren4`. **Exportar todo** descarga un solo `.ren4`.
- **Eliminar**: pide confirmación. No borra: mueve la carpeta a `backups/profiles-eliminados`, dentro de la carpeta de datos de reN4.
- **Nuevo perfil**: pide un nombre y crea un perfil con una página vacía.
- **Usar una plantilla** y **Guardar como plantilla**: ver [Plantillas](#plantillas-plantillas).
- **Importar**: ver abajo.

### Plantillas (`/plantillas`)

Una plantilla es un perfil listo para copiar. Hay dos grupos: las **incluidas en reN4**, que no se pueden cambiar, y las **tuyas**. Por ahora viene incluida [Escritorio](escritorio.md).

- **Ver antes de elegir**: la vista previa usa la réplica 3D o la plana, con todas sus páginas. Al elegir un control se lee qué hace. No ejecuta nada ni envía nada al N4E.
- **Crear perfil y editar**: pide un nombre, crea una copia y abre el editor. Nunca reemplaza un perfil. La copia es independiente: cambiarla no cambia la plantilla.
- **Para aprobar después**: las acciones sensibles que tendrás que aprobar en el editor. Usar una plantilla no aprueba nada.
- **Apps que usa**: avisa si falta alguna. Solo las busca si permitiste que reN4 lea la lista de apps instaladas; si no, ofrece activarlo.
- **Guardar como plantilla** (en la lista de perfiles): copia las páginas y las imágenes que usa el perfil. No copia las aprobaciones, el historial ni las apps que lo activan. Los valores de las variables y del entorno de los comandos quedan vacíos, salvo que marques la casilla. Lo que esté escrito dentro de un comando, un texto o una dirección sí se copia.
- **Eliminar plantilla**: solo las tuyas. La carpeta se mueve a `backups/plantillas-eliminadas`.

### Importar

Al abrir una app, activa **Si ya está al frente, pasar a otra de sus ventanas** para ir pasando de una a otra cuando la app ya está al frente. Esta opción requiere Accesibilidad y es excluyente con **Si ya está al frente, ocultarla**.

Un diálogo con dos pestañas.

- **Archivo .ren4**: se elige un paquete exportado desde reN4 (hasta 64 MB). Si el id ya existe, el perfil entra con otro (`id-2`), nunca reemplaza.
- **StreamDock**. Indica la carpeta de perfiles o un perfil suelto y pulsa **Analizar**. Selecciona los perfiles y decide si quieres repartir en páginas las teclas de otros modelos. Para probar, deja desmarcada la opción de reemplazar perfiles. Si la activas, se guarda un respaldo. Los originales de StreamDock se mantienen intactos.

Si una tecla tiene varios aspectos, revisa los [avisos de conversión](formato-streamdock.md#estados-de-teclas-y-perillas). En **Cuándo cambia**, comprueba el orden de los dibujos y las acciones antes de aprobar atajos. Para invertir dos aspectos, selecciona el segundo y pulsa **Mover antes**. Si el complemento controlaba los estados y solo se pudo conservar el visible, puedes reconstruir los demás con **Cada vez que la aprieto**.

Al terminar se muestra el **informe**: cuántos perfiles se crearon (y si se renombraron), los conteos de acciones (convertidas, con aviso, no soportadas, ignoradas), los avisos, y el detalle de lo que no se pudo convertir. Las acciones sensibles importadas llegan **sin aprobar**, y el informe lo dice.

### Editor de un perfil (`/perfil/{id}`)

**Guardar perfil** queda visible arriba junto al estado de los cambios. Con el N4E conectado y otro perfil en uso, **Activar en el equipo** aparece cuando el motor reconoce la revisión guardada y no hay cambios pendientes ni errores. Si el equipo ya usa este perfil, la barra dice **En el N4E**. Sobre la réplica están **Deshacer**, **Rehacer** y **Configurar con IA**.

**Una cosa a la vez.** Al elegir una tecla o una perilla, el panel muestra un **resumen**: qué hace, su texto, su imagen y su fondo. Tocar un renglón abre solo esa parte. **Listo** o Escape vuelven al resumen. Doble clic en la réplica plana abre directo el texto. En la cabecera están **Copiar**, **Pegar** y **⋯** (ver [mover, copiar y borrar](#mover-copiar-y-borrar)); lo que se usa menos (al soltar, cambiar de aspecto) está en **Más**.

**¿Qué querés que haga?** Una tecla vacía muestra un buscador de acciones. Entiende lo que se quiere hacer, con frases o palabras sueltas, y ofrece acciones ya armadas:

- apps, carpetas y rutas: «abrir finder», «quiero que este botón abra la carpeta download», `~/Proyectos`;
- sonido, brillo, música, páginas y perfiles: «subir volumen», «silenciar micrófono», «página siguiente»;
- atajos: «cmd shift m», «⌘⇧M», «copiar», «captura de pantalla»;
- atajos comunes de macOS por lo que hacen: «zoom», «restablecer», «display», «pestaña», «papelera» (ver [Índice de atajos](#índice-de-atajos));
- direcciones y textos: `github.com`, «escribir Hola», «ejecutar ls».

Se elige con las flechas y Enter, o con un clic. En un control sin texto ni imagen, también pone el nombre y, si es una app, su icono. Todo se deshace de una vez. Si a la acción le falta un dato, se abre su parte para completarla. **Ver todas las acciones** muestra la lista entera, con las combinaciones para perilla y los atajos comunes. El buscador trabaja en el navegador: no usa IA ni consulta internet.

#### Índice de atajos

Están en `Editing/ShortcutIndex.cs`, por categorías: Zoom, Edición, Navegador, Ventanas y escritorios, Finder, Captura y Sistema. Solo hay atajos que valen en todo el Mac o en casi cualquier app, ninguno propio de una app. Se encuentran en español y en inglés, y una búsqueda ofrece también los relacionados («zoom» da acercar ⌘+, alejar ⌘- y tamaño real ⌘0). En un lado de la perilla va primero el que corresponde a ese lado.

En cualquier parte de una perilla (no dentro de sus aspectos) se ofrecen **combinaciones** que configuran girar y presionar de una vez: Zoom completo, Volumen completo, Música completa y Pestañas del navegador. El detalle dice qué hará cada gesto y avisa si reemplaza algo o si algún aspecto hace otra cosa al presionar. En los resultados, la combinación va segunda; va primera si no hay otra cosa o si escribís su nombre («zoom completo»). Un solo **Deshacer** las revierte. En **Al girar**, **Ver todos los pares y combinaciones** las lista sin escribir.

Las teclas de signos se aprietan por su posición en un teclado US; con la distribución «ABC» coinciden.

**Atajos de teclado.** Hacé clic en el recuadro y apretá el atajo. El navegador se queda con algunos, como ⌘W y ⌘T: esos se cargan en **Escribirlo a mano**.

**Texto.** Un medidor indica si el texto entra, si se achica o si se corta. Usa las mismas medidas de letra que el equipo.

**Perillas y pantalla táctil.** Cada perilla se edita junto con la pantalla que tiene arriba: girar, presionar, tocar la pantalla, texto e imagen. En una perilla vacía, el buscador ofrece los dos sentidos del giro juntos (por ejemplo, volumen baja y sube). Tocar la pantalla hace lo mismo que presionar la perilla, salvo que le elijas otra acción. **Dónde está** indica si la perilla es la misma en todas las páginas o solo de esta. En perillas sin estados ni imagen, los giros de volumen, brillo y navegación de páginas muestran un icono automático. Quitar una imagen personalizada recupera el icono.

**Elegir una app.** Escribí su nombre en el buscador. Para encontrar todas las instaladas y usar sus iconos, reN4 pide permiso una vez (**Permitir**). Sin permiso, conoce Finder y las apps que trae macOS. Para cambiarla después, abrí **Al presionar** y pulsá **Elegir una app…**. Si instalaste una nueva, pulsa **Actualizar lista**. El selector también está en **Ajustes del perfil → Activación automática → Agregar app…**.

La lista es local y el permiso se guarda por usuario de reN4. Para revocarlo, abre el selector y pulsa **Desactivar acceso**. Las teclas ya configuradas conservan la app elegida. Si una app está en otra carpeta, puedes indicar su ruta en la sección manual.

**Alternar una app.** Marcá **Si ya está al frente, ocultarla** si querés ocultarla cuando ya esté al frente. La siguiente pulsación vuelve a mostrarla. Si no está marcada, las pulsaciones siguientes mantienen la app al frente.

**Imágenes.** La parte **Imagen** de una tecla, perilla, zona o estado reúne todo en un solo selector. Arriba está la imagen actual, con **Quitar imagen**. El campo recibe el foco al abrir y busca solo en tu Mac, sin consultar internet: **En este perfil** lista las imágenes que ya usa el perfil y **En mis packs** las de todos los packs instalados. Compara nombre, etiquetas y nombre del pack sin mayúsculas ni tildes, y en español o en inglés («musica» encuentra «Música» y «music»; «fast foward», «fast-forward»). Se puede filtrar por **Todo**, **Iconos** o **GIF** (las que se mueven) y por pack; al elegir un pack se ven su autor y su licencia. **Ver más** muestra el resto. El texto y los filtros se conservan al pasar a otra tecla.

Un clic aplica la imagen y el selector queda abierto. Mientras se copia, la tecla conserva la anterior; si elegís otra, gana la última. La copia se cancela si cambiás de tecla, página o estado, o si movés, intercambiás, copiás encima, pegás o borrás una tecla o una perilla, o agregás, quitás o reordenás aspectos (también con Deshacer y Rehacer); escribir el texto o cambiar otra propiedad no la cancela. **Guardar GIF en el perfil** sigue las mismas reglas. El aviso de abajo ofrece **Deshacer** mientras sea el último cambio. Las miniaturas de animaciones están quietas: se mueve solo la que tiene el puntero o el foco (ninguna si macOS pide reducir el movimiento).

**Archivos propios.** Arrastrá una imagen sobre el selector, pegala con ⌘V o usá **Subir archivo**: las tres hacen lo mismo (PNG, JPG, GIF, WebP o BMP de hasta 32 MB). Un archivo soltado fuera del selector no abre nada ni cambia el borrador. **Importar un pack** instala packs `.sdIconPack`.

**Teclado.** La flecha abajo pasa del campo a los resultados, las flechas los recorren (también de una sección a la otra), Enter o espacio eligen (arriba y abajo siguen las columnas que se ven en ese momento), Tab sale de la cuadrícula y Escape vuelve al resumen. Con texto en el campo, el primer Escape lo borra.

**Buscar en internet.** El mismo campo. Escribir busca solo en tu Mac; **Enter**, el botón **Buscar en internet** o una sugerencia envían el texto a las fuentes del filtro: con **Todo**, Iconify y GIPHY; con **Iconos**, solo Iconify; con **GIF**, solo GIPHY. El aviso de abajo del campo nombra a quién se envía. Iconify recibe [lo que el editor entendió](#qué-entiende-la-búsqueda-de-iconos), en inglés, y GIPHY, lo que escribiste. GIPHY admite hasta 50 caracteres e Iconify, hasta 100. Los resultados aparecen debajo de **En mis packs**, primero Iconify y después GIPHY, cada uno a su ritmo: su lugar queda reservado desde que sale la búsqueda, así que nada se mueve cuando llega el otro. **Ver más** muestra más de lo ya recibido, sin volver a consultar (en Iconify, cada grupo tiene el suyo). Si una fuente no responde, ofrece **Reintentar** y la otra sigue disponible; si falla solo una parte de la búsqueda de Iconify, se muestra lo que llegó, también con **Reintentar**. Cambiar de filtro solo muestra u oculta secciones, vaciar el campo las quita y al cerrar el selector se descartan.

**Iconify.** Junto a sus resultados están el filtro **Todos / Relleno / Línea** (no vuelve a buscar), el color, **Solo animados** y, debajo, el autor y la licencia de la colección del icono que tiene el foco. El filtro, el color y **Solo animados** se recuerdan mientras el editor esté abierto. Un clic guarda el icono en un pack local y lo aplica.

#### Qué entiende la búsqueda de iconos

Antes de salir a internet, el editor interpreta lo escrito con un diccionario propio, en el navegador:

- **Español e inglés, palabras y frases:** «bajar volumen», «silenciar el micrófono» o «pantalla completa», con o sin tildes y mayúsculas.
- **Errores de tipeo:** una letra de más, de menos o dos invertidas en palabras de 5 letras o más que no conozca, y una letra cambiada en las de 6 o más; la primera letra tiene que coincidir. Solo corrige si el resultado es una idea del diccionario: «fast foward» se toma como «fast forward». Todo lo demás (una marca, un nombre) se busca tal cual.
- **Cuando la corrección es dudosa** (se escribió una sola palabra) también se busca lo escrito. Si hay un icono con ese nombre exacto va primero, con «¿Quisiste decir…?» y la corrección después; si solo hay parecidos, quedan al final, y si no hay nada, no aparece.
- **Qué se entendió:** debajo del título se lee, por ejemplo, «Entendí «fast forward» (adelantar). Corregí «foward».», con **Buscar lo que escribí** para mandar el texto sin interpretar.
- **Por ideas:** primero la pedida y después hasta dos cercanas, cada una con su título, dos filas y **Ver más**. «siguiente» muestra ▸| y después ▸▸; «adelantar», al revés.
- **Primero las mejores colecciones:** Material Symbols, Tabler, Material Design Icons, Phosphor, Lucide, MingCute y Bootstrap Icons. Si una idea no encuentra nada ahí, se busca en todas; **Buscar en todas las colecciones** amplía a mano.
- **Menos repetidos:** de cada colección queda como mucho una variante de relleno y una de línea por nombre, el nombre exacto va primero, después los que empiezan por él, y los primeros son de colecciones distintas.
- **Sin sentidos contrarios:** si el primer nombre del grupo dice izquierda, derecha, arriba, abajo, entrar o salir (en inglés), no aparecen los dibujos que llevan la dirección opuesta.

Los iconos se ven en fichas compactas sin nombre; el nombre y la colección aparecen al pasar el puntero y los lee el lector de pantalla. **En este perfil** y **En mis packs** usan las mismas fichas y buscan también la palabra corregida o traducida. GIPHY recibe siempre lo que escribiste.

**Iconos animados.** Marcá **Solo animados** (se reenvía el último texto) o probá las sugerencias **Animados**: «Anillo» muestra giros de SVG Spinners y «Casa», trazos de Line MD. En la búsqueda general se reconocen por el ▶. Los giros se repiten y algunos dibujos se completan una sola vez; su miniatura quieta muestra el dibujo, no el primer cuadro en blanco. El editor guarda un WebP transparente en el pack y en el perfil. Sigue funcionando sin conexión y se puede volver a elegir desde el selector. Los iconos que dependen de efectos incompatibles se omiten.

**Fuentes en internet.** Plegado al final del selector: activar o desactivar la búsqueda en Iconify y conectar o desconectar [GIPHY](#gif-de-giphy).

**Páginas.** Un clic abre la página. En la que está abierta, `⋯` permite cambiarle el nombre, moverla, duplicarla y borrarla (con confirmación); el clic derecho sobre cualquier pestaña ofrece lo mismo. También se renombra con doble clic o F2, y se ordenan arrastrando. `+` agrega una.

**Misma página que el N4E.** Viene activado. Cambiar de página en el equipo la cambia en el editor, en 3D y en plana, y al revés. Si estás editando una parte, el editor no se mueve: avisa «El N4E pasó a…» y ofrece **Ir**. Una página nueva llega al equipo al guardar. El navegador recuerda la elección. Un icono marca la página que muestra el equipo.

**Réplica del N4E.** Se puede ver en 3D o plana, con los dos iconos de arriba a la derecha (cubo y cuadrícula). El navegador recuerda la elección. La [vista 3D](#vista-3d) se abre por defecto.

La vista plana tiene dos filas de cinco teclas, la franja con cuatro zonas y cuatro perillas, y un botón para los deslizamientos de la franja. Cada tecla y zona se dibuja como en el equipo: fondo (color o degradado), imagen y título. Se elige con clic o con el teclado (Tab y Enter).

- Una **insignia roja** marca errores, una **amarilla** avisos y un **candado** una acción sensible que espera aprobación.
- En la página activa, un borde interior ámbar indica la actividad física y el borde exterior conserva la selección. Las teclas se iluminan mientras las mantienes presionadas. Las perillas, las zonas y los deslizamientos generan un pulso breve. Al girar una perilla, la flecha y el número muestran los pasos netos de la ráfaga. Tres pasos a la derecha y dos a la izquierda dejan un paso a la derecha.

**Botones debajo de la botonera**

1. **Configurar** muestra el control elegido.
   - Texto (una línea nueva lo parte en dos), con su tamaño, lugar y color.
   - Fondo: negro, un color o degradado.
   - Imagen: se sube un PNG, JPG, GIF, WebP o BMP (hasta 32 MB). Se guarda como `assets/<nombre>-<hash>.<ext>`. Ajuste (mostrar completa o llenar la tecla) y, para GIF o WebP, **cuadros por segundo máximos**.
   - Acciones, según el control:
     - tecla: al presionar, al mantener, al soltar;
     - perilla: girar a la izquierda, girar a la derecha, presionar;
     - zona: tocar. La zona muestra el título y la imagen de la perilla de abajo; si no tiene acción propia, tocarla hace lo mismo que presionar esa perilla;
     - franja: deslizar a la izquierda y a la derecha.
   - Cada acción tiene su propio formulario según el tipo: abrir app, dirección o archivo; ejecutar un programa o un comando en Terminal; atajo de teclado; escribir texto; multimedia; volumen; silencio; brillo del equipo; ir a una página, siguiente o anterior; cambiar de perfil, perfil siguiente o anterior; espera; atajo de Apple; AppleScript.
   - **Secuencia**: lista de pasos que se agregan, quitan y reordenan; cada paso es una acción completa.
   - Si la acción es sensible se ve **Necesita tu permiso**, con **Revisar y permitir** y, si ya está permitida, **Quitar el permiso**.
   - **Probar** ejecuta la acción en el momento con `test-action`, sin tocar el perfil guardado. Ojo: **de verdad hace lo que dice** (abre la app, escribe el texto). Una acción sensible sin aprobar no se ejecuta.
2. **Ajustes del perfil**: nombre, las apps que lo activan solas (`activateWhen.apps`, con un botón para tomar la app que esté al frente) y las **variables** (`${nombre}`).
3. **Aprobaciones**: ver abajo.
4. **Problemas**: todo lo que `ProfileValidator` encuentra, con enlace al control afectado. Si el archivo en el disco tenía errores, también se muestran aquí.
5. **Historial**: las últimas 50 versiones guardadas, con **Restaurar**. Restaurar crea una versión nueva; no se pierde nada.

**Validación en vivo.** Mientras escribes se valida el perfil completo con el mismo `ProfileValidator` que usa el programa. Cada problema aparece **debajo del campo** que lo causa (se relaciona por el puntero JSON, por ejemplo `/pages/0/keys/1,2/onPress/path`) y en la pestaña Problemas. Con errores no se puede guardar.

**Guardar.** `Guardar perfil`, Ctrl+S o Cmd+S. Envía `PUT` con `If-Match`. Si el archivo cambió en el disco desde que lo abriste (otro programa, otra pestaña, una edición a mano), aparece un diálogo de **conflicto** con tres opciones, y reN4 no elige por ti:

- **Recargar y descartar mis cambios**: abre la versión del disco.
- **Sobrescribir con mi versión**: guarda la tuya encima.
- **Cancelar**: sigues editando.

Si el archivo tiene errores en disco, el editor muestra su última versión válida y avisa; al guardar se repara. Si no hay versión válida, muestra el texto crudo del archivo para corregirlo a mano y no lo sobrescribe.

Salir con cambios sin guardar pide confirmación, y el navegador avisa si cierras la pestaña.

**Deshacer y rehacer.** Hasta 100 pasos. Escribir seguido en el mismo campo cuenta como un solo paso (se agrupa si pasan menos de 1,5 s entre una tecla y otra). Ctrl/Cmd+Z deshace y Ctrl/Cmd+Mayús+Z o Ctrl/Cmd+Y rehace; dentro de un campo de texto esos atajos los maneja el navegador.

### Mover, copiar y borrar

Sirve igual en la réplica plana y en la 3D. Una perilla va junto con su pantalla y lo que hace al tocarla; los deslizamientos de la franja no se mueven. Las vistas previas de plantillas no se arrastran ni tienen menú.

**Arrastrar** una tecla o una perilla:

- a un lugar vacío, la **mueve**;
- sobre otra, las **intercambia**;
- con **⌥** apretada, la **copia** (sobre una ocupada, la reemplaza).

Un cartel junto al puntero dice qué va a pasar antes de soltar. **Escape** cancela. Una tecla solo va a una tecla y una perilla a una perilla.

**Entre páginas.** Dejar el puntero sobre una pestaña la abre, igual que un clic, para elegir el lugar; si se cancela, se vuelve a la página de origen. Soltar sobre la pestaña lo lleva a la misma posición o a la primera libre, sin salir de la página. Si está llena, el cartel lo dice: hay que abrirla y elegir cuál reemplazar.

**Perillas comunes a todas las páginas.**

- Mover o intercambiar entre comunes, o a un lugar vacío, cambia **todas las páginas**, y el cartel lo dice. La versión propia que una página tenga de esa perilla (o el dejarla vacía) viaja con ella.
- Si la página de destino tiene algo propio en ese lugar, lo conserva; el aviso nombra la página.
- Mezclar una común con una propia cambia **solo esta página**.
- Si en otra página esa perilla no es la común (tiene la suya o la dejó vacía), al llevar la común ahí no se mueve: sobre un lugar vacío se copia solo en esa página, sobre uno ocupado hace falta **⌥**, y la pestaña pide abrirla.
- Pegar encima de una común, o borrarla, cambia todas las páginas. Duplicarla crea una copia solo para esta página.

**Menú.** Clic derecho, ⇧F10, la tecla de menú contextual o el **⋯** del panel: copiar, pegar, duplicar, mover o copiar a otra página, cambiar la imagen o el texto, **Probar ahora** (ejecuta lo que hace al presionar, o al tocar la pantalla si la perilla no hace nada al presionarla) y borrar. Se recorre con las flechas; Escape lo cierra y el foco vuelve a donde estaba.

**Atajos** sobre lo elegido: **⌘C** copia, **⌘V** pega, **⌘D** duplica en el primer lugar libre y **⌫** borra. Actúan sobre el control enfocado si está elegido o si el foco llegó con el teclado; sin ninguno, sobre el elegido. No actúan dentro de un campo, un diálogo o un menú, ni mientras se graba un atajo. Con una parte del panel abierta solo valen sobre un control enfocado, y con el selector de imágenes abierto ⌘V siempre pega una imagen. Mientras hay algo copiado, debajo de la réplica se lee qué es, con **Olvidar**; al elegir un lugar vacío donde se puede pegar, el foco no va al buscador para que ⌘V pegue. Lo copiado se olvida al recargar el perfil o abrir otro.

Cada una de estas acciones es **un solo paso** de Deshacer, también cuando toca dos páginas. El aviso que la cuenta ofrece **Deshacer** mientras sea el último cambio. Mover o copiar no pide permitir de nuevo una acción ya permitida.

### Vista 3D

![Vista 3D del editor: teclas y perilla en uso, y los puertos con el cable conectado](editor-3d.jpg)

- **Elegir**: clic en una tecla, zona o perilla. También con Tab y Enter.
- **Girar**: arrastrar desde el cuerpo del equipo o un lugar vacío. **Acercar**: pellizcar en el trackpad, o Ctrl/Cmd y la rueda. La rueda sola desplaza la página.
- **Ver frente** y **Ver puertos** llevan la cámara a cada lado.
- Las pantallas muestran lo que estás editando, incluso los iconos animados si el navegador puede leer sus cuadros.
- Al usar el N4E, las teclas se hunden y las perillas giran en el modelo. El aro ámbar aparece solo si la página que editas es la activa.
- [Arrastrar](#mover-copiar-y-borrar) desde una tecla, perilla o zona que tenga algo lo mueve; desde el cuerpo del equipo o desde un lugar vacío, gira el modelo.

**Puertos.** Debajo de la réplica, en las dos vistas, se ve el estado de **PD**, el puerto que va a la computadora. En 3D, el cable aparece enchufado si el N4E responde, desenchufado si no, y no aparece cuando el editor no tiene señal de reN4. reN4 solo sabe si el equipo responde, no si el cable está puesto. De los tres puertos **USB 3.0** se muestra la ubicación, no si tienen algo conectado.

La vista usa [three.js](../THIRD_PARTY_NOTICES.md), incluido en reN4. Se carga al abrir la vista 3D y no consulta internet. Dibuja solo cuando algo cambia y respeta la preferencia de movimiento reducido. Si el navegador no puede mostrarla, el editor pasa a la vista plana.

### Cambiar al tocar

Puedes probar el [ejemplo de estados](../examples/profiles/estados/profile.json) con **Pegar JSON**. Las dos teclas son visuales. La primera perilla controla el volumen y el silencio del Mac.

1. Elegí una tecla, abrí **Más → Cambiar de aspecto** y pulsá **Cada vez que la aprieto**. En una perilla está en el resumen. Aparecen **Aspecto 1** y **Aspecto 2**.
2. En el resumen configurá lo que comparten los aspectos. Por ejemplo, elige la acción multimedia de reproducir o pausar.
3. En **Cambia de aspecto**, poné el texto «Reproducir» en el primero y «Pausa» en el segundo. Puedes elegir una imagen o un GIF diferente en cada uno. La réplica muestra el estado que estás editando. Cambiar de pestaña no ejecuta acciones.
4. Guarda. La primera pulsación ejecuta la acción del estado 1 y muestra el 2. La siguiente ejecuta la del 2 y vuelve al 1. Puedes añadir, duplicar, mover y quitar estados. Para eliminarlos todos usa **Volver a un solo aspecto** y confirma. Se conserva la base.

Los campos omitidos toman el valor base. El aspecto se hereda como un bloque. Si quieres personalizar una acción, elígela en el estado correspondiente. Si la base y el estado carecen de acción, la pulsación solo cambia la imagen o el título.

El ciclo cuenta pulsaciones aceptadas, incluso si después la acción falla o requiere aprobación. Una segunda pulsación ignorada porque la anterior sigue en curso conserva el estado. La reproducción iniciada desde otra app puede dejar el ejemplo desincronizado. Al recargar el perfil se vuelve al primer estado.

La pulsación larga con acción propia, los giros y las zonas con acción propia conservan el estado. Una zona sin acción propia avanza la perilla de abajo. Una perilla común mantiene su posición al cambiar de página.

### Según el sistema

En **Cambiar de aspecto**, pulsá **Según el Mac o una app** y elegí la fuente en **Cuándo cambia**. Puedes pasar de un modo a otro sin perder los dos aspectos. Si hay más de dos, elige cuáles conservar antes de pasar al modo automático.

| Fuente | Primer aspecto | Segundo aspecto |
| --- | --- | --- |
| Silencio del Mac | Con sonido | En silencio |
| Micrófono del Mac | Micrófono activo | Micrófono silenciado |
| App al frente | Fuera de foco | Al frente |
| App abierta | Cerrada | Abierta, aunque esté oculta |
| Reproducción en Música o Spotify | En pausa o cerrada | Reproduciendo |

En las opciones de app pulsa **Elegir una app**. La lista de instaladas se consulta con tu aceptación. Música y Spotify pueden pedir permiso de Automatización de macOS cuando están abiertos.

Para probar el silencio, elegí **Si el Mac está en silencio**, configurá en el resumen la acción de silenciar y pon un icono distinto en **Con sonido** y **En silencio**. Guarda y cambia el silencio desde el teclado del Mac. La tecla del N4E debe cambiar sin que la toques. Comprueba después que la pulsación en el equipo también lo cambia.

Los botones del editor previsualizan cada aspecto. En el equipo, una pulsación ejecuta la acción que corresponda a la lectura actual. La base se usa hasta recibir la primera lectura. Si se pierde una lectura se conserva la anterior. El foco sigue los avisos de macOS. Las demás fuentes se comprueban cada dos segundos y tras ejecutar una acción correctamente. Solo se consultan las fuentes visibles con la botonera conectada y alguna pantalla despierta.

### GIF de GIPHY

En **Imagen → Fuentes en internet** (o con **Conectar GIPHY**, junto a sus resultados), pegá una [clave de API](https://developers.giphy.com/dashboard/) o usá **Elegir archivo .key…** con un archivo de texto que contenga solo la clave, y pulsá **Guardar y activar**. Se guarda en el Llavero de macOS para el usuario actual de reN4; el texto del campo se conserva. Después buscá como cualquier otra imagen. **Desactivar y borrar clave** pide confirmación, detiene la reproducción en línea y elimina la clave.

Al elegir un GIF, reN4 lo descarga y lo copia al perfil: el aviso de abajo dice «Descargando el GIF…» y permite **Cancelar**. Si elegís otro, gana el último. Si falla, pulsá **Reintentar**. La tecla o la zona conserva su imagen hasta que la copia esté lista. Guardá el perfil para conservar la asignación. Desactivar GIPHY no borra estas copias. Si una tecla todavía usa una referencia en línea, pulsá **Guardar GIF en el perfil** y guardá los cambios. GIPHY recibe las búsquedas, consultas y descargas. Su [guía de integración](https://developers.giphy.com/docs/api/) prohíbe almacenar copias. Tené en cuenta que los archivos locales viajan con el perfil al exportarlo como paquete.

### GIF en teclas y zonas

Elegí una tecla, una zona o una perilla y abrí **Imagen**. El filtro **GIF** muestra sin conexión los GIF y WebP animados del perfil y de todos los packs instalados; para sumar uno, subilo o arrastralo.

Al elegir un GIF del perfil se reutiliza el archivo. Si viene de un pack, se copia al perfil para que siga disponible aunque desinstales el pack. Guarda el perfil después de elegirlo.

El motor conserva el archivo original y adapta cada cuadro a la tecla (112 × 112) o la zona (176 × 112) según el ajuste de imagen elegido. Puedes limitar la reproducción entre 1 y 30 cuadros por segundo. El valor inicial es 15. Los clips muy cortos pueden reproducirse más despacio para respetar ese límite.

Para animaciones largas se seleccionan hasta 300 cuadros distribuidos a lo largo del clip. Si reconstruir los cuadros parciales exige demasiado trabajo, la reproducción puede quedar recortada. Con más de 4096 cuadros de origen se muestra solo el primero. Se mantienen los límites de entrada de 32 MB y 4096 × 4096 píxeles.

Las diez teclas y las cuatro zonas comparten un presupuesto de 60 actualizaciones de animación por segundo. Si coinciden muchos cuadros, el motor da prioridad a las superficies que llevan más tiempo esperando y descarta cuadros atrasados. El dibujo inicial y los indicadores de nivel se cuentan aparte.

**Prueba con el N4E**

1. Asigna un GIF en bucle a una tecla y a la perilla de volumen. Verifica que ambos se muevan y que la zona recupere su animación tras mostrar el nivel durante un segundo y medio.
2. Asigna a otra tecla un GIF de una sola reproducción y espera a que termine.
3. Deja que todas las pantallas del Mac entren en reposo sin desconectar la botonera. El motor comprueba su estado cada dos segundos. Al despertar, los bucles deben continuar y la otra tecla debe conservar el último cuadro.
4. Con varias animaciones simultáneas, comprueba que también se actualice la última zona y que la botonera siga respondiendo al giro y al cambio de página.

### Aprobaciones

Las acciones que ejecutan programas, comandos, atajos de teclado o texto no se ejecutan solas. La pestaña **Aprobaciones** del perfil lista las pendientes, cada una con un resumen legible:

- qué hace (por ejemplo, "Ejecuta el programa `/usr/bin/env` con 4 argumentos");
- los argumentos, la carpeta de trabajo y el tiempo límite, con las variables ya resueltas;
- de qué control y página es.

Con **Aprobar esta acción** o **Revocar aprobación** se decide. Una aprobación vale solo para el contenido exacto de la acción y para tu usuario: si la cambias, hay que aprobarla otra vez. **Ver en la réplica** lleva al control.

## Calidad

Ver la [revisión de interfaz y accesibilidad](revision-editor.md) con las pruebas de teclado y las mejoras priorizadas.

- Todo el texto está en español.
- Se maneja con teclado: enlace "Saltar al contenido", foco visible, diálogos que reciben el foco al abrirse y se cierran con Escape, estados con `aria-pressed`, `aria-selected` y `role="alert"`.
- Tema **claro u oscuro** según el sistema (`prefers-color-scheme`), con contraste suficiente.
- Sin estilos en línea ni scripts en línea (la política de seguridad solo permite `style-src 'self'`): los colores de las vistas previas van en atributos SVG. El JavaScript propio está en archivos de `wwwroot/js/`: `shortcuts.js` (atajos, foco y diálogos modales), `images.js` (arrastrar, pegar y teclas del selector de imágenes), `controls.js` (arrastrar teclas, perillas y pestañas, clic derecho y sus atajos; las reglas están en C#), `drop-guard.js` (que un archivo soltado no saque al navegador del editor) y los de la vista 3D y el tema. Al abrir un diálogo se suspenden los atajos del editor.

## Cómo está hecho

- La lógica sin interfaz vive en `src/ReN4.Web/Editing` (estado inmutable con deshacer, ediciones del perfil, correspondencia entre punteros JSON y controles, vista previa), `Api` (cliente que nunca lanza: devuelve un resultado con el estado) y `Live` (WebSocket con reconexión). Es lo que prueba `tests/ReN4.Web.Tests`, sin navegador.
- Los componentes están en `Components`, `Layout` y `Pages`. Se comparten por un valor en cascada (`EditorContext`).
- El host sirve los archivos del editor con los recursos web estáticos de .NET y el middleware de Blazor WebAssembly. Sin huellas en los nombres de archivo, para no necesitar un `importmap` en línea.
