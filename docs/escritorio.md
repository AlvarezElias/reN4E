# Plantilla Escritorio

En **Plantillas**, elige **Escritorio** y pulsa **Crear perfil y editar**. Se crea una copia editable. También puedes importar [escritorio.ren4](../examples/escritorio.ren4). Revisa en **Aprobaciones** el enlace de Claude Code y el control del micrófono antes de usarlos. Activa el perfil en la botonera.

![Vista del editor con las nueve teclas y las perillas](../examples/escritorio.png)

## Inicio

| Fila | 1 | 2 | 3 | 4 | 5 |
| --- | --- | --- | --- | --- | --- |
| Superior | VS Code | Claude Code | ChatGPT | Música | Spotify |
| Inferior | Mission Control | Sonido | Micrófono | Contraseñas | Libre |

- **VS Code** abre o enfoca la app. Cuando está al frente, cada pulsación recorre las ventanas estándar sin minimizar. Para probarlo, abre tres ventanas y habilita Accesibilidad para reN4 o la terminal desde la que lo ejecutas.
- **Claude Code** usa `claude://code/new` para abrir la pantalla de nueva sesión de Code en Claude Desktop. No envía instrucciones ni elige un proyecto.
- **ChatGPT** apunta a `/Applications/ChatGPT.app`. **Spotify** usa la app web instalada en `~/Applications/Spotify.app`. Si tienes la versión nativa de Spotify, elígela desde la lista de apps.
- **Ventanas** abre Mission Control. **Contraseñas** abre la aplicación de Apple. El perfil no contiene contraseñas.
- **Sonido** y **Micrófono** muestran en rojo el silencio de la salida y de la entrada predeterminadas, respectivamente. El micrófono requiere un dispositivo con control de silencio. Si una app usa otro micrófono, ese dispositivo queda fuera del control de esta tecla. Para editar una acción compartida entre estados, selecciona **Base**.

## Controles de las tres páginas

1. La primera perilla cambia el volumen y al pulsarla alterna el silencio de salida.
2. La segunda ajusta el brillo de la pantalla del Mac.
3. La tercera queda libre.
4. La cuarta recorre las tres páginas en ambos sentidos y al pulsarla vuelve al inicio. También puedes deslizar el dedo por la franja.

Las páginas 2 y 3 empiezan vacías. El [JSON editable](../examples/profiles/escritorio/profile.json) necesita sus imágenes en la carpeta `assets`. El paquete ya las incluye.
