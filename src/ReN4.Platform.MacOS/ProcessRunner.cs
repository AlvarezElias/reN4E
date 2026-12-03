using System.ComponentModel;
using System.Diagnostics;
using System.Text;

namespace ReN4.Platform.MacOS;

/// <summary>What to run. Arguments are passed one by one: no shell ever parses them.</summary>
public sealed record ProcessSpec
{
    public required string FileName { get; init; }

    public IReadOnlyList<string> Arguments { get; init; } = [];

    public string? WorkingDirectory { get; init; }

    /// <summary>Variables added to the inherited environment. A null value removes the variable.</summary>
    public IReadOnlyDictionary<string, string?>? Environment { get; init; }

    public TimeSpan Timeout { get; init; } = TimeSpan.FromSeconds(30);

    /// <summary>Limit per stream, in characters. The rest is read and discarded so the child never blocks on a full pipe.</summary>
    public int MaxOutputChars { get; init; } = 64 * 1024;

    /// <summary>Runs with the PATH of the user's login shell (apps launched from Finder do not inherit the terminal's).</summary>
    public bool UseLoginShellPath { get; init; }
}

public sealed record ProcessResult(
    int? ExitCode,
    bool TimedOut,
    bool Canceled,
    string StandardOutput,
    string StandardError,
    bool OutputTruncated,
    string? StartError,
    TimeSpan Elapsed)
{
    public bool Success => StartError is null && !TimedOut && !Canceled && ExitCode == 0;

    /// <summary>A one-line explanation for the user, without the program's output.</summary>
    public string Describe() => this switch
    {
        { StartError: { } error } => error,
        { TimedOut: true } => "El proceso superó el tiempo límite y se detuvo.",
        { Canceled: true } => "El proceso se canceló.",
        { ExitCode: 0 } => "Listo.",
        { ExitCode: { } code } => $"El proceso terminó con código {code}.",
        _ => "El proceso terminó sin código de salida.",
    };

    internal static ProcessResult Failed(string error) => new(null, false, false, "", "", false, error, TimeSpan.Zero);
}

public interface IProcessRunner
{
    Task<ProcessResult> RunAsync(ProcessSpec spec, CancellationToken cancellationToken = default);
}

/// <summary>
/// Runs a program without a shell. On timeout or cancellation the whole process tree is killed.
/// Grandchildren that already detached themselves (double fork) are re-parented to launchd and cannot be found.
/// </summary>
public sealed class ProcessRunner : IProcessRunner
{
    private static readonly TimeSpan OutputGrace = TimeSpan.FromSeconds(2);

    private readonly ILoginShellPath? _loginShellPath;

    public ProcessRunner(ILoginShellPath? loginShellPath = null) => _loginShellPath = loginShellPath;

    public async Task<ProcessResult> RunAsync(ProcessSpec spec, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(spec);
        if (string.IsNullOrWhiteSpace(spec.FileName))
            return ProcessResult.Failed("Falta el programa que se debe ejecutar.");
        if (spec.Timeout <= TimeSpan.Zero)
            return ProcessResult.Failed("El tiempo límite debe ser mayor que cero.");
        if (spec.WorkingDirectory is { } directory && !Directory.Exists(directory))
            return ProcessResult.Failed($"La carpeta de trabajo no existe: {directory}");
        if (cancellationToken.IsCancellationRequested)
            return new ProcessResult(null, false, true, "", "", false, null, TimeSpan.Zero);

        var environment = await BuildEnvironmentAsync(spec, cancellationToken).ConfigureAwait(false);
        environment.TryGetValue("PATH", out var path);
        var resolved = ExecutableResolver.Resolve(spec.FileName, path ?? System.Environment.GetEnvironmentVariable("PATH"));
        if (resolved.Error is { } resolveError)
            return ProcessResult.Failed(resolveError);

        var startInfo = new ProcessStartInfo(resolved.Path!)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        if (spec.WorkingDirectory is not null)
            startInfo.WorkingDirectory = spec.WorkingDirectory;
        foreach (var argument in spec.Arguments)
            startInfo.ArgumentList.Add(argument);
        startInfo.Environment.Clear();
        foreach (var (key, value) in environment)
            startInfo.Environment[key] = value;

        var stopwatch = Stopwatch.StartNew();
        using var process = new Process { StartInfo = startInfo };
        try
        {
            process.Start();
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException or IOException)
        {
            return ProcessResult.Failed($"No se pudo iniciar '{spec.FileName}': {e.Message}");
        }

        var output = new BoundedCapture(process.StandardOutput, spec.MaxOutputChars);
        var error = new BoundedCapture(process.StandardError, spec.MaxOutputChars);
        try
        {
            // The child gets an empty stdin: nothing here ever waits for input.
            process.StandardInput.Close();
        }
        catch (IOException)
        {
            // The program already closed it.
        }

        using var timeoutSource = new CancellationTokenSource(spec.Timeout);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeoutSource.Token);
        var timedOut = false;
        var canceled = false;
        try
        {
            await process.WaitForExitAsync(linked.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            canceled = cancellationToken.IsCancellationRequested;
            timedOut = !canceled;
            KillTree(process);
            try
            {
                await process.WaitForExitAsync(CancellationToken.None).WaitAsync(OutputGrace).ConfigureAwait(false);
            }
            catch (TimeoutException)
            {
                // The kernel did not reap it yet; the result below still says it timed out or was canceled.
            }
        }

        // A background child that inherited the pipes would keep them open: do not wait for it forever.
        try
        {
            await Task.WhenAll(output.Completion, error.Completion).WaitAsync(OutputGrace).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            // Return what was read so far.
        }

        stopwatch.Stop();
        int? exitCode = null;
        if (!timedOut && !canceled && process.HasExited)
            exitCode = process.ExitCode;

        return new ProcessResult(
            exitCode, timedOut, canceled, output.Text, error.Text, output.Truncated || error.Truncated, null, stopwatch.Elapsed);
    }

    private async Task<Dictionary<string, string>> BuildEnvironmentAsync(ProcessSpec spec, CancellationToken cancellationToken)
    {
        var environment = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (System.Collections.DictionaryEntry entry in System.Environment.GetEnvironmentVariables())
        {
            if (entry.Key is string key && entry.Value is string value)
                environment[key] = value;
        }

        if (spec.UseLoginShellPath && _loginShellPath is not null)
            environment["PATH"] = await _loginShellPath.GetAsync(cancellationToken).ConfigureAwait(false);

        if (spec.Environment is not null)
        {
            foreach (var (key, value) in spec.Environment)
            {
                if (value is null)
                    environment.Remove(key);
                else
                    environment[key] = value;
            }
        }

        return environment;
    }

    private static void KillTree(Process process)
    {
        try
        {
            process.Kill(entireProcessTree: true);
        }
        catch (Exception e) when (e is InvalidOperationException or Win32Exception or NotSupportedException)
        {
            // Already gone.
        }
    }

    /// <summary>Reads a stream to its end, keeping only the first characters.</summary>
    private sealed class BoundedCapture
    {
        private readonly StringBuilder _text = new();
        private readonly Lock _gate = new();
        private readonly int _limit;
        private bool _truncated;

        public BoundedCapture(StreamReader reader, int limit)
        {
            _limit = Math.Max(0, limit);
            Completion = Task.Run(() => ReadAsync(reader));
        }

        public Task Completion { get; }

        public string Text
        {
            get
            {
                lock (_gate)
                    return _text.ToString();
            }
        }

        public bool Truncated
        {
            get
            {
                lock (_gate)
                    return _truncated;
            }
        }

        private async Task ReadAsync(StreamReader reader)
        {
            var buffer = new char[4096];
            try
            {
                int read;
                while ((read = await reader.ReadAsync(buffer).ConfigureAwait(false)) > 0)
                {
                    lock (_gate)
                    {
                        var room = _limit - _text.Length;
                        if (room > 0)
                            _text.Append(buffer, 0, Math.Min(read, room));
                        if (read > room)
                            _truncated = true;
                    }
                }
            }
            catch (Exception e) when (e is IOException or ObjectDisposedException or InvalidOperationException)
            {
                // The process was killed or disposed: keep what was read.
            }
        }
    }
}

/// <summary>Finds an executable the way a shell would, without running one.</summary>
internal static class ExecutableResolver
{
    public static (string? Path, string? Error) Resolve(string fileName, string? pathVariable)
    {
        if (fileName.Contains('/'))
            return Check(fileName, fileName);

        foreach (var directory in (pathVariable ?? "").Split(':', StringSplitOptions.RemoveEmptyEntries))
        {
            var candidate = System.IO.Path.Combine(directory, fileName);
            if (File.Exists(candidate) && IsExecutable(candidate))
                return (candidate, null);
        }

        return (null, $"No se encontró el programa '{fileName}' en el PATH. Usa una ruta absoluta o define PATH.");
    }

    private static (string? Path, string? Error) Check(string path, string shown)
    {
        if (!File.Exists(path))
            return (null, $"No existe el programa: {shown}");
        return IsExecutable(path) ? (path, null) : (null, $"El archivo no tiene permiso de ejecución: {shown}");
    }

    /// <summary>True when any execute bit is set. Only Unix has them: elsewhere every file passes.</summary>
    internal static bool IsExecutable(string path)
    {
        if (OperatingSystem.IsWindows())
            return true;
        var mode = File.GetUnixFileMode(path);
        return (mode & (UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute)) != 0;
    }
}
