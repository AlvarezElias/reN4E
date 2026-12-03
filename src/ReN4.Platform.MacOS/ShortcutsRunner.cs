namespace ReN4.Platform.MacOS;

public interface IShortcutsRunner
{
    /// <summary>Runs an Apple Shortcut by name (or identifier) and waits for it, up to <paramref name="timeout"/>.</summary>
    Task<PlatformResult> RunAsync(string name, TimeSpan? timeout = null, CancellationToken cancellationToken = default);
}

/// <summary>Runs Shortcuts with <c>/usr/bin/shortcuts run</c>. The name is one argument, after <c>--</c>.</summary>
public sealed class ShortcutsRunner : IShortcutsRunner
{
    public const string ShortcutsPath = "/usr/bin/shortcuts";
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(30);

    private readonly IProcessRunner _runner;

    public ShortcutsRunner(IProcessRunner? runner = null) => _runner = runner ?? new ProcessRunner();

    public async Task<PlatformResult> RunAsync(string name, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
    {
        var (arguments, error) = BuildArguments(name);
        if (arguments is null)
            return PlatformResult.Fail(error ?? "Nombre de atajo no válido.");

        var result = await _runner.RunAsync(new ProcessSpec
        {
            FileName = ShortcutsPath,
            Arguments = arguments,
            Timeout = timeout ?? DefaultTimeout,
            MaxOutputChars = 4096,
        }, cancellationToken).ConfigureAwait(false);

        if (result.Success)
            return PlatformResult.Ok();
        if (result.TimedOut)
            return PlatformResult.Fail($"El atajo '{name.Trim()}' superó el tiempo límite y se detuvo.");
        if (result.StandardError.Contains("find shortcut", StringComparison.OrdinalIgnoreCase))
            return PlatformResult.Fail($"No existe el atajo '{name.Trim()}' en la app Atajos.");
        return PlatformResult.Fail($"El atajo '{name.Trim()}' falló. {result.Describe()}");
    }

    internal static (IReadOnlyList<string>? Arguments, string? Error) BuildArguments(string? name)
    {
        var value = name?.Trim();
        if (string.IsNullOrEmpty(value))
            return (null, "Falta el nombre del atajo.");
        if (value.Any(char.IsControl))
            return (null, "El nombre del atajo tiene caracteres no válidos.");

        // `--` keeps a name that starts with a dash from being read as an option.
        return (["run", "--", value], null);
    }
}
