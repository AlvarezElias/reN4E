using ReN4.Core.Model;
using ReN4.Core.Runtime;

namespace ReN4.Host.Profiles;

/// <summary>
/// Decides which sensitive actions a save from the editor approves. Only what the user typed in the editor
/// qualifies: anything that was already in the previous file (imported, edited by hand, or just moved or
/// re-keyed by a variable change) keeps asking for approval.
/// </summary>
public static class SaveApprovals
{
    /// <param name="saved">The profile that was just written.</param>
    /// <param name="previous">
    /// The file that was replaced, parsed. Null for a new profile; an existing file that could not be read
    /// is passed as <paramref name="previousUnreadable"/> and nothing is approved, because there is nothing to compare with.
    /// </param>
    /// <param name="olderVersions">
    /// Earlier versions of the profile (the history), read only if something is still a candidate. The editor keeps undo and
    /// clipboard across saves, so an action deleted in one save can come back in a later one; anything that was pending in
    /// any of them stays pending. Versions whose action is approved today do not count, so changing a variable of an action the
    /// user wrote still works.
    /// </param>
    /// <param name="isApproved">Whether an approval key is already approved for the current user.</param>
    public static IReadOnlyList<SensitiveAction> Select(
        Profile saved, Profile? previous, bool previousUnreadable, Func<string, bool> isApproved,
        Func<IEnumerable<Profile>>? olderVersions = null)
    {
        if (previousUnreadable)
        {
            return [];
        }

        var candidates = SensitiveActions.Collect(saved).Where(a => a.Approvable && !isApproved(a.Key)).ToList();
        if (previous is null)
        {
            return candidates;
        }

        var before = SensitiveActions.Collect(previous);
        var knownKeys = before.Select(a => a.Key).ToHashSet(StringComparer.Ordinal);
        // The action's own JSON, variables not expanded: a pending action stays pending if only a variable it
        // uses (or its position) changed, because its text is still the one that arrived without approval.
        var pendingJson = before.Where(a => !isApproved(a.Key)).Select(Json).ToHashSet(StringComparer.Ordinal);
        var fresh = candidates.Where(a => !knownKeys.Contains(a.Key) && !pendingJson.Contains(Json(a))).ToList();
        if (fresh.Count == 0 || olderVersions is null)
        {
            return fresh;
        }

        foreach (var version in olderVersions())
        {
            foreach (var old in SensitiveActions.Collect(version).Where(a => !isApproved(a.Key)))
            {
                pendingJson.Add(Json(old));
            }

            fresh = fresh.Where(a => !pendingJson.Contains(Json(a))).ToList();
            if (fresh.Count == 0)
            {
                break;
            }
        }

        return fresh;
    }

    private static string Json(SensitiveAction action) =>
        ApprovalKey.ActionJson(action.Action);
}
