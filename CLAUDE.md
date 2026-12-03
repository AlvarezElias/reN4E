# reN4: reglas para agentes

reN4 reemplaza el software oficial del MiraBox N4E en macOS: un programa local en C# maneja el equipo y ejecuta acciones, y un editor Blazor WebAssembly lo configura desde el navegador.

Lee antes de empezar:

1. [TAREAS.md](TAREAS.md): tu tarea, su alcance y sus criterios de aceptación.
2. [docs/plan.md](docs/plan.md): arquitectura, formato JSON (§4), acciones (§5) y seguridad (§8).
3. [docs/protocolo-n4e.md](docs/protocolo-n4e.md): qué hace realmente el equipo.
4. [docs/datos-y-usuarios.md](docs/datos-y-usuarios.md): SQLite, carpetas y usuarios.

## Equipo y entorno

- MiraBox N4E `6603:1007`, firmware `V3.293N4E.01.007`. 10 teclas de 112×112, 4 zonas de 176×112 y 4 perillas.
- Teclas: presionar y soltar. Perillas: solo presionar, más un evento por clic de giro. Zonas: solo soltar.
- macOS 27, Apple Silicon. .NET SDK 11 en `/opt/homebrew/bin/dotnet`.
- **Los ejecutables generados no arrancan solos** (buscan otra instalación de .NET). Ejecuta `dotnet ruta/al/programa.dll`.

## Compilar y probar

```bash
dotnet restore ReN4.slnx --source ~/.nuget/packages
```

```bash
dotnet build ReN4.slnx --no-restore
```

```bash
dotnet test ReN4.slnx --no-build
```

- Restaurar **siempre** desde la caché local, como arriba. Todos los paquetes aprobados ya están ahí.
- Las versiones viven en `Directory.Packages.props`; los `.csproj` usan `<PackageReference Include="X" />` sin versión.
- **No agregues paquetes nuevos.** Si hace falta uno, explícalo en tu informe final: el coordinador lo consulta con el usuario.
- Los warnings son errores (`TreatWarningsAsErrors`). Nullable activado.

## Código

- C# moderno: `record`, `required`, coincidencia de patrones y colecciones con `[]`. Sin reflexión en runtime en `ReN4.Core`: usa generación de código de System.Text.Json, porque Core también corre en WebAssembly.
- Identificadores, comentarios y código en inglés. **Mensajes para el usuario en español**: errores de validación, textos del editor y CLI.
- Comentarios solo donde el porqué no es obvio. Sin comentarios que repitan el código.
- Nada de `async void`, ni `.Result` o `.Wait()` sobre tareas, salvo en `Main`.
- Errores esperables: resultados con mensaje claro. Excepciones solo para lo inesperado.
- Código portado de FreeDock (MIT): conserva el aviso de origen al inicio del archivo y anótalo en `THIRD_PARTY_NOTICES.md`.
- No copies código GPL ni de repositorios sin licencia.

## Tests

- xUnit 2.9. Un proyecto de tests por módulo en `tests/`.
- Los tests **no deben afectar la máquina del usuario**: no envían teclas, no cambian el volumen, no abren apps ni ventanas y no escriben en el N4E. Esas pruebas llevan `[Trait("Category", "Manual")]` y `Skip`.
- Usa carpetas temporales. Nunca leas ni escribas `~/Library/Application Support/HotSpot` ni `~/Library/Application Support/reN4`. Usa `REN4_HOME` apuntando a una carpeta temporal.
- No uses datos personales en fixtures: rutas, URLs o nombres inventados.

## Git

- Trabajas en tu propia rama o worktree. Haz commits pequeños con mensajes en español y formato Conventional Commits, por ejemplo `feat(core): validar coordenadas de teclas`.
- Termina cada mensaje de commit con la línea `Co-Authored-By: Claude Sonnet 5.5 <noreply@anthropic.com>`.
- **No hagas push, no fusiones ramas y no edites `TAREAS.md`**: lo actualiza el coordinador.
- Solo modifica archivos dentro del alcance de tu tarea. Si necesitas tocar otro, explícalo en el informe.

## Seguridad

- Nunca ejecutes comandos destructivos ni nada que requiera `sudo`.
- No uses el N4E: solo el coordinador corre `ren4-probe`.
- No hagas solicitudes de red, salvo que tu tarea lo indique.

## Informe final

Al terminar, responde con:

1. Qué quedó hecho, comparado con los criterios de aceptación.
2. Resultado de `dotnet build` y `dotnet test`: cantidad de tests y si pasaron.
3. Commits, con hash corto y título.
4. Qué quedó pendiente, decisiones que tomaste y riesgos.
