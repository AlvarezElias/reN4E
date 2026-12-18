using System.Text;
using ReN4.Core.Actions;
using ReN4.Core.Model;
using ReN4.Core.Validation;

namespace ReN4.Core.Assistant;

/// <summary>
/// The guide a person pastes into any chat so the assistant can write a profile reN4 imports on the first try.
/// <c>docs/guia-para-ia.md</c> is the output of <see cref="Build"/>; a test fails when the file drifts.
/// </summary>
public static class AssistantGuide
{
    /// <summary>A complete profile that imports without problems. A test imports it.</summary>
    public const string FullExample = """
        {
          "schemaVersion": 1,
          "id": "reuniones",
          "name": "Reuniones",
          "activateWhen": { "apps": ["us.zoom.xos"] },
          "variables": { "actas": "~/Documents/Actas" },
          "knobs": {
            "4": {
              "title": "Páginas",
              "onRotateLeft": { "type": "page.previous" },
              "onRotateRight": { "type": "page.next" }
            }
          },
          "pages": [
            {
              "id": "llamada",
              "name": "Llamada",
              "keys": {
                "1,1": {
                  "title": "Micrófono",
                  "style": { "background": "#B3261E", "titleColor": "#FFFFFF" },
                  "onPress": { "type": "hotkey", "keys": "cmd+shift+a" }
                },
                "1,2": { "title": "Cámara", "onPress": { "type": "hotkey", "keys": "cmd+shift+v" } },
                "1,5": {
                  "title": "Salir",
                  "style": { "background": { "from": "#7A0C0C", "to": "#B3261E" }, "titleColor": "#FFFFFF" },
                  "onPress": { "type": "hotkey", "keys": "cmd+w" }
                },
                "2,1": { "title": "Actas", "onPress": { "type": "file.open", "path": "${actas}" } },
                "2,5": { "title": "Apps", "onPress": { "type": "page.goto", "page": "apps" } }
              },
              "knobs": {
                "1": {
                  "title": "Volumen",
                  "onRotateLeft": { "type": "audio.volume", "step": -5 },
                  "onRotateRight": { "type": "audio.volume", "step": 5 },
                  "onPress": { "type": "audio.mute", "mode": "toggle" }
                },
                "2": {
                  "title": "Brillo",
                  "onRotateLeft": { "type": "device.brightness", "step": -10 },
                  "onRotateRight": { "type": "device.brightness", "step": 10 }
                }
              }
            },
            {
              "id": "apps",
              "name": "Apps",
              "keys": {
                "1,1": { "title": "Zoom", "onPress": { "type": "app.open", "bundleId": "us.zoom.xos" } },
                "1,2": { "title": "Notas", "onPress": { "type": "app.open", "bundleId": "com.apple.Notes" } },
                "2,1": { "title": "Volver", "onPress": { "type": "page.goto", "page": "llamada" } }
              }
            }
          ]
        }
        """;

    public static string Build()
    {
        var layout = PanelLayout.N4;
        var keys = layout.Rows * layout.Columns;
        var sb = new StringBuilder();

        sb.AppendLine("# Guía para configurar un MiraBox N4E con reN4");
        sb.AppendLine();
        sb.AppendLine("Esta guía es para ti, asistente. Una persona quiere configurar su MiraBox N4E (un panel con teclas, perillas y una franja táctil) con reN4, un programa para macOS. Tu trabajo: responder con un perfil en JSON que reN4 importe sin errores. Lee la guía entera antes de responder.");
        sb.AppendLine();

        sb.AppendLine("## Cómo responder");
        sb.AppendLine();
        sb.AppendLine("1. Responde con **un solo bloque de código** ` ```json ` que contenga el resultado: un perfil (un objeto), una lista de perfiles (`[ {...}, {...} ]`) o `{ \"profiles\": [ ... ] }`. Fuera del bloque, como mucho unas líneas para la persona.");
        sb.AppendLine("2. Si te falta un dato que no puedes saber (el `bundleId` de una app que no conoces con certeza, la ruta de una carpeta, el nombre de un Atajo de Apple), **pregunta antes de responder**. No lo inventes.");
        sb.AppendLine("3. Los `id` (de perfil y de página) usan solo minúsculas, números, guion y guion bajo, máximo 64 caracteres: `reuniones`, `edicion-video`.");
        sb.AppendLine("4. No pongas imágenes: no puedes crearlas. Cada tecla se identifica con `title` (corto, una o dos palabras) y `style.background`. No uses `icon`: el archivo no existiría y el perfil no se importaría. La persona agrega los iconos después, en el editor.");
        sb.AppendLine("5. Nunca escribas contraseñas, tokens ni claves en el JSON.");
        sb.AppendLine("6. Si la persona pega errores de reN4, corrige solo eso y responde otra vez con el JSON completo.");
        sb.AppendLine("7. Si pide algo que no está en el catálogo de acciones, no inventes un tipo de acción: dilo y propone la alternativa más cercana (un atajo de teclado, un Atajo de Apple, un comando).");
        sb.AppendLine();

        sb.AppendLine("## El equipo");
        sb.AppendLine();
        sb.AppendLine($"El N4E tiene {keys} teclas ({layout.Rows} filas por {layout.Columns} columnas), una franja táctil con {layout.Zones} zonas y {layout.Knobs} perillas que giran y se presionan. De arriba abajo:");
        sb.AppendLine();
        sb.AppendLine("```text");
        for (var row = 1; row <= layout.Rows; row++)
        {
            sb.AppendLine("  " + string.Join("  ", Enumerable.Range(1, layout.Columns).Select(c => $"[{row},{c}]")) + (row == 1 ? "    <- fila 1 (arriba)" : "    <- fila " + row));
        }

        sb.AppendLine("  " + string.Join("  ", Enumerable.Range(1, layout.Zones).Select(z => $"(zona {z})")) + "    <- franja táctil");
        sb.AppendLine("  " + string.Join("  ", Enumerable.Range(1, layout.Knobs).Select(k => $"(perilla {k})")) + "  <- perillas");
        sb.AppendLine("```");
        sb.AppendLine();
        sb.AppendLine($"- **Teclas:** clave `\"fila,columna\"`, las dos desde 1. La fila 1 es la de arriba y la columna 1 la de la izquierda: `\"1,1\"` es la esquina superior izquierda y `\"{layout.Rows},{layout.Columns}\"` la inferior derecha. Fuera de 1 a {layout.Rows} filas y 1 a {layout.Columns} columnas no existen. Eventos: `onPress` (al presionar), `onRelease` (al soltar) y `onLongPress` (pulsación larga). Normalmente basta `onPress`.");
        sb.AppendLine($"- **Perillas:** clave `\"1\"` a `\"{layout.Knobs}\"`, de izquierda a derecha (la 1 es la de la izquierda). Eventos: `onRotateLeft` y `onRotateRight` (se ejecutan una vez por cada paso de giro) y `onPress` (presionarla).");
        sb.AppendLine($"- **Zonas:** clave `\"1\"` a `\"{layout.Zones}\"`, de izquierda a derecha, dentro de `strip.zones`. La zona N está justo encima de la perilla N y **muestra el `title` de esa perilla**. Evento: `onTap`. Si una zona no tiene `onTap`, tocarla hace lo mismo que presionar su perilla. Además la franja tiene `onSwipeLeft` y `onSwipeRight` (deslizar).");
        sb.AppendLine();

        sb.AppendLine("## Formato del perfil");
        sb.AppendLine();
        sb.AppendLine("- Perfil: `schemaVersion` (siempre 1), `id`, `name`, `pages` (al menos una) y, opcionales, `activateWhen`, `variables`, `knobs` y `strip`.");
        sb.AppendLine("- Página: `id` (único dentro del perfil), `name` y, opcionales, `keys`, `knobs` y `strip`. Las teclas, perillas y zonas que no definas quedan vacías.");
        sb.AppendLine("- Tecla: `title`, `style`, `onPress`, `onRelease`, `onLongPress`. Perilla: `title`, `onRotateLeft`, `onRotateRight`, `onPress`. Zona: `onTap`. Cada evento lleva **una** acción.");
        sb.AppendLine("- **Estados al tocar**. Una tecla o perilla admite `states` con al menos dos objetos. Cada uno puede cambiar `title`, `style`, `icon` y `onPress`. Los campos omitidos heredan el valor del control. Una pulsación corta ejecuta la acción visible y avanza en ciclo desde el primer estado. El cambio es local y no consulta el estado del sistema.");
        sb.AppendLine("- **Estados según el sistema**. Para seguir una lectura real, añade `stateSource` junto a `states` y usa exactamente dos estados, primero inactivo y luego activo. El campo `type` de la fuente admite `audio.muted` o `microphone.muted` sin app, `app.running` o `app.frontmost` con `bundleId`, y `media.playing` con `bundleId` igual a `com.apple.Music` o `com.spotify.client`. Estas dos apps pueden pedir permiso de Automatización. La pulsación ejecuta la acción visible y solo cambia el aspecto cuando cambia la lectura.");
        sb.AppendLine("- `style` (solo en teclas): `background` (color `#RRGGBB` o `{ \"from\": \"#RRGGBB\", \"to\": \"#RRGGBB\" }`), `titleColor` (`#RRGGBB`), `titleSize` (6 a 72), `titlePosition` (`top`, `middle` o `bottom`) y `showTitle` (`false` oculta el título).");
        sb.AppendLine("- `activateWhen.apps`: lista de `bundleId`; el perfil se activa solo cuando una de esas apps está al frente. Usa un `bundleId` solo si lo conoces con certeza (`com.apple.Safari`, `com.apple.finder`, `com.apple.Notes`, `com.apple.Music`, `com.spotify.client`, `com.microsoft.VSCode`, `us.zoom.xos`); si no, pregunta.");
        sb.AppendLine("- **Perillas y franja comunes:** `knobs` y `strip` en el perfil (fuera de las páginas) valen para todas las páginas. Una página reemplaza **entera** una perilla o zona si define la del mismo número; con `{}` la deja vacía a propósito. Con más de una página, deja a la persona una forma de moverse: por ejemplo la perilla 4 común con `page.previous` y `page.next`, como en el ejemplo.");
        sb.AppendLine("- **Variables:** `variables` define textos que las acciones usan como `${nombre}` (letras, números y guion bajo). Un valor o una ruta que empieza con `~` es la carpeta personal. Usar una variable que no está definida es un error. Una `url.open` que empieza con una variable cuenta como sensible: escribe la dirección completa.");
        sb.AppendLine("- Las rutas de las acciones son de macOS (`/Applications/Safari.app`, `~/Documents`). Los atajos de teclado nombran la tecla física de un teclado US.");
        sb.AppendLine("- Hotkeys (`hotkey.keys`): modificadores `cmd`, `shift`, `alt`, `ctrl` y una sola tecla al final, unidos con `+`. Teclas: letras y dígitos, `f1` a `f20`, `left`, `right`, `up`, `down`, `space`, `return`, `tab`, `esc`, `delete`, `home`, `end`, `pageup`, `pagedown`. No hay teclas de volumen ni brillo: para eso están las acciones de sistema.");
        sb.AppendLine("- Se aceptan comentarios `//` y comas finales, pero no los uses: el JSON debe ser limpio. Un campo que no esté en esta guía se ignora (y reN4 avisa), no hace lo que esperas.");
        sb.AppendLine();

        sb.AppendLine("## Acciones");
        sb.AppendLine();
        sb.AppendLine("Toda acción es un objeto con `type` y sus parámetros. Solo existen estos tipos; los obligatorios van marcados. **Sensible = sí** significa que reN4 no la ejecutará hasta que la persona la apruebe.");
        sb.AppendLine();
        foreach (var group in ActionCatalog.Grouped)
        {
            sb.AppendLine($"### {group.Key}");
            sb.AppendLine();
            foreach (var action in group)
            {
                sb.AppendLine($"**`{action.Type}`** · {action.Label}. {action.Help} Sensible: {SensitivityText(action)}.");
                sb.AppendLine();
                foreach (var p in action.Parameters)
                {
                    sb.AppendLine($"- `{p.Name}` ({(p.Required ? "obligatorio" : "opcional")}, {p.KindText}): {p.Description}");
                }

                if (action.Parameters.Count == 0)
                {
                    sb.AppendLine("- Sin parámetros.");
                }

                sb.AppendLine();
                sb.AppendLine("```json");
                sb.AppendLine(action.Example);
                sb.AppendLine("```");
                sb.AppendLine();
            }
        }

        sb.AppendLine("## Seguridad");
        sb.AppendLine();
        var sensitive = ActionCatalog.All.Where(a => a.Sensitivity == Sensitivity.Yes).Select(a => $"`{a.Type}`");
        sb.AppendLine($"Las acciones sensibles ({string.Join(", ", sensitive)}, y las secuencias que las incluyen) pueden controlar el Mac o ejecutar código. Todo lo que importa un asistente llega **sin aprobar**: la persona las revisa en reN4, una por una, y recién ahí se ejecutan. Es así a propósito, porque un chat puede equivocarse o haber leído un texto malicioso. Por eso:");
        sb.AppendLine();
        sb.AppendLine("- Usa solo lo que la persona pidió. No agregues comandos, descargas ni atajos que no te pidió.");
        sb.AppendLine("- Prefiere acciones no sensibles cuando alcancen (`app.open` en vez de un comando que abre la app; `audio.volume` en vez de un AppleScript).");
        sb.AppendLine("- Para un comando usa `process.run` (programa y argumentos por separado) antes que `terminal.run`.");
        sb.AppendLine("- Dile a la persona qué acciones tendrá que aprobar.");
        sb.AppendLine();

        sb.AppendLine("## Ejemplo completo");
        sb.AppendLine();
        sb.AppendLine("Pedido: \"perfil para reuniones de Zoom: arriba silenciar el micrófono, apagar la cámara y salir; la perilla 1 el volumen y la 2 el brillo del equipo; una segunda página con mis apps\".");
        sb.AppendLine();
        sb.AppendLine("```json");
        sb.AppendLine(FullExample);
        sb.AppendLine("```");
        sb.AppendLine();
        sb.AppendLine("La perilla 4 (común a las dos páginas) cambia de página girándola; por eso las zonas 1 y 2 muestran \"Volumen\" y \"Brillo\", y la zona 4 \"Páginas\". El micrófono, la cámara y salir son atajos de teclado: quedan pendientes de aprobación.");
        sb.AppendLine();

        sb.AppendLine("## Errores comunes");
        sb.AppendLine();
        sb.AppendLine($"- Coordenadas al revés (`columna,fila`) o desde 0. Es `\"fila,columna\"` desde 1, con filas 1 a {layout.Rows} y columnas 1 a {layout.Columns}.");
        sb.AppendLine($"- Perillas o zonas numeradas desde 0, o más allá de {layout.Knobs}.");
        sb.AppendLine("- Un `page.goto` a una página que no existe, o un `profile.switch` a un perfil que no existe ni importas a la vez.");
        sb.AppendLine("- Dos páginas con el mismo `id`, o un `id` con mayúsculas, espacios o acentos.");
        sb.AppendLine("- Dos eventos en uno (`onPress` con una lista). Para varias acciones usa `sequence`.");
        sb.AppendLine("- `device.brightness` con `step` y `value` a la vez: indica uno solo.");
        sb.AppendLine("- Colores sin `#` o con nombres (`red`): siempre `#RRGGBB`.");
        sb.AppendLine($"- Una `delay` de más de {ProfileValidator.MaxDelayMilliseconds} ms, o secuencias anidadas más de {ProfileValidator.MaxSequenceDepth} niveles.");
        sb.AppendLine("- Poner `icon` con un archivo que no existe.");

        return sb.ToString().ReplaceLineEndings("\n");
    }

    private static string SensitivityText(ActionInfo action) => action.Sensitivity switch
    {
        Sensitivity.Yes => "sí",
        Sensitivity.Depends => "según el caso (" + (action.SensitiveNote ?? "depende del contenido").TrimEnd('.') + ")",
        _ => "no",
    };
}
