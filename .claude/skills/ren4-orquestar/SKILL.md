---
name: ren4-orquestar
description: Receta del coordinador de reN4 para llevar una tarea de TAREAS.md de punta a punta (especificar, delegar a ren4-dev, revisar con ren4-reviewer, fusionar en develop y registrar). Úsala cuando el usuario pida avanzar con una tarea, p. ej. "/ren4-orquestar T11".
---

# Orquestar una tarea de reN4

Una tarea a la vez. Rama de integración: `develop`. `main` solo recibe `develop` cuando el usuario lo pide.

## 0. Preparar

- La copia principal debe estar en `develop` y limpia (`git status`). Los worktrees de los agentes salen de ahí.
- Comprueba que las dependencias de la tarea figuren como `integrada` en `TAREAS.md`.

## 1. Especificar

- Si la tarea no tiene sección detallada, escríbela en `TAREAS.md` con el mismo formato que las anteriores: **Alcance** (carpetas), entregables numerados y **Aceptación** comprobable. Antes, lee el código que va a tocar para no especificar de memoria.
- Elige el esfuerzo (`low`, `medium` o `high`) según el riesgo y anótalo en la tabla.
- Si el alcance cambió respecto de lo acordado con el usuario, muéstraselo antes de lanzar.
- Marca la tarea `en curso`, agrega una línea al Registro y haz commit en `develop` (`docs(tareas): especificación de TXX`).

## 2. Delegar

Lanza `ren4-dev` con `isolation: "worktree"`, en segundo plano, con el `effort` elegido. El mensaje: el ID de la tarea, notas del Registro que le sirvan y cualquier detalle que no esté en `TAREAS.md`. No repitas lo que ya dice la tarea.

Mientras corre, no consultes su estado: el aviso llega solo. Si el usuario pregunta, mira `git log` de su rama.

## 3. Verificar el informe

En el worktree del agente:

```bash
git -C <worktree> log --oneline develop..HEAD
```

```bash
cd <worktree> && dotnet build ReN4.slnx --no-restore && dotnet test ReN4.slnx --no-build
```

Si no compila o hay tests en rojo, devuélveselo al mismo agente con `SendMessage`, sin pasar por la revisión.

## 4. Revisar

Lanza `ren4-reviewer` con el ID, la rama y la ruta del worktree. Usa `model: "opus"` si la tarea toca seguridad (host, permisos, firma, LaunchAgent, ejecución de comandos).

- **CAMBIOS NECESARIOS:** reenvía los bloqueantes al mismo `ren4-dev` con `SendMessage` (conserva su contexto). Como máximo 2 rondas; después, consulta al usuario.
- Los "menores" se corrigen si son baratos; si no, se anotan en el Registro como pendientes.
- Lee tú también lo más delicado del diff. El informe del revisor no reemplaza tu criterio.

## 5. Fusionar

```bash
git merge --no-ff <rama> -m "merge: TXX <título>"
```

```bash
dotnet build ReN4.slnx --no-restore && dotnet test ReN4.slnx --no-build
```

Si algo falla en `develop`, arréglalo antes de seguir (o revierte el merge). Luego:

- en `TAREAS.md`, estado `integrada` y una línea en el Registro con el hash del merge, el total de tests y los pendientes (lo que necesite el equipo o al usuario va para T10);
- commit `docs(tareas): TXX integrada`;
- borra el worktree y la rama (`git worktree remove`, `git branch -d`).

## 6. Informar al usuario

En pocas líneas: qué entró, cuántos tests, qué quedó pendiente y cuál es la siguiente tarea. Si hay algo que solo el usuario puede probar, dilo explícitamente.
