namespace ReN4.Core.Storage;

/// <summary>
/// File access for profiles, so the browser can plug in its own implementation.
/// Paths are logical: a profile id plus a path relative to its folder.
/// </summary>
public interface IProfileFileStore
{
    /// <summary>Returns null when the file does not exist.</summary>
    Task<byte[]?> ReadAsync(string profileId, string relativePath, CancellationToken cancellationToken = default);

    /// <summary>Replaces the file atomically: readers see the old or the new content, never a mix.</summary>
    Task WriteAtomicAsync(string profileId, string relativePath, ReadOnlyMemory<byte> content, CancellationToken cancellationToken = default);

    Task<bool> ExistsAsync(string profileId, string relativePath, CancellationToken cancellationToken = default);

    /// <summary>Ids of the profile folders that contain a <c>profile.json</c>.</summary>
    Task<IReadOnlyList<string>> ListProfilesAsync(CancellationToken cancellationToken = default);
}
