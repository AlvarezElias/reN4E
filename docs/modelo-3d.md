# Modelo 3D del N4E

![Modelo 3D del N4E con el perfil Escritorio en sus pantallas](modelo-3d.jpg)

El modelo se genera con un script de Blender, [tools/modelo3d/n4e.py](../tools/modelo3d/n4e.py), y se guarda como [n4e.glb](../src/ReN4.Web/wwwroot/models/n4e.glb), dentro del editor, que lo muestra como [vista 3D](editor.md#vista-3d).

El 2026-12-23 se buscó un modelo existente. Solo aparecieron accesorios para imprimir (fundas, bases y soportes), ninguno con el cuerpo del equipo. Este se hizo desde cero.

## Generar

Con Blender 4.4:

```bash
/Applications/Blender.app/Contents/MacOS/Blender --background --factory-startup --python-exit-code 1 --python tools/modelo3d/n4e.py -- --glb src/ReN4.Web/wwwroot/models/n4e.glb
```

Para obtener una imagen, agrega `--render salida.png --view hero` (también `front`, `side`, `back` o `ports`). `--tiles carpeta` pone imágenes en las pantallas: `key_1_1.png` a `key_2_5.png` y `zone_1.png` a `zone_4.png`.

## Medidas

Salen de seis fotos del equipo con una cinta métrica. Se resolvieron a la vez la posición de cada cámara y las medidas del equipo. En las fotos de frente, los puntos del panel quedan casi todos a menos de 5 píxeles, en imágenes de 2576 píxeles de lado. La foto de atrás ajusta peor, con hasta 25 píxeles de error en las esquinas de la base.

| Parte | Medida |
|---|---|
| Panel | 13,3 × 12,05 cm, 1,9 cm de espesor, inclinado 48° |
| Teclas | 1,9 × 1,96 cm, cada 2,23 cm; filas a 2,28 cm |
| Pantalla táctil visible | 10,6 × 1,66 cm |
| Perillas | 1,2 cm de diámetro, 1,45 cm de alto, cada 2,88 cm |
| Base | 13,1 × 9 cm, 1,7 cm de alto |

Son estimaciones, no medidas de calibre. El ancho de 13,3 cm se leyó en la cinta y fija la escala de todo lo demás.

## Nodos

El GLB está en metros, con el eje Y hacia arriba. El panel y sus controles cuelgan de `Panel`.

| Nodo | Uso |
|---|---|
| `Key_<fila>_<columna>` | Tapa de la tecla. Se hunde sobre su eje Y local. |
| `KeyScreen_<fila>_<columna>` | Pantalla de la tecla, con UV de 0 a 1. Queda fija al presionar, como en el equipo. |
| `ZoneScreen_<1–4>` | Zona de la pantalla táctil, con UV de 0 a 1. |
| `Knob_<1–4>` | Perilla. Gira y se hunde sobre su eje Y local. |
| `KnobCollar_<1–4>` | Aro fijo al pie de la perilla. El editor lo ilumina. |
| `Port_PD` | Puerto USB-C que va a la computadora. Recibe la energía y las imágenes. |
| `Port_USB3_C`, `Port_USB3_A1`, `Port_USB3_A2` | Concentrador USB 3.0: un USB-C y dos USB-A. |
| `Label_PD`, `Mark_PD`, `Label_USB3`, `Mark_USB3` | Textos y líneas impresos en la base. |
| `Cable_PD` | Cable a la computadora. Se desenchufa sobre su eje Z local. |

Mirando el equipo desde atrás, PD es el puerto de la derecha. Un test comprueba que el GLB tenga todos los nodos que usa el editor.

Las pantallas comparten el material `Screen`: para mostrar imágenes distintas hay que clonarlo en cada una.

## Diferencias con el equipo

- No lleva el logotipo de MiraBox ni los textos de la parte trasera del panel.
- La pantalla de cada tecla está más cerca de la superficie que en el equipo real, para que la imagen no se recorte al mirarla de costado.
- El interior de los puertos está simplificado. El cable es genérico.
