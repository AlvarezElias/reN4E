using System.Security;
using ReN4.Storage;

namespace ReN4.Host.Service;

public sealed record ServiceStatus(bool Installed, bool Loaded, int? Pid);

/// <summary>
/// The per-user LaunchAgent that keeps <c>ren4 run</c> alive inside the login session. It runs the executable of
/// <c>ren4.app</c> directly, so macOS grants permissions to the app and not to a terminal.
/// </summary>
public sealed class LaunchAgentService(IServiceEnvironment environment, DataPaths paths)
{
    public const string Label = "io.github.alvarezelias.ren4";

    /// <summary>Lets Login Items show "reN4" and its icon instead of the certificate holder's name.</summary>
    public const string BundleId = "io.github.alvarezelias.ren4";

    private const int BootstrapAttempts = 10;

    public string PlistPath => Path.Combine(environment.LaunchAgentsDirectory, Label + ".plist");

    private string Domain => $"gui/{environment.UserId}";

    private string Target => $"{Domain}/{Label}";

    /// <summary>Writes the agent and starts it. Null on success, otherwise the message for the user.</summary>
    public async Task<string?> InstallAsync(CancellationToken cancellationToken)
    {
        if (environment.ExecutablePath is not { } executable || !IsInsideBundle(executable))
        {
            return "El servicio solo se instala desde ren4.app. Ármala e instálala con tools/macos/build-app.sh.";
        }

        try
        {
            Directory.CreateDirectory(environment.LaunchAgentsDirectory);
            Directory.CreateDirectory(paths.LogsDirectory);
            await File.WriteAllTextAsync(PlistPath, BuildPlist(executable), cancellationToken).ConfigureAwait(false);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return "No se pudo escribir el inicio automático: " + e.Message;
        }

        // A loaded agent keeps the old definition until it is removed.
        await LaunchctlAsync(cancellationToken, "bootout", Target).ConfigureAwait(false);
        await LaunchctlAsync(cancellationToken, "enable", Target).ConfigureAwait(false);
        return await BootstrapAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>True when the installed agent is exactly the one this executable would write.</summary>
    public bool IsCurrent() =>
        environment.ExecutablePath is { } executable
        && File.Exists(PlistPath)
        && File.ReadAllText(PlistPath) == BuildPlist(executable);

    public async Task<string?> StartAsync(CancellationToken cancellationToken)
    {
        if (!File.Exists(PlistPath))
        {
            return "El servicio no está instalado. Usa \"ren4 service install\".";
        }

        if ((await StatusAsync(cancellationToken).ConfigureAwait(false)).Loaded)
        {
            var (exit, output) = await LaunchctlAsync(cancellationToken, "kickstart", Target).ConfigureAwait(false);
            return exit == 0 ? null : "macOS no pudo iniciar el servicio: " + output.Trim();
        }

        return await BootstrapAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Stops it until the next login or <c>start</c>; the agent stays installed.</summary>
    public async Task<string?> StopAsync(CancellationToken cancellationToken)
    {
        if (!(await StatusAsync(cancellationToken).ConfigureAwait(false)).Loaded)
        {
            return null;
        }

        var (exit, output) = await LaunchctlAsync(cancellationToken, "bootout", Target).ConfigureAwait(false);
        return exit == 0 ? null : "macOS no pudo detener el servicio: " + output.Trim();
    }

    public async Task<string?> UninstallAsync(CancellationToken cancellationToken)
    {
        if (await StopAsync(cancellationToken).ConfigureAwait(false) is { } error)
        {
            return error;
        }

        try
        {
            File.Delete(PlistPath);
            return null;
        }
        catch (DirectoryNotFoundException)
        {
            return null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return "No se pudo quitar el inicio automático: " + e.Message;
        }
    }

    public async Task<ServiceStatus> StatusAsync(CancellationToken cancellationToken)
    {
        var (exit, output) = await LaunchctlAsync(cancellationToken, "print", Target).ConfigureAwait(false);
        return new ServiceStatus(File.Exists(PlistPath), exit == 0, exit == 0 ? ParsePid(output) : null);
    }

    internal static int? ParsePid(string output)
    {
        foreach (var line in output.Split('\n'))
        {
            var parts = line.Split('=', 2, StringSplitOptions.TrimEntries);
            if (parts is ["pid", var value] && int.TryParse(value, out var pid))
            {
                return pid;
            }
        }

        return null;
    }

    internal static bool IsInsideBundle(string executable) => executable.Contains(".app/Contents/MacOS/", StringComparison.Ordinal);

    internal string BuildPlist(string executable)
    {
        static string Text(string value) => SecurityElement.Escape(value)!;

        // Restarted only after a failure: a clean exit (ren4 told to quit) stays stopped until the next login.
        return $"""
            <?xml version="1.0" encoding="UTF-8"?>
            <!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
            <plist version="1.0">
            <dict>
              <key>Label</key><string>{Label}</string>
              <key>AssociatedBundleIdentifiers</key><array><string>{BundleId}</string></array>
              <key>ProgramArguments</key>
              <array>
                <string>{Text(executable)}</string>
                <string>run</string>
                <string>--no-browser</string>
              </array>
              <key>RunAtLoad</key><true/>
              <key>KeepAlive</key><dict><key>SuccessfulExit</key><false/></dict>
              <key>ThrottleInterval</key><integer>15</integer>
              <key>LimitLoadToSessionType</key><string>Aqua</string>
              <key>ProcessType</key><string>Interactive</string>
              <key>StandardErrorPath</key><string>{Text(Path.Combine(paths.LogsDirectory, "servicio.log"))}</string>
            </dict>
            </plist>

            """;
    }

    private async Task<string?> BootstrapAsync(CancellationToken cancellationToken)
    {
        // bootout returns before the old job is gone, and bootstrap fails until it is.
        for (var attempt = 1; ; attempt++)
        {
            var (exit, output) = await LaunchctlAsync(cancellationToken, "bootstrap", Domain, PlistPath).ConfigureAwait(false);
            if (exit == 0)
            {
                return null;
            }

            if (attempt == BootstrapAttempts)
            {
                return "macOS no pudo iniciar el servicio: " + output.Trim();
            }

            await environment.DelayAsync(TimeSpan.FromMilliseconds(500), cancellationToken).ConfigureAwait(false);
        }
    }

    private Task<(int ExitCode, string Output)> LaunchctlAsync(CancellationToken cancellationToken, params string[] arguments) =>
        environment.LaunchctlAsync(arguments, cancellationToken);
}
