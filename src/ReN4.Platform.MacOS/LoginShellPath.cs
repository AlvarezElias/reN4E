namespace ReN4.Platform.MacOS;

public interface ILoginShellPath
{
    /// <summary>The PATH the user's terminal would have. Computed once and cached.</summary>
    Task<string> GetAsync(CancellationToken cancellationToken = default);
}

/// <summary>
/// Apps started from Finder or a LaunchAgent get a minimal PATH (no Homebrew, no version managers). This asks the
/// user's login shell for the real one, once. If the shell does not answer in time, a sensible default is used.
/// </summary>
public sealed class LoginShellPath : ILoginShellPath
{
    public const string DefaultPath = "/opt/homebrew/bin:/opt/homebrew/sbin:/usr/local/bin:/usr/bin:/bin:/usr/sbin:/sbin";

    private const string StartMarker = "__REN4_PATH_START__";
    private const string EndMarker = "__REN4_PATH_END__";

    private readonly IProcessRunner _runner;
    private readonly string _shell;
    private readonly TimeSpan _timeout;
    private readonly Lock _gate = new();
    private Task<string>? _cached;

    public LoginShellPath(IProcessRunner? runner = null, string? shell = null, TimeSpan? timeout = null)
    {
        _runner = runner ?? new ProcessRunner();
        _shell = ChooseShell(shell ?? Environment.GetEnvironmentVariable("SHELL"));
        _timeout = timeout ?? TimeSpan.FromSeconds(5);
    }

    /// <summary>How many times the shell was actually asked. Tests use it to check the cache.</summary>
    internal int Lookups { get; private set; }

    public Task<string> GetAsync(CancellationToken cancellationToken = default)
    {
        Task<string> task;
        lock (_gate)
        {
            if (_cached is null)
            {
                Lookups++;
                _cached = LookUpAsync();
            }

            task = _cached;
        }

        // The lookup is shared, so one caller's cancellation must not cancel it for everybody.
        return task.WaitAsync(cancellationToken);
    }

    /// <summary>Finds a program by name in the login PATH, for <c>ren4 doctor</c>.</summary>
    public async Task<string?> FindExecutableAsync(string name, CancellationToken cancellationToken = default)
    {
        var path = await GetAsync(cancellationToken).ConfigureAwait(false);
        return ExecutableResolver.Resolve(name, path).Path;
    }

    internal static string ChooseShell(string? candidate)
    {
        if (candidate is { Length: > 0 } && Path.IsPathRooted(candidate) && File.Exists(candidate))
        {
            var name = Path.GetFileName(candidate);
            if (name is "zsh" or "bash" or "sh" or "dash" or "ksh" or "fish")
                return candidate;
        }

        return "/bin/zsh";
    }

    /// <summary>Takes the PATH out of the shell's output, which may include startup noise from rc files.</summary>
    internal static string? ExtractPath(string output)
    {
        var start = output.LastIndexOf(StartMarker, StringComparison.Ordinal);
        if (start < 0)
            return null;
        start += StartMarker.Length;
        var end = output.IndexOf(EndMarker, start, StringComparison.Ordinal);
        if (end < 0)
            return null;
        var path = output[start..end].Trim();
        return path.Length > 0 && path.Contains('/') ? path : null;
    }

    private async Task<string> LookUpAsync()
    {
        // Fixed text, no user input. The shell is interactive so that ~/.zshrc and ~/.bashrc are read.
        var printPath = Path.GetFileName(_shell) == "fish"
            ? $"echo {StartMarker}(string join : $PATH){EndMarker}"
            : $"printf '%s' \"{StartMarker}$PATH{EndMarker}\"";

        var result = await _runner.RunAsync(new ProcessSpec
        {
            FileName = _shell,
            Arguments = ["-l", "-i", "-c", printPath],
            Timeout = _timeout,
            MaxOutputChars = 16 * 1024,
        }).ConfigureAwait(false);

        return (result.Success ? ExtractPath(result.StandardOutput) : null) ?? FallbackPath();
    }

    private static string FallbackPath()
    {
        var entries = new List<string>();
        foreach (var source in new[] { Environment.GetEnvironmentVariable("PATH"), DefaultPath })
        {
            foreach (var entry in (source ?? "").Split(':', StringSplitOptions.RemoveEmptyEntries))
            {
                if (!entries.Contains(entry))
                    entries.Add(entry);
            }
        }

        return string.Join(':', entries);
    }
}
