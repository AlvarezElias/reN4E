using ReN4.Core.Runtime;
using ReN4.Core.Validation;
using ReN4.Storage;

namespace ReN4.Host.Profiles;

/// <summary>Summaries of the current user's profiles: errors, warnings and approvals still pending.</summary>
public sealed class ProfileCatalog(Ren4Database db, UserWorkspace workspace)
{
    public async Task<IReadOnlyList<ProfileSummary>> SummarizeAsync(CancellationToken cancellationToken = default)
    {
        var current = workspace.Current;
        var ids = await current.Files.ListProfilesAsync(cancellationToken).ConfigureAwait(false);
        var summaries = new List<ProfileSummary>(ids.Count);
        foreach (var id in ids)
        {
            summaries.Add(await SummarizeAsync(current, id, cancellationToken).ConfigureAwait(false));
        }

        return summaries;
    }

    public async Task<ProfileSummary> SummarizeAsync(Workspace current, string id, CancellationToken cancellationToken = default)
    {
        var load = await current.Store.LoadAsync(id, cancellationToken).ConfigureAwait(false);
        var pending = load.Profile is null
            ? 0
            : SensitiveActions.Collect(load.Profile).Count(a => a.Approvable && !db.Approvals.IsApproved(current.UserId, a.Key));
        return new ProfileSummary
        {
            Id = id,
            Name = load.Profile?.Name is { Length: > 0 } name ? name : id,
            Revision = load.Revision,
            Errors = load.Issues.Count(i => i.Severity == IssueSeverity.Error),
            Warnings = load.Issues.Count(i => i.Severity == IssueSeverity.Warning),
            PendingApprovals = pending,
        };
    }
}
