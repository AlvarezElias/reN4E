# Datos locales y usuarios

## Decisión

Datos en **dos lugares, cada uno con una responsabilidad**:

| Qué | Dónde | Por qué |
|---|---|---|
| Perfiles: teclas, páginas y acciones | Archivos JSON por usuario | Editables a mano, versionables con Git, fáciles de exportar y validar con JSON Schema |
| Imágenes y GIF de los perfiles | Carpeta `assets/` de cada perfil | Viajan con el perfil al exportarlo |
| Usuarios, preferencias, estado, aprobaciones, historial y registros | **SQLite** (`ren4.db`) | Transacciones, consultas, historial sin llenar carpetas, y nada que el usuario tenga que editar |

Regla: **un dato tiene un solo dueño.** El JSON es la fuente de verdad de los perfiles; la base guarda copias del historial, nunca una segunda versión activa.

## Costo de SQLite

| Aspecto | Costo |
|---|---|
| Paquete | Microsoft.Data.Sqlite 11.0 (SQLite 3.53), ya en caché |
| App final | ~2 MB de biblioteca nativa para Apple Silicon |
| Memoria y CPU | Despreciables: pocas escrituras, solo al cambiar algo |
| Desarrollo | Un módulo (`ReN4.Storage`) con migraciones versionadas; una tarea de agente |
| Riesgo | Migraciones: cada cambio de esquema es una migración con test |

Descartado: **Entity Framework** (mucho peso y peor compatibilidad con Native AOT para pocas tablas) y **guardar los perfiles en la base** (perderíamos edición a mano y Git).

## Usuarios

Hay **dos niveles**, y no son un mecanismo de seguridad:

1. **Cuentas de macOS.** Cada cuenta tiene su propia carpeta `~/Library/Application Support/reN4/`, así que dos personas con cuentas distintas nunca comparten nada. No requiere código adicional.
2. **Usuarios locales de reN4**, dentro de una misma cuenta. Son perfiles de persona, como en una app de streaming: sin contraseña. Sirven para que otra persona use el mismo Mac sin tocar tu configuración.

Por ahora:

- En el primer inicio se crea un usuario fijo, **`owner`**, con el nombre de la cuenta de macOS como nombre visible.
- `ren4` recuerda el último usuario activo y carga su configuración.
- Se cambia con `ren4 --user <id>` o desde el selector del editor.
- No hay registro ni contraseñas. Si en el futuro hiciera falta separar datos de verdad, la respuesta es usar cuentas de macOS distintas.

## Carpetas

```text
~/Library/Application Support/reN4/
  ren4.db                         SQLite: usuarios, preferencias, estado, aprobaciones, historial, registros
  users/
    owner/
      settings.json               preferencias editables a mano (opcional)
      profiles/
        desarrollo/
          profile.json
          assets/tests.gif
      templates/                  plantillas propias, con la misma forma que profiles/
  backups/                        copias, como la de los perfiles de StreamDock
  logs/
```

## Tablas iniciales

| Tabla | Contenido |
|---|---|
| `schema_migrations` | Versión aplicada de cada migración |
| `users` | `id`, nombre visible, fecha de alta, último uso |
| `app_state` | Usuario activo y otros valores globales |
| `preferences` | `user_id`, clave, valor JSON. Por ejemplo: brillo, tema del editor, perfil fijado o FPS máximos |
| `device_state` | `user_id`, número de serie del equipo, perfil y página activos |
| `approvals` | `user_id`, hash del contenido de una acción sensible, cuándo se aprobó y su resumen legible |
| `profile_history` | `user_id`, perfil, revisión, hash, JSON completo, origen (editor, archivo o importación) y fecha. Se conservan las últimas 50 por perfil |
| `action_runs` | Acción, disparador, resultado, duración y error, **sin** salida de comandos ni texto escrito. Se conservan 30 días |

Las aprobaciones viven en la base, **fuera del perfil**, para que un perfil importado no pueda traer sus propias aprobaciones.
