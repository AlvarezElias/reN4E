using System.Collections.Concurrent;
using ReN4.Core.Model;
using ReN4.Core.Storage;

namespace ReN4.Host.Profiles;

/// <summary>Profiles held in memory: where the packages embedded in the program are opened.</summary>
internal sealed class MemoryProfileStore : IProfileFileStore
{
    private readonly ConcurrentDictionary<(string Id, string Path), byte[]> _files = new();

    public Task<byte[]?> ReadAsync(string profileId, string relativePath, CancellationToken cancellationToken = default) =>
        Task.FromResult(_files.GetValueOrDefault((profileId, relativePath)));

    public Task WriteAtomicAsync(string profileId, string relativePath, ReadOnlyMemory<byte> content, CancellationToken cancellationToken = default)
    {
        _files[(profileId, relativePath)] = content.ToArray();
        return Task.CompletedTask;
    }

    public Task<bool> ExistsAsync(string profileId, string relativePath, CancellationToken cancellationToken = default) =>
        Task.FromResult(_files.ContainsKey((profileId, relativePath)));

    public Task<IReadOnlyList<string>> ListProfilesAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<string>>(
            [.. _files.Keys.Where(k => k.Path == ProfileSchema.FileName).Select(k => k.Id).Order(StringComparer.Ordinal)]);
}
