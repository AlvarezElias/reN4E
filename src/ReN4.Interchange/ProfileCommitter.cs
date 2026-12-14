using ReN4.Core.Actions;
using ReN4.Core.Json;
using ReN4.Core.Model;
using ReN4.Core.Storage;
using ReN4.Core.Validation;

namespace ReN4.Interchange;

/// <summary>Hands out profile ids that do not collide: <c>id</c>, then <c>id-2</c>, <c>id-3</c>, ...</summary>
internal sealed class IdAllocator(IEnumerable<string> taken)
{
    private readonly HashSet<string> _taken = new(taken, StringComparer.Ordinal);

    public string Allocate(string desired)
    {
        if (_taken.Add(desired)) return desired;
        for (var n = 2; ; n++)
        {
            var suffix = "-" + n;
            var candidate = (desired.Length + suffix.Length > 64 ? desired[..(64 - suffix.Length)] : desired) + suffix;
            if (_taken.Add(candidate)) return candidate;
        }
    }
}

internal static class ProfileCommitter
{
    /// <summary>
    /// Writes every asset first and every <c>profile.json</c> last. A profile folder without
    /// <c>profile.json</c> is not listed by the store, so a failure while copying assets leaves
    /// nothing visible. Returns an error text, or null on success.
    /// </summary>
    public static async Task<string?> WriteAsync(
        IProfileFileStore store,
        IReadOnlyList<(string Id, ProfileBundle Bundle, byte[] Json)> items,
        CancellationToken cancellationToken)
    {
        try
        {
            foreach (var (id, bundle, _) in items)
            {
                foreach (var (path, bytes) in bundle.Assets)
                {
                    await store.WriteAtomicAsync(id, path, bytes, cancellationToken).ConfigureAwait(false);
                }
            }

            foreach (var (id, _, json) in items)
            {
                await store.WriteAtomicAsync(id, ProfileSchema.FileName, json, cancellationToken).ConfigureAwait(false);
            }

            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return $"No se pudo guardar el perfil: {ex.Message}";
        }
    }

    /// <summary>What <see cref="WriteEachAsync"/> managed to write.</summary>
    /// <param name="Error">Why it stopped, or null.</param>
    /// <param name="Written">Ids of the profiles whose <c>profile.json</c> was written, in order.</param>
    internal sealed record WriteOutcome(string? Error, IReadOnlyList<string> Written);

    /// <summary>
    /// Writes one profile after another (its assets, then its <c>profile.json</c>) and stops at the first failure, so what
    /// was written before it is whole and the caller can say exactly which profiles made it. It is not transactional.
    /// </summary>
    public static async Task<WriteOutcome> WriteEachAsync(
        IProfileFileStore store,
        IReadOnlyList<(string Id, ProfileBundle Bundle, byte[] Json)> items,
        CancellationToken cancellationToken)
    {
        var written = new List<string>();
        foreach (var (id, bundle, json) in items)
        {
            try
            {
                foreach (var (path, bytes) in bundle.Assets)
                {
                    await store.WriteAtomicAsync(id, path, bytes, cancellationToken).ConfigureAwait(false);
                }

                await store.WriteAtomicAsync(id, ProfileSchema.FileName, json, cancellationToken).ConfigureAwait(false);
                written.Add(id);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
            {
                return new WriteOutcome($"No se pudo guardar el perfil \"{id}\": {ex.Message}", written);
            }
        }

        return new WriteOutcome(null, written);
    }

    /// <summary>Replaces <c>profile.switch</c> targets (also inside sequences) according to <paramref name="renames"/>.</summary>
    public static Profile RemapProfileReferences(Profile profile, IReadOnlyDictionary<string, string> renames)
    {
        if (renames.Count == 0) return profile;
        return ProfileActions.Rewrite(profile, (_, action) => Remap(action, renames));
    }

    private static ProfileAction Remap(ProfileAction action, IReadOnlyDictionary<string, string> renames) =>
        action switch
        {
            ProfileSwitchAction { Profile: { } p } s when renames.TryGetValue(p, out var to) => s with { Profile = to },
            SequenceAction { Steps: { } steps } seq => seq with { Steps = steps.Select(s => Remap(s, renames)).ToList() },
            _ => action,
        };

    public static ValidationOptions OptionsFor(IReadOnlyDictionary<string, byte[]> assets, IReadOnlySet<string> knownProfiles) =>
        new()
        {
            AssetExists = path => assets.ContainsKey(path.Replace('\\', '/')),
            KnownProfileIds = knownProfiles,
        };

    public static byte[] Serialize(Profile profile) => ProfileJson.ToFileBytes(profile);
}
