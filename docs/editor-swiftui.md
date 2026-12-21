# Un segundo editor para el N4E en SwiftUI

**Propuesta del 17 de diciembre de 2026.** Mantener el motor en C# y hacer una prueba nativa acotada antes de comprometerse a mantener dos editores completos.

## La experiencia que probaría

Al abrir reN4 se ve el dispositivo con el perfil activo. Una barra lateral permite cambiar de perfil y página. En el centro, una réplica del N4E conserva la carcasa, los bordes de las diez teclas, las cuatro zonas y el relieve de las cuatro perillas. El contenido de cada pantalla se dibuja por separado para que se pueda actualizar al instante.

Al tocar una tecla física se ilumina su posición. Al seleccionarla en la app aparece a la derecha lo que hace, con el nombre de la aplicación y el icono en primer plano. Seleccionar una perilla muestra sus tres gestos juntos. Arrastrar una app hasta una tecla asigna la acción y propone un título. El inspector ofrece deshacer y una vista previa antes de guardar. La activación del equipo se mantiene separada del guardado.

## Qué reutilizar

- El host sigue siendo el único dueño de USB, render de salida, estado, ejecución, permisos, perfiles, historial y aprobaciones. El cliente no escribe en SQLite ni maneja el dispositivo directamente.
- La [API local](api-local.md) ya expone perfiles, imágenes, apps, iconos, estado y eventos. Para iniciar sesión se puede seguir el flujo de `HostClient` de la CLI con el archivo local de ejecución, código de un uso, cookie, origen y CSRF. Hay que comprobar el acceso a ese archivo al empaquetar el cliente.
- El editor actual comparte modelos y validación con Core. Swift requiere su propia representación editable o un documento JSON que preserve campos desconocidos. Conviene validar con el host y usar las revisiones del archivo para detectar conflictos.
- Faltaría exponer el catálogo de acciones por HTTP y, para una vista fiel antes de guardar, una previsualización de teclas y zonas producida por el renderizador existente. El prototipo puede empezar con títulos e imágenes guardadas.
- No conceder aprobaciones al importar ni al abrir. Probar separadamente el guardado de cambios explícitos y la conservación de acciones pendientes.

## Estimación inicial

Jornadas acumuladas de una persona familiarizada con el proyecto. Son rangos de planificación, sin medición del prototipo.

| Alcance | Esfuerzo | Criterio para decidir |
|---|---:|---|
| Prototipo de solo lectura | 3–5 días | Abre sesión, carga un perfil existente y refleja las pulsaciones físicas sobre la réplica. |
| Editor básico | 10–15 días | Edita teclas y perillas, permite elegir apps e iconos, valida, guarda y detecta conflictos. |
| Paridad aproximada con la web | 30–50 días | Incluye formularios de las 22 acciones, secuencias, deshacer, importación, historial, aprobaciones, IA, accesibilidad y pruebas. |

La estimación supone el host ya instalado. Firma, notarización, distribución y actualizaciones quedan fuera. El costo recurrente es mantener cada editor al cambiar el formato de los perfiles y las acciones.

Si la prioridad es probar el aspecto, una réplica de mayor fidelidad en Blazor puede validar antes las proporciones, la distribución y la edición directa. SwiftUI gana interés si también se busca integración con Finder, menús, ventanas y atajos propios de macOS.
