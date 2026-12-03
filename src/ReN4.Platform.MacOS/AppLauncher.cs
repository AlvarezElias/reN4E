using System.Text.RegularExpressions;

namespace ReN4.Platform.MacOS;

public interface IAppLauncher
{
    /// <summary>Opens or focuses an app, given its bundle id (<c>com.apple.Safari</c>) or the path of its <c>.app</c>.</summary>
    Task<PlatformResult> OpenAppAsync(string bundleIdOrPath, CancellationToken cancellationToken = default);

    /// <summary>Opens a URL, but only when its scheme is in <paramref name="allowedSchemes"/>.</summary>
    Task<PlatformResult> OpenUrlAsync(string url, IReadOnlyCollection<string> allowedSchemes, CancellationToken cancellationToken = default);

    /// <summary>Opens a file or folder with its default app.</summary>
    Task<PlatformResult> OpenFileAsync(string path, CancellationToken cancellationToken = default);
}

/// <summary>
/// Opens apps, URLs and files with <c>/usr/bin/open</c>. Every value travels as its own argument, never through a shell.
/// </summary>
public sealed partial class AppLauncher : IAppLauncher
{
    public const string OpenPath = "/usr/bin/open";

    /// <summary>Schemes that cannot run anything by themselves. Callers decide whether to widen the list.</summary>
    public static readonly IReadOnlyCollection<string> SafeSchemes = ["http", "https", "mailto"];

    // Opening these with `open` runs them (in Terminal or in their installer), which would bypass the approval of
    // process and terminal actions.
    private static readonly HashSet<string> RunnableExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".command", ".tool", ".terminal", ".sh", ".zsh", ".bash", ".csh", ".pkg", ".mpkg", ".workflow", ".scpt", ".scptd",
    };

    private static readonly TimeSpan OpenTimeout = TimeSpan.FromSeconds(10);

    private readonly IProcessRunner _runner;

    public AppLauncher(IProcessRunner? runner = null) => _runner = runner ?? new ProcessRunner();

    public Task<PlatformResult> OpenAppAsync(string bundleIdOrPath, CancellationToken cancellationToken = default) =>
        RunOpenAsync(BuildAppArguments(bundleIdOrPath), "la app", cancellationToken);

    public Task<PlatformResult> OpenUrlAsync(string url, IReadOnlyCollection<string> allowedSchemes, CancellationToken cancellationToken = default) =>
        RunOpenAsync(BuildUrlArguments(url, allowedSchemes), "la URL", cancellationToken);

    public Task<PlatformResult> OpenFileAsync(string path, CancellationToken cancellationToken = default) =>
        RunOpenAsync(BuildFileArguments(path), "el archivo", cancellationToken);

    internal static (IReadOnlyList<string>? Arguments, string? Error) BuildAppArguments(string? bundleIdOrPath)
    {
        var value = bundleIdOrPath?.Trim();
        if (string.IsNullOrEmpty(value))
            return (null, "Falta el identificador o la ruta de la app.");
        if (HasControlCharacters(value))
            return (null, "El identificador o la ruta de la app tiene caracteres no válidos.");

        if (value.StartsWith('/') || value.StartsWith("~/", StringComparison.Ordinal))
        {
            var path = ExpandHome(value).TrimEnd('/');
            if (!path.EndsWith(".app", StringComparison.OrdinalIgnoreCase))
                return (null, $"La ruta no es una app (.app): {value}");
            if (!Directory.Exists(path))
                return (null, $"No existe la app: {value}");
            return (["-a", path], null);
        }

        if (BundleIdPattern().IsMatch(value))
            return (["-b", value], null);

        return (null, $"'{value}' no es un identificador de app (por ejemplo com.apple.Safari) ni una ruta absoluta.");
    }

    internal static (IReadOnlyList<string>? Arguments, string? Error) BuildUrlArguments(string? url, IReadOnlyCollection<string> allowedSchemes)
    {
        ArgumentNullException.ThrowIfNull(allowedSchemes);
        var value = url?.Trim();
        if (string.IsNullOrEmpty(value))
            return (null, "Falta la URL.");
        if (HasControlCharacters(value) || !Uri.TryCreate(value, UriKind.Absolute, out var uri))
            return (null, "La URL no es válida.");

        var allowed = allowedSchemes.Any(s => string.Equals(s, uri.Scheme, StringComparison.OrdinalIgnoreCase));
        if (!allowed)
            return (null, $"El esquema '{uri.Scheme}' no está permitido para esta acción.");

        // `-u` makes `open` treat the value as a URL even if a file with that name exists.
        return (["-u", uri.AbsoluteUri], null);
    }

    internal static (IReadOnlyList<string>? Arguments, string? Error) BuildFileArguments(string? path)
    {
        var value = path?.Trim();
        if (string.IsNullOrEmpty(value))
            return (null, "Falta la ruta del archivo.");
        if (HasControlCharacters(value))
            return (null, "La ruta tiene caracteres no válidos.");
        if (!value.StartsWith('/') && !value.StartsWith("~/", StringComparison.Ordinal))
            return (null, "La ruta debe ser absoluta.");

        var full = ExpandHome(value);
        var isDirectory = Directory.Exists(full);
        if (!isDirectory && !File.Exists(full))
            return (null, $"No existe: {value}");

        if (!isDirectory)
        {
            if (RunnableExtensions.Contains(Path.GetExtension(full)))
                return (null, "Este tipo de archivo se ejecutaría al abrirlo. Usa una acción de programa o de Terminal.");
            if (ExecutableResolver.IsExecutable(full))
                return (null, "El archivo es ejecutable y se correría al abrirlo. Usa una acción de programa o de Terminal.");
        }

        return ([full], null);
    }

    private async Task<PlatformResult> RunOpenAsync((IReadOnlyList<string>? Arguments, string? Error) built, string what, CancellationToken cancellationToken)
    {
        if (built.Arguments is null)
            return PlatformResult.Fail(built.Error ?? "Argumentos no válidos.");

        var result = await _runner.RunAsync(new ProcessSpec
        {
            FileName = OpenPath,
            Arguments = built.Arguments,
            Timeout = OpenTimeout,
            MaxOutputChars = 4096,
        }, cancellationToken).ConfigureAwait(false);

        if (result.Success)
            return PlatformResult.Ok();

        var detail = FirstLine(result.StandardError);
        return PlatformResult.Fail(detail is null
            ? $"No se pudo abrir {what}. {result.Describe()}"
            : $"No se pudo abrir {what}: {detail}");
    }

    private static string? FirstLine(string text)
    {
        var line = text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault();
        return line is { Length: > 200 } ? line[..200] : line;
    }

    private static string ExpandHome(string path) =>
        path.StartsWith("~/", StringComparison.Ordinal)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), path[2..])
            : path;

    private static bool HasControlCharacters(string value) => value.Any(char.IsControl);

    [GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9\-]*(\.[A-Za-z0-9_\-]+)+$")]
    private static partial Regex BundleIdPattern();
}
