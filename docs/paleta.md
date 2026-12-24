# T35 · Paleta de colores del editor

24 de diciembre de 2026. Preparada con `ren4-ux` y `ren4-motion`. **El usuario eligió la A y pidió poder alternar:** las tres quedaron como temas del editor, con Lima al empezar.

**Para comparar:** [paleta/comparar.html](paleta/comparar.html). Se abre en el navegador, sin internet. Muestra siete pantallas reales del editor con la paleta actual y las tres propuestas.

**Recomendada: A, Lima.**

## Qué problema tiene la actual

El usuario dijo que los colores son genéricos, que no hay contrastes notorios, que todo se ve igual y que no se resalta lo que tiene que resaltarse. Las capturas y las mediciones, en modo oscuro, lo confirman:

| Problema | Evidencia |
|---|---|
| **Todo está en el mismo plano.** | El panel contrasta 1,11:1 con el fondo y los controles, 1,14:1 con el panel. La réplica plana se pierde dentro de su tarjeta. Solo separan los contornos, y son todos iguales. |
| **El azul significa cinco cosas:** elegido, acción principal, enlace, foco y sección abierta. | Al editar un texto, la tecla elegida y el campo tienen el mismo anillo (`app.css`, `--focus` en `.tile.selected`). |
| **El ámbar significa cuatro:** permiso, sin guardar, aviso y tecla en uso. | «2 por aprobar» y «Cambios sin guardar» se ven idénticos. |
| **El rojo aparece sin que haya un error.** | «Eliminar» en cada perfil y «Equipo sin conexión», aunque se puede seguir editando. |
| **Demasiados botones principales.** | Perfiles muestra «Nuevo perfil» y un «Editar» lleno por cada perfil. |
| **La selección compite con los iconos.** | Los de VS Code, Ventanas y Sonido son azules. En 3D el marco elegido contrasta 3,3:1 con el equipo, menos que el icono de VS Code (4,4:1). |
| **Las insignias de las teclas no tienen estilo.** | `TileBadges.razor` usa la clase `mini`, que no existe en `app.css`. El «!» de error sale como texto suelto. |
| **En 3D, el fondo es la superficie grande más clara de la pantalla.** | Atrae la vista y separa peor el equipo negro que un fondo oscuro. |
| **En 3D, «en uso» reemplaza a «elegida».** | `highlight()` en `deck3d.js` elige un color o el otro. |

## Qué comparten las tres propuestas

Cambiar solo los tonos no alcanza: también cambia para qué se usa cada color.

| Qué | Cómo se muestra |
|---|---|
| **Elegido** | Anillo con separación negra en la réplica. Fondo teñido y barra o contorno en el resto. Nunca un relleno lleno. |
| **Acción principal** | El único botón lleno. «Editar» pasa a secundario. |
| **Sin guardar** | Etiqueta llena, al lado del nombre del perfil. |
| **Permiso** | Violeta, con candado. |
| **Error** | Rojo rosado, con «!» en un círculo. Solo para fallas; «Eliminar» se pone rojo al pasar el puntero. |
| **En uso y conectado** | Color propio. En una tecla, marco interior. |
| **Desconectado** | Punto hueco y texto, sin rojo. |
| **Foco del teclado** | Anillo blanco (celeste en B), distinto del de selección. |

La réplica conserva sus colores en modo claro, porque el equipo siempre es negro. Hoy, en claro, la selección contrasta 2,7:1 con la réplica plana y no llega al mínimo de 3:1.

## Las propuestas

| | A · Lima | B · Medianoche | C · Brasa |
|---|---|---|---|
| **Idea** | Grises neutros y un solo color fuerte | Azul para actuar, blanco para lo elegido | Grises cálidos y naranja |
| **A favor** | Ningún icono de la muestra usa ese tono. Es la que más destaca la acción principal. | Es la más parecida a la actual. Selección y acción no se confunden. | Es la más acogedora. |
| **En contra** | Tiene más personalidad: puede no gustar. Los enlaces también son lima, aunque más pálidos. | «Guardar» resalta menos y sigue entre iconos azules. | El naranja se acerca al icono de Claude y al color de error. |

### Colores en modo oscuro

| Rol | Actual | A | B | C |
|---|---|---|---|---|
| Fondo | `#15171c` | `#0b0c0d` | `#060a13` | `#0f0c0a` |
| Panel | `#1e2128` | `#1d2022` | `#152036` | `#25201b` |
| Control | `#272b34` | `#2d3134` | `#24324e` | `#393027` |
| Texto | `#e8eaee` | `#f4f6f5` | `#f3f7ff` | `#fcf7f1` |
| Elegido | `#8ab6ff` | `#c8f23c` | `#ffffff` | `#ff8b3d` |
| Acción principal | `#6ea3ff` | `#c8f23c` | `#3565ff` | `#ff8b3d` |
| Sin guardar | `#f3bd5c` | `#ff9f45` | `#ffc247` | `#ffdb4d` |
| Permiso | `#f3bd5c` | `#ab8cff` | `#dba2ff` | `#c9aeff` |
| Error | `#ff8c85` | `#ff6b8b` | `#ff7080` | `#ff6b93` |
| En uso y conectado | `#ffb000` / `#67d68d` | `#45d6f5` | `#3fe08f` | `#4be3bb` |

Todos los colores, también los del modo claro, están en [themes.css](../src/ReN4.Web/wwwroot/css/themes.css). Las reglas comunes están en [app.css](../src/ReN4.Web/wwwroot/css/app.css).

### Contrastes medidos

WCAG 2.1 AA pide 4,5:1 para texto y 3:1 para bordes de campos y marcas. **Las tres cumplen en los pares medidos**, en ambos modos.

| Par | A oscuro | B oscuro | C oscuro | A claro | B claro | C claro |
|---|---|---|---|---|---|---|
| Texto / panel | 15,1 | 15,1 | 15,2 | 18,0 | 18,2 | 17,4 |
| Texto secundario / control resaltado (peor caso) | 5,2 | 5,2 | 5,4 | 5,8 | 5,8 | 5,8 |
| Enlace / control | 11,0 | 6,5 | 8,0 | 7,1 | 6,6 | 6,3 |
| Texto del botón principal | 13,5 | 4,7 | 8,0 | 13,4 | 6,4 | 6,1 |
| Botón principal / fondo | 15,1 | 4,2 | 8,4 | 13,4 | 5,2 | 5,0 |
| Anillo de elegido / réplica plana | 15,1 | 19,8 | 8,4 | 15,1 | 19,8 | 8,4 |
| Texto de «sin guardar» | 9,2 | 11,8 | 13,9 | 6,3 | 6,7 | 7,0 |
| Texto de permiso | 6,1 | 7,0 | 7,2 | 6,2 | 5,9 | 6,0 |
| Error / panel | 6,0 | 6,1 | 6,0 | 6,9 | 6,9 | 6,8 |
| Borde de campo / panel | 4,5 | 5,0 | 4,8 | 4,2 | 4,3 | 4,3 |

- **Selección en 3D contra el equipo**, medida en las capturas: actual 3,3; A 6,9; B 7,9; C 4,8.
- **Planos en oscuro:** panel sobre fondo, de 1,20 a 1,22 (hoy 1,11). Control sobre panel, de 1,25 a 1,27 (hoy 1,14). `ren4-ux` pedía 1,25 en todos: el primero queda apenas debajo.

### Daltonismo

Distancia mínima entre elegido, sin guardar, permiso, error y en uso (OKLab × 100; cuanto más alta, más distintos). `ren4-ux` propuso 15 con visión normal y 8 con daltonismo simulado.

| Modo oscuro | A | B | C |
|---|---|---|---|
| Visión normal | 16 | 19 | **14** |
| Deuteranopía | 11 | **7** | 10 |
| Protanopía | 16 | **7** | 13 |

A es la única que llega en los tres casos. **En modo claro ninguna llega:** «sin guardar» y error bajan a 2 en A y B con deuteranopía. Hoy, aviso y error dan 0,7. Por eso cada estado lleva además una forma y un texto.

## Por qué A

1. Lo elegido y lo que hay que apretar se encuentran enseguida, porque ese tono no aparece en los iconos de la muestra.
2. Los grises neutros no tiñen las imágenes del usuario, que son las que tienen que verse bien.
3. Es la que mejor se distingue con daltonismo en modo oscuro.

Si el lima resulta demasiado, la alternativa es B.

## Agregar un tema

1. Copiar un bloque de `themes.css`, con otro `data-theme`, y cambiar los colores.
2. Agregarlo a `Theme.All`, en `Services/Theme.cs`.
3. Correr los tests: `ThemeTests` mide los contrastes y avisa si falta un color.

## Etapas para aplicarla

Cada una se integra y se prueba por separado.

### Etapa 1 · Colores, roles y temas

Hecha. En `themes.css`: reemplazar los colores generales por un color para cada rol, en oscuro y claro, con colores fijos para la réplica.

- [x] Un test calcula los contrastes desde `themes.css` y falla si uno baja del mínimo.
- [x] El tema se elige en la barra, cambia al instante también en 3D y el navegador lo recuerda.
- [x] Permiso, sin guardar, aviso y en uso no comparten color de rol, salvo aviso y sin guardar.
- [ ] El foco y la selección se distinguen en una captura en grises.

### Etapa 2 · Jerarquía

Hecha en su mayor parte. En `app.css` y los componentes: un solo botón lleno por pantalla, rellenos en vez de contornos, insignias y candado dibujados en SVG en lugar del emoji.

- [x] En Perfiles, el único botón lleno es «Nuevo perfil».
- [ ] No hay rojo si no hay un error o una confirmación de borrado.
- [x] Con errores, «Guardar perfil» deja de estar lleno.
- [ ] Una tecla elegida, en uso, con permiso pendiente y con error muestra las cuatro marcas.

### Etapa 3 · Réplica 3D

En `deck3d.js`: coincide con la etapa 7 del [rediseño](rediseno.md), que ya pide mostrar elegida y en uso a la vez.

- [x] El marco se ve del color pedido, sin el ajuste de luz de la escena.
- [ ] Una tecla elegida y en uso muestra las dos marcas. Ya se probó en teclas; falta en zonas y perillas.
- [x] El fondo de la escena no es más claro que el panel que lo rodea, salvo un degradado suave.
- [ ] La marca de uso aparece al instante y se apaga en 140 ms. Con movimiento reducido, sin transición.

### Etapa 4 · Revisión en pantalla

- [ ] Todas las pantallas en oscuro y claro, a 1350, 1024, 600 y 390 px, incluidos diálogos, avisos, Plantillas e Historial.
- [ ] Safari, zoom al 200 % y pantalla Retina.
- [ ] Con el N4E y el usuario: comparar la marca de uso con lo que hace el equipo.

## Cómo se midió y qué falta

- Editor de esta rama con `REN4_HOME` temporal y sin equipo, en Chrome a 1350 × 900. Las propuestas se aplicaron como estilos agregados en el navegador.
- «Activo en el equipo» y la tecla en uso están **simulados** en las capturas.
- El daltonismo se simuló con las matrices de Machado.
- No se probaron las propuestas en diálogos, avisos, Plantillas, Historial, pantallas angostas, Safari ni con el N4E.
