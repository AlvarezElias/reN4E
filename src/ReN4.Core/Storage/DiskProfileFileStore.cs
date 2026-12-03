using System.Runtime.Versioning;
using ReN4.Core.Model;
using ReN4.Core.Validation;

namespace ReN4.Core.Storage;

/// <summary>Profiles on disk: <c>&lt;root&gt;/&lt;profileId&gt;/profile.json</c>. Not available in the browser.</summary>
[UnsupportedOSPlatform("browser")]
public sealed class DiskProfileFileStore(string rootDirectory) : IProfileFileStore
{
    private readonly string _root = Path.GetFullPath(rootDirectory);

    public async Task<byte[]?> ReadAsync(string profileId, string relativePath, CancellationToken cancellationToken = default)
    {
        var path = Resolve(profileId, relativePath);
        if (!File.Exists(path)) return null;
        try
        {
            return await File.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false);
        }
        catch (FileNotFoundException)
        {
            return null;
        }
    }

    public Task<bool> ExistsAsync(string profileId, string relativePath, CancellationToken cancellationToken = default) =>
        Task.FromResult(File.Exists(Resolve(profileId, relativePath)));

    public Task<IReadOnlyList<string>> ListProfilesAsync(CancellationToken cancellationToken = default)
    {
        IReadOnlyList<string> ids = Directory.Exists(_root)
            ? Directory.EnumerateDirectories(_root)
                .Where(d => File.Exists(Path.Combine(d, ProfileSchema.FileName)))
                .Select(d => Path.GetFileName(d))
                .Where(ProfileValidator.IsValidId)
                .Order(StringComparer.Ordinal)
                .ToList()
            : [];
        return Task.FromResult(ids);
    }

    public async Task WriteAtomicAsync(string profileId, string relativePath, ReadOnlyMemory<byte> content, CancellationToken cancellationToken = default)
    {
        var target = Resolve(profileId, relativePath);
        var directory = Path.GetDirectoryName(target)!;
        Directory.CreateDirectory(directory);

        var temp = Path.Combine(directory, $".{Path.GetFileName(target)}.{Guid.NewGuid():N}.tmp");
        try
        {
            await using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                await stream.WriteAsync(content, cancellationToken).ConfigureAwait(false);
                await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
                stream.Flush(flushToDisk: true);
            }

            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(temp, UnixFileMode.UserRead | UnixFileMode.UserWrite);
            }

            File.Move(temp, target, overwrite: true);
        }
        finally
        {
            if (File.Exists(temp)) File.Delete(temp);
        }
    }

    private string Resolve(string profileId, string relativePath)
    {
        if (!ProfileValidator.IsValidId(profileId))
        {
            throw new ArgumentException("Id de perfil no válido.", nameof(profileId));
        }

        if (!ProfileValidator.IsSafeRelativePath(relativePath))
        {
            throw new ArgumentException("La ruta debe ser relativa y quedarse dentro del perfil.", nameof(relativePath));
        }

        return Path.Combine(_root, profileId, relativePath.Replace('\\', '/'));
    }
}
