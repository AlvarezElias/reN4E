using ReN4.Core.Storage;

namespace ReN4.Host.Profiles;

/// <summary>
/// Profiles on disk whose links are not followed: a file that is a link, or sits behind one, does not exist. Copying
/// or showing a template can never bring in something from outside its folder.
/// </summary>
internal sealed class ContainedProfileStore(string root) : IProfileFileStore
{
    private readonly DiskProfileFileStore _disk = new(root);

    public Task<byte[]?> ReadAsync(string profileId, string relativePath, CancellationToken cancellationToken = default) =>
        IsLinked(profileId, relativePath) ? Task.FromResult<byte[]?>(null) : _disk.ReadAsync(profileId, relativePath, cancellationToken);

    public Task<bool> ExistsAsync(string profileId, string relativePath, CancellationToken cancellationToken = default) =>
        _disk.ExistsAsync(profileId, relativePath, cancellationToken);

    public Task WriteAtomicAsync(string profileId, string relativePath, ReadOnlyMemory<byte> content, CancellationToken cancellationToken = default) =>
        _disk.WriteAtomicAsync(profileId, relativePath, content, cancellationToken);

    public Task<IReadOnlyList<string>> ListProfilesAsync(CancellationToken cancellationToken = default) =>
        _disk.ListProfilesAsync(cancellationToken);

    private bool IsLinked(string profileId, string relativePath) =>
        ProfileService.PassesThroughLink(root, Path.Combine(root, profileId, relativePath.Replace('\\', '/')));
}
