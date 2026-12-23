using ReN4.Core.Actions;
using ReN4.Core.Json;
using ReN4.Core.Model;
using ReN4.Core.Storage;
using ReN4.Core.Validation;

namespace ReN4.Interchange;

public enum ProfileCopyStatus
{
    Copied,
    NotFound,
    AlreadyExists,
    Invalid,
    Failed,
}

/// <param name="Issues">Problems found in the copy. A switch to a profile the user does not have is only a warning.</param>
public sealed record ProfileCopyResult(
    ProfileCopyStatus Status, string? Revision = null, IReadOnlyList<ValidationIssue>? Issues = null, string? Error = null);

/// <summary>
/// Copies a profile between two stores under a new id: templates to profiles and profiles to templates. Like a
/// <c>.ren4</c> package, a copy carries only <c>profile.json</c> and the icons it references.
/// </summary>
public static class ProfileCopier
{
    public static async Task<ProfileCopyResult> CopyAsync(
        IProfileFileStore source, string sourceId, IProfileFileStore target, string id, string name,
        Func<Profile, Profile>? edit = null, CancellationToken cancellationToken = default)
    {
        if (!ProfileValidator.IsValidId(id))
        {
            return new(ProfileCopyStatus.Invalid, Issues: [new(IssueSeverity.Error, "/id", IssueCodes.IdInvalid,
                "El id no es válido: usa minúsculas, números, guion y guion bajo (máximo 64).")]);
        }

        var (original, issue) = await ReadAsync(source, sourceId, cancellationToken).ConfigureAwait(false);
        if (original is null)
        {
            return issue is null ? new(ProfileCopyStatus.NotFound) : new(ProfileCopyStatus.Invalid, Issues: [issue]);
        }

        if (await target.ExistsAsync(id, ProfileSchema.FileName, cancellationToken).ConfigureAwait(false))
        {
            return new(ProfileCopyStatus.AlreadyExists);
        }

        var copy = ProfileCommitter.RemapProfileReferences(original, new Dictionary<string, string> { [sourceId] = id })
            with { Id = id, Name = name };
        copy = edit?.Invoke(copy) ?? copy;

        var assets = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (var file in ProfileActions.IconFiles(copy).Where(ProfileValidator.IsSafeRelativePath).Select(f => f.Replace('\\', '/')))
        {
            if (await source.ReadAsync(sourceId, file, cancellationToken).ConfigureAwait(false) is { } bytes) assets[file] = bytes;
        }

        var known = new HashSet<string>(await target.ListProfilesAsync(cancellationToken).ConfigureAwait(false), StringComparer.Ordinal) { id };
        var issues = ProfileValidator.Validate(copy, ProfileCommitter.OptionsFor(assets, known))
            .Select(i => i.Code == IssueCodes.ProfileNotFound ? i with { Severity = IssueSeverity.Warning } : i)
            .ToList();
        if (issues.HasErrors()) return new(ProfileCopyStatus.Invalid, Issues: issues);

        var json = ProfileCommitter.Serialize(copy);
        var error = await ProfileCommitter.WriteAsync(
            target, [(id, new ProfileBundle { Profile = copy, Assets = assets }, json)], cancellationToken).ConfigureAwait(false);
        return error is null
            ? new(ProfileCopyStatus.Copied, ProfileStore.ComputeRevision(json), issues)
            : new(ProfileCopyStatus.Failed, Error: error);
    }

    /// <summary>The profile, or why it cannot be read. Both are null when it does not exist.</summary>
    public static async Task<(Profile? Profile, ValidationIssue? Issue)> ReadAsync(
        IProfileFileStore store, string id, CancellationToken cancellationToken = default)
    {
        if (!ProfileValidator.IsValidId(id)
            || await store.ReadAsync(id, ProfileSchema.FileName, cancellationToken).ConfigureAwait(false) is not { } bytes)
        {
            return (null, null);
        }

        return ProfileJson.TryParseNode(bytes, out var node, out var issue) && ProfileJson.TryDeserialize(node!, out var profile, out issue)
            ? (profile, null)
            : (null, issue);
    }

    /// <summary>
    /// Empties the values that may hold keys or passwords: the profile's variables and the environment of its commands.
    /// The names stay, so it is clear what has to be filled in.
    /// </summary>
    public static Profile WithoutPrivateValues(Profile profile) =>
        ProfileActions.Rewrite(profile, (_, action) => WithoutPrivateValues(action)) with { Variables = Emptied(profile.Variables) };

    private static ProfileAction WithoutPrivateValues(ProfileAction action) => action switch
    {
        ProcessRunAction { Env: { } env } process => process with { Env = Emptied(env) },
        SequenceAction { Steps: { } steps } sequence => sequence with { Steps = steps.Select(WithoutPrivateValues).ToList() },
        _ => action,
    };

    private static Dictionary<string, string>? Emptied(IReadOnlyDictionary<string, string>? values) =>
        values?.Keys.ToDictionary(key => key, _ => "");
}
