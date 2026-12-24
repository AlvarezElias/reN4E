using System.Reflection;

namespace ReN4.Host.Cli;

/// <summary>
/// The <c>ren4</c> command line. Exit codes: 0 ok, 1 usage error, 2 problems found.
/// </summary>
public static class CliApp
{
    public const int Ok = 0;
    public const int UsageError = 1;
    public const int ProblemsFound = 2;

    private sealed record Command(
        string Name, string Summary, string Usage, string[] ValueOptions, string[] Flags,
        Func<ParsedArgs, CliContext, Task<int>> Run);

    private static readonly Command[] Commands =
    [
        new("run", "Inicia el servidor local y el motor del equipo.",
            "ren4 run [--user <id>] [--port <n>] [--no-browser] [--offline]\n\n" +
            "  --port <n>     Puerto del servidor (por defecto 47821, solo en 127.0.0.1).\n" +
            "  --no-browser   No abre el editor en el navegador.\n" +
            "  --offline      No usa el equipo: solo el servidor y los perfiles.",
            ["user", "port"], ["no-browser", "offline"], CliCommands.RunAsync),
        new("guide", "Imprime las instrucciones para configurar perfiles con IA.",
            "ren4 guide", ["user"], [], CliCommands.GuideAsync),
        new("actions", "Lista las acciones y sus parámetros.",
            "ren4 actions [--json]", ["user"], ["json"], CliCommands.ActionsAsync),
        new("validate", "Valida un perfil sin ejecutarlo.",
            "ren4 validate <carpeta|profile.json> [--json]\n\n" +
            "  Acepta la carpeta de un perfil, un profile.json o una carpeta que contiene varios perfiles.",
            ["user"], ["json"], CliCommands.ValidateAsync),
        new("doctor", "Revisa carpeta de datos, base, puerto, equipo y StreamDock.",
            "ren4 doctor [--port <n>]",
            ["user", "port"], [], CliCommands.DoctorAsync),
        new("approve", "Lista o aprueba las acciones sensibles de un perfil.",
            "ren4 approve <perfil> [--list | --all | --path <puntero>] [--user <id>]\n\n" +
            "  --list           Muestra las acciones sensibles y si están aprobadas (por defecto).\n" +
            "  --all            Aprueba todas las pendientes.\n" +
            "  --path <puntero> Aprueba una sola, por ejemplo /pages/0/keys/1,1/onPress.",
            ["user", "path"], ["list", "all"], CliCommands.ApproveAsync),
        new("open", "Abre el editor en el navegador (reN4 debe estar en ejecución).",
            "ren4 open",
            ["user"], [], CliCommands.OpenAsync),
        new("service", "Instala y maneja el arranque automático de ren4.app.",
            "ren4 service <install|uninstall|start|stop|status>\n\n" +
            "  install    Arranca reN4 ahora y en cada inicio de sesión (solo desde ren4.app).\n" +
            "  uninstall  Lo detiene y quita el arranque automático.\n" +
            "  start|stop Lo inicia o lo detiene sin desinstalarlo.\n" +
            "  status     Muestra si está instalado y en ejecución.",
            ["user"], [], CliCommands.ServiceAsync),
        new("app", "Pone reN4 en marcha si hace falta y abre el editor.",
            "ren4 app", ["user"], [], CliCommands.AppAsync),
        new("import", "Importa perfiles de StreamDock, JSON o un paquete .ren4.",
            "ren4 import json <archivo> [--replace] [--dry-run] [--user <id>]\nren4 import streamdock <carpeta> [--dry-run] [--all] [--replace] [--user <id>]\nren4 import ren4 <archivo.ren4> [--dry-run] [--user <id>]\n\n" +
            "  streamdock <carpeta>  Convierte los perfiles .sdProfile de esa carpeta (solo lee el origen).\n" +
            "                        Por defecto importa solo los perfiles del N4E (familia N4).\n" +
            "  ren4 <archivo>        Importa un paquete exportado por reN4.\n" +
            "  --all                 (streamdock) Importa también los perfiles de otros equipos, por ejemplo los de fábrica.\n" +
            "  --replace             (streamdock o json) Si ya existe un perfil con el mismo id, lo reemplaza. Antes guarda un\n" +
            "                        respaldo .ren4 de esos perfiles en backups/importacion-<fecha y hora>.ren4.\n" +
            "  --dry-run             Muestra los candidatos y el informe sin escribir nada en la carpeta de perfiles.\n\n" +
            "Sale con 2 si hubo errores o acciones que no se pudieron convertir.",
            ["user"], ["dry-run", "all", "replace"], CliCommands.ImportAsync),
        new("users", "Lista o crea usuarios locales.",
            "ren4 users [list]\nren4 users add <id> <nombre>",
            ["user"], [], CliCommands.UsersAsync),
    ];

    public static async Task<int> RunAsync(IReadOnlyList<string> args, CliContext context)
    {
        if (args.Count == 0)
        {
            context.Error.WriteLine("Falta el comando.");
            context.Error.WriteLine();
            context.Error.WriteLine(GeneralHelp());
            return UsageError;
        }

        var first = args[0];
        if (first is "-h" or "--help" or "help")
        {
            context.Out.WriteLine(args.Count > 1 && Find(args[1]) is { } target ? CommandHelp(target) : GeneralHelp());
            return Ok;
        }

        if (first == "--version")
        {
            context.Out.WriteLine(VersionText(typeof(CliApp).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion));
            return Ok;
        }

        if (Find(first) is not { } command)
        {
            context.Error.WriteLine($"Comando desconocido: {first}. Usa \"ren4 --help\" para ver los comandos.");
            return UsageError;
        }

        var parsed = ParsedArgs.Parse(args.Skip(1).ToList(), new HashSet<string>(command.ValueOptions), new HashSet<string>(command.Flags));
        if (parsed.Flag("help"))
        {
            context.Out.WriteLine(CommandHelp(command));
            return Ok;
        }

        if (parsed.Error is not null)
        {
            context.Error.WriteLine(parsed.Error);
            context.Error.WriteLine("Usa \"ren4 " + command.Name + " --help\" para ver el uso.");
            return UsageError;
        }

        return await command.Run(parsed, context).ConfigureAwait(false);
    }

    /// <summary>The SDK appends the commit to the informational version: <c>1.0.0+&lt;sha&gt;</c>.</summary>
    internal static string VersionText(string? informational) =>
        "ren4 " + Api.AuthEndpoints.Version
        + (informational?.Split('+', 2) is [_, { Length: >= 7 } commit] ? $" ({commit[..7]})" : "");

    private static Command? Find(string name) => Commands.FirstOrDefault(c => c.Name == name);

    private static string CommandHelp(Command command) =>
        $"{command.Summary}\n\nUso:\n{Indent(command.Usage)}\n\nOpción común: --user <id> usa ese usuario local en lugar del activo.";

    private static string Indent(string text) => string.Join("\n", text.Split('\n').Select(l => l.Length == 0 ? l : "  " + l));

    private static string GeneralHelp() =>
        "ren4: reemplazo local del software del MiraBox N4E.\n\n" +
        "Uso: ren4 <comando> [opciones]\n\n" +
        "Comandos:\n" +
        string.Join("\n", Commands.Select(c => $"  {c.Name,-10} {c.Summary}")) +
        "\n\nOpciones:\n" +
        "  --user <id>   Usuario local con el que se ejecuta el comando (por defecto, el activo).\n" +
        "  -h, --help    Muestra esta ayuda; también sirve con un comando: ren4 run --help.\n" +
        "  --version     Muestra la versión.\n\n" +
        "Códigos de salida: 0 correcto, 1 error de uso, 2 se encontraron problemas.";
}
