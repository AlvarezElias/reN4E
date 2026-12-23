namespace ReN4.Storage;

/// <summary>Folder layout of the local data. See docs/datos-y-usuarios.md.</summary>
public sealed class DataPaths
{
    public const string HomeVariable = "REN4_HOME";

    private const UnixFileMode OwnerOnly =
        UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;

    private DataPaths(string root) => Root = Path.GetFullPath(root);

    public string Root { get; }

    public string DatabaseFile => Path.Combine(Root, "ren4.db");

    public string UsersDirectory => Path.Combine(Root, "users");

    public string BackupsDirectory => Path.Combine(Root, "backups");

    public string LogsDirectory => Path.Combine(Root, "logs");

    public static DataPaths FromRoot(string root) => new(root);

    /// <summary><c>REN4_HOME</c> if set, otherwise <c>~/Library/Application Support/reN4</c>.</summary>
    public static DataPaths Resolve(Func<string, string?>? getEnvironmentVariable = null)
    {
        getEnvironmentVariable ??= Environment.GetEnvironmentVariable;
        var custom = getEnvironmentVariable(HomeVariable);
        if (!string.IsNullOrWhiteSpace(custom))
        {
            return new DataPaths(custom);
        }

        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return new DataPaths(Path.Combine(home, "Library", "Application Support", "reN4"));
    }

    public string UserDirectory(string userId) => Path.Combine(UsersDirectory, RequireValid(userId));

    public string ProfilesDirectory(string userId) => Path.Combine(UserDirectory(userId), "profiles");

    /// <summary><c>users/&lt;id&gt;/iconpacks</c>: one folder per installed icon pack.</summary>
    public string IconPacksDirectory(string userId) => Path.Combine(UserDirectory(userId), "iconpacks");

    /// <summary><c>users/&lt;id&gt;/templates</c>: one folder per template the user saved.</summary>
    public string TemplatesDirectory(string userId) => Path.Combine(UserDirectory(userId), "templates");

    public string SettingsFile(string userId) => Path.Combine(UserDirectory(userId), "settings.json");

    /// <summary>Creates the root, <c>users</c>, <c>backups</c> and <c>logs</c> folders (mode 0700).</summary>
    public void EnsureCreated()
    {
        EnsureDirectory(Root);
        EnsureDirectory(UsersDirectory);
        EnsureDirectory(BackupsDirectory);
        EnsureDirectory(LogsDirectory);
    }

    /// <summary>Creates <c>users/&lt;id&gt;/profiles</c> (mode 0700).</summary>
    public void EnsureUserDirectories(string userId)
    {
        EnsureCreated();
        EnsureDirectory(UserDirectory(userId));
        EnsureDirectory(ProfilesDirectory(userId));
    }

    /// <summary>Creates <c>users/&lt;id&gt;/iconpacks</c> (mode 0700) and returns it.</summary>
    public string EnsureIconPacksDirectory(string userId)
    {
        EnsureUserDirectories(userId);
        var path = IconPacksDirectory(userId);
        EnsureDirectory(path);
        return path;
    }

    /// <summary>Creates <c>users/&lt;id&gt;/templates</c> (mode 0700).</summary>
    public void EnsureTemplatesDirectory(string userId)
    {
        EnsureUserDirectories(userId);
        EnsureDirectory(TemplatesDirectory(userId));
    }

    /// <summary>Creates a folder owned by the user only (mode 0700), regardless of the umask.</summary>
    public static void CreateOwnerOnlyDirectory(string path) => EnsureDirectory(path);

    /// <summary>Makes a file readable and writable by the user only (mode 0600).</summary>
    public static void RestrictFilePath(string path) => RestrictFile(path);

    internal static void RestrictFile(string path)
    {
        if (!OperatingSystem.IsWindows() && File.Exists(path))
        {
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
    }

    private static void EnsureDirectory(string path)
    {
        if (OperatingSystem.IsWindows())
        {
            Directory.CreateDirectory(path);
            return;
        }

        // The mode is applied explicitly so it does not depend on the process umask.
        if (!Directory.Exists(path))
        {
            Directory.CreateDirectory(path, OwnerOnly);
        }

        File.SetUnixFileMode(path, OwnerOnly);
    }

    private static string RequireValid(string userId) =>
        UserId.IsValid(userId)
            ? userId
            : throw new ArgumentException("Id de usuario inválido: use de 1 a 32 caracteres entre a-z, 0-9 y guion.", nameof(userId));
}
