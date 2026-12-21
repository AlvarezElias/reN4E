# Protocolo del MiraBox N4E, verificado

Equipo: **MiraBox N4E**, USB `6603:1007`, firmware **`V3.293N4E.01.007`**, macOS 27.2 en Apple Silicon.
Verificado el 2026-12-03 con `ren4-probe`. Captura de eventos: [`tools/ReN4.Probe/captures/n4e-01.007-session.jsonl`](../tools/ReN4.Probe/captures/n4e-01.007-session.jsonl).

Lo que no figura como verificado proviene de las fuentes de [investigacion.md](investigacion.md).

## USB

| Interfaz | Uso | Reportes entrada/salida | Rol |
|---|---|---|---|
| `0xFFA0` / `0x01` | Propietaria | 512 / 1024 | Pantallas, teclas, perillas y franja. **La única que se abre** |
| `0x0001` / `0x06` | Teclado | 8 / 1 | Sin uso. Abrirla pediría permiso de "Monitoreo de entrada" |

- Se abre con IOKit, **sin acceso exclusivo**. macOS no pidió ningún permiso.
- El firmware se lee con el reporte de característica 1: `V3.293N4E.01.007` (17 bytes, ASCII terminado en cero).
- Salida: report ID 0 y 1024 bytes de carga útil. En macOS, `IOHIDDeviceSetReport` recibe los 1024 bytes sin el byte de ID.

## Comandos

Cada comando empieza con `CRT\0\0` y se rellena con ceros hasta 1024 bytes. Ver [`N4Protocol.cs`](../src/ReN4.Device/Protocol/N4Protocol.cs).

| Comando | Bytes tras `CRT\0\0` | Verificado |
|---|---|---|
| Activar | `DIS` | Sí |
| Brillo | `LIG 00 00 <0-100>` | Sí (60 %) |
| Imagen | `BAT <len u32 BE> <slot>` + datos JPEG en paquetes de 1024 sin prefijo | Sí |
| Aplicar | `STP` | Sí |
| Señal de vida | `CONNECT`, cada 8 s | Sí, sesión de 20 min estable |
| Devolver el panel | `CLE 00 00 'D' 'C'` | Sí, como parte de la reconexión |
| Limpiar | `CLE 00 00 00 <slot / FF>` | Sin probar aparte |
| Apagar pantalla | `HAN` | **Sin probar** |

**Conexión** (secuencia de FreeDock): señal de vida → 10 paquetes en blanco + `STP` (vacía una carga interrumpida) → devolver el panel → 1 s → señal de vida, activar y brillo → 0,5 s. Funcionó en 20 de 20 ciclos, en 1,53 s cada uno.

## Imágenes

JPEG **rotado 180°**, máximo 10 240 bytes. Patrones numerados con bordes de colores: todos visibles en su lugar, sin recortes.

| Superficie | Slots | Tamaño |
|---|---|---|
| Teclas fila 1, izquierda → derecha | 11, 12, 13, 14, 15 | 112×112 |
| Teclas fila 2, izquierda → derecha | 6, 7, 8, 9, 10 | 112×112 |
| Zonas de la franja, izquierda → derecha | 1, 2, 3, 4 | 176×112 |

La franja continua (`BAT` slot 4 o `BGPIC`) **no aplica**: según `opendeck-akp05` requiere el firmware `02.014` o posterior.

## Entradas

Control en el byte 9 del reporte y estado en el byte 10. Ningún evento desconocido en la captura.

| Control | IDs | Eventos verificados |
|---|---|---|
| Teclas fila 1 | `0x01`–`0x05` | Presionar (`01`) **y** soltar (`00`) → **admite pulsación larga** |
| Teclas fila 2 | `0x06`–`0x0A` | Presionar y soltar |
| Zonas 1–4 | `0x40`–`0x43` | **Solo soltar** (`00`) → sin pulsación larga |
| Perilla 1: presionar / izq. / der. | `0x37` / `0xA0` / `0xA1` | Presionar: **solo `01`, sin soltar**. Giro: un evento por clic |
| Perilla 2 | `0x35` / `0x50` / `0x51` | Igual |
| Perilla 3 | `0x33` / `0x90` / `0x91` | Igual |
| Perilla 4 | `0x36` / `0x70` / `0x71` | Igual |
| Deslizar izq. / der. | `0x38` / `0x39` | No apareció en la captura inicial; el cambio de página al deslizar se verificó en uso (T10, 2026-12-07) |

Consecuencias para el diseño:

- Pulsación larga y doble pulsación solo en las 10 teclas.
- Presionar una perilla o tocar una zona es un evento único, sin estado "mantenido".
- Los giros rápidos llegan como muchos eventos seguidos; el motor debe agruparlos o limitarlos (por ejemplo, el volumen).

## Rendimiento medido

| Medición | Resultado |
|---|---|
| 10 teclas por cuadro (JPEG ~2,2 KB) | **63 cuadros/s**, 15,8 ms por cuadro |
| 1 tecla por cuadro | ~600 actualizaciones/s |
| CPU enviando sin pausa | ~20 % de un núcleo |
| Codificar un JPEG 112×112 (ImageIO) | 0,27 ms |

## Pendiente

- Deslizar la franja.
- `HAN` y despertar con `DIS`; suspensión del Mac; desconectar el cable con `ren4` activo.
- Que StreamDock recupere el equipo después de usar `ren4`.
