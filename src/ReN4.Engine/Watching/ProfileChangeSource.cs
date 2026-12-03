namespace ReN4.Engine.Watching;

/// <summary>Tells the engine that files of a profile changed. Debouncing is the engine's job.</summary>
public interface IProfileChangeSource : IDisposable
{
    /// <summary>Raised on any thread with the profile folder name; an empty string means "anything may have changed".</summary>
    event Action<string>? Changed;
}

/// <summary>Watches a user's profiles folder, including icons, with <see cref="FileSystemWatcher"/>.</summary>
public sealed class FileSystemProfileWatcher : IProfileChangeSource
{
    private readonly FileSystemWatcher _watcher;
    private readonly string _root;

    public FileSystemProfileWatcher(string profilesDirectory)
    {
        _root = Path.GetFullPath(profilesDirectory);
        Directory.CreateDirectory(_root);
        _watcher = new FileSystemWatcher(_root)
        {
            IncludeSubdirectories = true,
            NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size,
        };
        _watcher.Created += (_, e) => Notify(e.FullPath);
        _watcher.Changed += (_, e) => Notify(e.FullPath);
        _watcher.Deleted += (_, e) => Notify(e.FullPath);
        _watcher.Renamed += (_, e) =>
        {
            Notify(e.OldFullPath);
            Notify(e.FullPath);
        };
        _watcher.Error += (_, _) => Changed?.Invoke("");
        _watcher.EnableRaisingEvents = true;
    }

    public event Action<string>? Changed;

    public void Dispose()
    {
        _watcher.EnableRaisingEvents = false;
        _watcher.Dispose();
    }

    private void Notify(string fullPath)
    {
        var relative = Path.GetRelativePath(_root, fullPath);
        if (relative == "." || relative.StartsWith("..", StringComparison.Ordinal))
        {
            return;
        }

        var parts = relative.Split(Path.DirectorySeparatorChar);
        // Atomic saves write ".profile.json.<guid>.tmp" first: that is not a change worth reloading for.
        if (parts[^1].StartsWith('.') && parts[^1].EndsWith(".tmp", StringComparison.Ordinal))
        {
            return;
        }

        Changed?.Invoke(parts[0]);
    }
}
