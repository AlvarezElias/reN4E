using System.Diagnostics;
using System.Text.Json;
using ReN4.Host.Api;
using ReN4.Storage;

namespace ReN4.Host;

/// <summary>
/// <c>&lt;REN4_HOME&gt;/run/host.json</c>: port, PID and secret of the running host, readable only by the
/// owner. It is how <c>ren4 open</c> and other local processes find the host and prove who they are.
/// </summary>
public static class RunFile
{
    public const string FileName = "host.json";

    public static string FolderPath(DataPaths paths) => Path.Combine(paths.Root, "run");

    public static string FilePath(DataPaths paths) => Path.Combine(FolderPath(paths), FileName);

    public static void Write(DataPaths paths, RunInfo info)
    {
        var directory = FolderPath(paths);
        if (!OperatingSystem.IsWindows())
        {
            System.IO.Directory.CreateDirectory(directory, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            File.SetUnixFileMode(directory, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
        else
        {
            System.IO.Directory.CreateDirectory(directory);
        }

        // Created with mode 0600 from the start, so the secret is never readable by others, not even briefly.
        var temp = Path.Combine(directory, $".{FileName}.{Guid.NewGuid():N}.tmp");
        try
        {
            var streamOptions = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write, Share = FileShare.None };
            if (!OperatingSystem.IsWindows())
            {
                streamOptions.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
            }

            using (var stream = new FileStream(temp, streamOptions))
            {
                JsonSerializer.Serialize(stream, info, HostJsonContext.Default.RunInfo);
            }

            File.Move(temp, FilePath(paths), overwrite: true);
        }
        finally
        {
            if (File.Exists(temp))
            {
                File.Delete(temp);
            }
        }
    }

    /// <summary>Null when there is no file or it cannot be read.</summary>
    public static RunInfo? Read(DataPaths paths)
    {
        try
        {
            var info = JsonSerializer.Deserialize(File.ReadAllBytes(FilePath(paths)), HostJsonContext.Default.RunInfo);
            // A hand-edited or corrupt file must not reach code that builds a URL from the port.
            return info is { Port: >= 1 and <= 65535, Secret: not null } ? info : null;
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Removes the file only if it still describes this host (another may have taken over).</summary>
    public static void Delete(DataPaths paths, string secret)
    {
        try
        {
            if (Read(paths) is { } info && info.Secret == secret)
            {
                File.Delete(FilePath(paths));
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }
    }

    /// <summary>
    /// Whether the host that wrote the file is still there. A process that started after the file was written only
    /// reuses the PID (after a crash or a power cut), and must not keep the service from starting.
    /// </summary>
    public static bool IsAlive(RunInfo info)
    {
        try
        {
            using var process = Process.GetProcessById(info.Pid);
            return !process.HasExited && process.StartTime.ToUniversalTime() <= info.StartedAt.UtcDateTime.AddMinutes(1);
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return false;
        }
    }
}
