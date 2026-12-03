using System.Text.RegularExpressions;

namespace ReN4.Platform.MacOS;

public sealed record TerminalCommand
{
    /// <summary>A shell command line. It is meant to be interpreted by the shell (pipes, &amp;&amp;, redirections).</summary>
    public required string Command { get; init; }

    public string? WorkingDirectory { get; init; }

    public IReadOnlyDictionary<string, string>? Environment { get; init; }
}

public interface ITerminalLauncher
{
    Task<PlatformResult> RunAsync(TerminalCommand command, CancellationToken cancellationToken = default);
}

/// <summary>
/// Runs a command in a new Terminal.app window with <c>osascript</c>. The AppleScript is a fixed text: the command
/// line reaches it as <c>argv</c>, never interpolated into the script. The command itself is shell code by design,
/// so this action must be treated as sensitive by whoever calls it.
/// </summary>
public sealed partial class TerminalLauncher : ITerminalLauncher
{
    public const string OsascriptPath = "/usr/bin/osascript";

    /// <summary>Each element is passed to <c>osascript</c> as its own <c>-e</c> line.</summary>
    internal static readonly IReadOnlyList<string> ScriptLines =
    [
        "on run argv",
        "tell application \"Terminal\"",
        "activate",
        "do script (item 1 of argv)",
        "end tell",
        "end run",
    ];

    // The first launch may wait for the user to answer the Automation prompt.
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

    private readonly IProcessRunner _runner;

    public TerminalLauncher(IProcessRunner? runner = null) => _runner = runner ?? new ProcessRunner();

    public async Task<PlatformResult> RunAsync(TerminalCommand command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        var (line, error) = BuildShellLine(command);
        if (line is null)
            return PlatformResult.Fail(error ?? "Comando no válido.");

        var result = await _runner.RunAsync(new ProcessSpec
        {
            FileName = OsascriptPath,
            Arguments = BuildArguments(line),
            Timeout = Timeout,
            MaxOutputChars = 4096,
        }, cancellationToken).ConfigureAwait(false);

        if (result.Success)
            return PlatformResult.Ok();
        if (result.StandardError.Contains("-1743", StringComparison.Ordinal))
            return PlatformResult.Fail("macOS no permite que ren4 controle Terminal. Actívalo en Ajustes del Sistema > Privacidad y seguridad > Automatización.");
        if (result.TimedOut)
            return PlatformResult.Fail("Terminal no respondió a tiempo. Si macOS preguntó por el permiso de Automatización, acéptalo y vuelve a intentar.");
        return PlatformResult.Fail($"No se pudo abrir Terminal. {result.Describe()}");
    }

    /// <summary>The <c>osascript</c> arguments: the fixed script, then <c>--</c>, then the command line as <c>argv</c>.</summary>
    internal static IReadOnlyList<string> BuildArguments(string shellLine)
    {
        var arguments = new List<string>(ScriptLines.Count * 2 + 2);
        foreach (var line in ScriptLines)
        {
            arguments.Add("-e");
            arguments.Add(line);
        }

        // `--` keeps a command that starts with a dash from being read as an osascript option.
        arguments.Add("--");
        arguments.Add(shellLine);
        return arguments;
    }

    /// <summary>
    /// Builds the line typed into the shell: <c>cd 'dir' &amp;&amp; export NAME='value' &amp;&amp; command</c>. Folder and
    /// variable values are quoted. The command is left as written.
    /// </summary>
    internal static (string? Line, string? Error) BuildShellLine(TerminalCommand command)
    {
        if (string.IsNullOrWhiteSpace(command.Command))
            return (null, "Falta el comando.");
        if (command.Command.Contains('\0'))
            return (null, "El comando tiene caracteres no válidos.");

        var parts = new List<string>();
        if (command.WorkingDirectory is { Length: > 0 } directory)
        {
            if (directory.Contains('\0'))
                return (null, "La carpeta tiene caracteres no válidos.");
            if (!Directory.Exists(directory))
                return (null, $"La carpeta no existe: {directory}");
            parts.Add("cd " + ShellQuote.Quote(directory));
        }

        if (command.Environment is not null)
        {
            foreach (var (name, value) in command.Environment.OrderBy(p => p.Key, StringComparer.Ordinal))
            {
                if (!VariableName().IsMatch(name))
                    return (null, $"El nombre de variable '{name}' no es válido.");
                if (value.Contains('\0'))
                    return (null, $"El valor de la variable '{name}' tiene caracteres no válidos.");
                parts.Add($"export {name}={ShellQuote.Quote(value)}");
            }
        }

        parts.Add(command.Command);
        return (string.Join(" && ", parts), null);
    }

    [GeneratedRegex("^[A-Za-z_][A-Za-z0-9_]*$")]
    private static partial Regex VariableName();
}
