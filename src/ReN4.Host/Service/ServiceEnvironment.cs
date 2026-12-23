using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace ReN4.Host.Service;

/// <summary>What the service and app commands touch on the machine. Tests replace all of it.</summary>
public interface IServiceEnvironment
{
    string LaunchAgentsDirectory { get; }

    /// <summary>The running program; only an executable inside <c>ren4.app</c> can be installed.</summary>
    string? ExecutablePath { get; }

    uint UserId { get; }

    Task<(int ExitCode, string Output)> LaunchctlAsync(IReadOnlyList<string> arguments, CancellationToken cancellationToken);

    Task DelayAsync(TimeSpan delay, CancellationToken cancellationToken);

    /// <summary>A visible message for the app opened from Finder, which has no console.</summary>
    Task AlertAsync(string message, CancellationToken cancellationToken);
}

public sealed class SystemServiceEnvironment : IServiceEnvironment
{
    public string LaunchAgentsDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Library", "LaunchAgents");

    public string? ExecutablePath => Environment.ProcessPath;

    public uint UserId => OperatingSystem.IsWindows() ? 0 : GetUid();

    public Task<(int ExitCode, string Output)> LaunchctlAsync(IReadOnlyList<string> arguments, CancellationToken cancellationToken) =>
        RunAsync("/bin/launchctl", arguments, cancellationToken);

    public Task DelayAsync(TimeSpan delay, CancellationToken cancellationToken) => Task.Delay(delay, cancellationToken);

    public async Task AlertAsync(string message, CancellationToken cancellationToken) =>
        // The message travels as argv, never inside the script text.
        await RunAsync(
            "/usr/bin/osascript",
            ["-e", "on run argv", "-e", "display alert \"reN4\" message (item 1 of argv)", "-e", "end run", message],
            cancellationToken).ConfigureAwait(false);

    private static async Task<(int ExitCode, string Output)> RunAsync(string program, IReadOnlyList<string> arguments, CancellationToken cancellationToken)
    {
        var info = new ProcessStartInfo(program) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var argument in arguments)
        {
            info.ArgumentList.Add(argument);
        }

        try
        {
            using var process = Process.Start(info)!;
            var output = process.StandardOutput.ReadToEndAsync(cancellationToken);
            var error = process.StandardError.ReadToEndAsync(cancellationToken);
            await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
            return (process.ExitCode, await output.ConfigureAwait(false) + await error.ConfigureAwait(false));
        }
        catch (Win32Exception e)
        {
            return (127, e.Message);
        }
    }

    [DllImport("libc", EntryPoint = "getuid")]
    private static extern uint GetUid();
}
