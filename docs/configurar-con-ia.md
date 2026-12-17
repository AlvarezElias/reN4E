# Configurar reN4 con un asistente de IA (diseño de T25)

**Estado:** T25a implementada (2026-12-16). La [guía generada](guia-para-ia.md) describe el formato disponible. El selector de apps de T25c ya funciona en el editor mediante la [API local](api-local.md#apps-instaladas). Quedan T25b, la vista previa en imagen y el comando `ren4 apps` de T25c, y T25d.

## Objetivo

Configurar el N4E diciendo lo que se quiere, sin aprender el editor:

> "Armame un perfil para reuniones: en la fila de arriba silenciar el micrófono, apagar la cámara y salir de la llamada; la perilla 1 el volumen y la 2 el brillo del Mac. Ponele iconos."

El asistente puede ser **cualquier LLM en un chat**, no solo uno integrado. Por eso la pieza central es el **formato documentado**: si un modelo puede leer una guía y responder con un JSON válido, ya puede configurar el equipo. Las integraciones (CLI para agentes y servidor MCP) solo quitan pasos.

## Punto de partida antes de T25a

- Perfiles en JSON legible, con esquema (`schemas/profile.v1.json`) y descripciones en español en cada campo, más ejemplos en `examples/profiles`.
- El lector acepta comentarios y comas finales, dos errores típicos de los modelos.
- Cada problema de validación tiene ruta (JSON Pointer), código y mensaje en español.
- Los perfiles son archivos: un agente con acceso a archivos (Claude Code, por ejemplo) ya puede escribir `profile.json`; `ren4 run` lo recarga solo.
- **Seguridad:** lo que no se escribió en el editor (importado o editado a mano) pide aprobación antes de ejecutar comandos, teclas o texto (plan §8). Lo que genere una IA entra por ese mismo camino. T13 lo deja explícito: solo el editor aprueba al guardar.

## Necesidades identificadas en el diseño

1. **Una guía pensada para un modelo.** El esquema es correcto pero largo y técnico. Falta un documento corto y autocontenido que se pueda pegar en cualquier chat: geometría del N4E, reglas del formato, catálogo de acciones con un ejemplo cada una, límites y errores comunes.
2. **Un catálogo de acciones único.** Hoy los nombres y las ayudas viven en el editor (`ReN4.Web/Editing/ActionKinds.cs`), el esquema y la documentación por separado, así que pueden desfasarse. La guía tiene que salir del código.
3. **Una entrada directa para el JSON.** `ren4 import` acepta StreamDock y `.ren4`, pero no un `profile.json` suelto. El editor tampoco tiene "Pegar JSON".
4. **Iconos por nombre.** Un modelo no puede generar un PNG, pero sí puede escribir "tabler:microphone". Con T26 eso se puede resolver.
5. **Errores que el modelo pueda corregir.** El mensaje ya es claro para una persona. Para cerrar el ciclo, tiene que poder copiarse de vuelta al chat con la ruta y lo esperado.

## Propuesta: tres niveles

### Nivel 1 · Cualquier chat (copiar y pegar)

El flujo:

1. En el editor, **"Configurar con IA"** copia al portapapeles las **instrucciones para el asistente**: la guía, la geometría del equipo y, si se quiere, el perfil actual en JSON.
2. El usuario las pega en ChatGPT, Claude, Gemini o el que use, y pide lo que quiere.
3. Pega la respuesta en **"Pegar JSON"** (o la guarda y corre `ren4 import json <archivo>`).
4. reN4 valida y muestra una **vista previa** del equipo antes de guardar: lo nuevo, lo que cambia y lo que se reemplaza. Si hay errores, ofrece **"Copiar errores para el asistente"**, con la ruta, el problema y lo que se espera.
5. Al guardar, las acciones sensibles quedan pendientes y se aprueban en el panel de aprobaciones, viendo qué hace cada una. **Lo que trae una IA nunca se aprueba solo.**

Detalles:

- Se acepta la respuesta tal como la da el chat: con bloque de código Markdown, texto alrededor, un perfil, una lista de perfiles o `{ "profiles": [...] }`.
- Si el id ya existe, se pide confirmar el reemplazo, y queda en el historial como cualquier guardado.
- La guía pide al modelo que use los ids de app (`bundleId`) que conoce y que pregunte si no está seguro. reN4 avisa cuando una app no está instalada (aviso, no error).

### Nivel 2 · Agentes con terminal (Claude Code, Codex, etc.)

La CLI pasa a ser cómoda para un agente:

- `ren4 guide`: imprime la misma guía del nivel 1.
- `ren4 actions [--json]`: el catálogo de acciones con sus parámetros.
- `ren4 profiles [--json]` y `ren4 profile show <id>`: lo que hay hoy.
- `ren4 validate <archivo> --json`: problemas con ruta, código y mensaje, y código de salida distinto de cero si hay errores.
- `ren4 import json <archivo> [--replace] [--dry-run]`.
- `ren4 icons search <texto> [--json]` (con T26).
- `ren4 apps [--json]`: apps instaladas con su `bundleId`, solo nombre e id. **Decidido (2026-12-16):** es opcional y se activa en el editor tras un aviso y un botón de aceptar; sin eso, no se lee la lista. La lista no sale de la máquina salvo que el usuario la pegue en un chat.

Un `AGENTS.md` en la carpeta de datos no hace falta: la guía se obtiene con `ren4 guide`.

### Nivel 3 · Servidor MCP (`ren4 mcp`)

Un servidor MCP por stdio que habla con el `ren4 run` en marcha, con la misma API y autenticación que `ren4 approve`. Herramientas:

| Herramienta | Qué hace |
|---|---|
| `get_device` | Geometría, equipo conectado y perfil y página activos. |
| `get_guide` | La guía del nivel 1. |
| `list_actions` | Catálogo de acciones. |
| `list_profiles`, `get_profile` | Leer perfiles. |
| `validate_profile` | Validar sin guardar. |
| `save_profile` | Guardar (con revisión, como el editor). **Nunca aprueba.** Devuelve las acciones sensibles pendientes y el enlace al editor para aprobarlas. |
| `search_icons`, `set_icon` | Buscar y asignar iconos (T26). |
| `preview_profile` | Imagen PNG del equipo con el perfil, para que el modelo vea lo que armó. |
| `list_apps` | Apps instaladas. |

Riesgo principal: **inyección de instrucciones.** Un modelo que leyó una página maliciosa podría intentar meter un `process.run` peligroso. La defensa es la regla de siempre: el MCP no aprueba, y la aprobación la hace una persona en el editor viendo el resumen. El MCP tampoco expone borrar perfiles ni aprobar.

**Decidido (2026-12-16):** se usa el SDK oficial de MCP para C# (`ModelContextProtocol`), en vez de implementar el protocolo a mano. Sigue los cambios del protocolo sin trabajo nuestro.

## Piezas comunes

- **Catálogo de acciones en `ReN4.Core`** (`ActionCatalog`): tipo, nombre y ayuda en español, grupo, parámetros con tipo y rango, si es sensible y un ejemplo. Lo usan el editor (reemplaza a `ActionKinds`), la guía, la CLI y el MCP. Un test compara el catálogo con el esquema: si se suma una acción y no se documenta, falla.
- **Guía generada** (`docs/guia-para-ia.md`): la arma el código a partir del catálogo, la geometría y uno o dos ejemplos. Un test verifica que el archivo del repositorio coincide con lo generado, para que nunca quede vieja. Objetivo: menos de 4 000 palabras, para que entre en cualquier chat.
- **Iconos por nombre:** `"icon": { "iconify": "tabler:microphone", "color": "#ffffff" }`. Al importar o guardar, reN4 baja el icono con T26, lo guarda en los assets del perfil y reescribe el campo como `file`. Si la búsqueda en internet está desactivada o el icono no existe, queda un aviso y la tecla sin icono. El formato en disco sigue siendo el de siempre.
- **Vista previa:** el render del equipo completo en una imagen, reutilizando `KeyRenderer`. La usan "Pegar JSON" y el MCP.

## Fases

| Fase | Contenido | Depende de |
|---|---|---|
| **T25a** | Catálogo en Core, guía generada, `ren4 guide`, `ren4 actions`, `ren4 validate --json`, `ren4 import json`, "Pegar JSON" y "Configurar con IA" en el editor, y errores para copiar al asistente. | T13, T14 |
| **T25b** | Iconos por nombre en el JSON y `ren4 icons search`. | T26, T25a |
| **T25c** | Vista previa del equipo en imagen y `ren4 apps`. | T25a |
| **T25d** | Servidor MCP `ren4 mcp`. Revisión con Opus. | T25a–c |

T25a sola ya cumple el objetivo con cualquier chat. Va después de T13 y T14 porque la guía tiene que contar las perillas comunes y la regla de aprobación.

## Decisiones del usuario (2026-12-16)

1. Orden: primero el nivel 1, después la CLI y al final el MCP.
2. MCP con el SDK oficial de C#.
3. Listado de apps instaladas: opcional, con aviso y aceptación en el editor.
