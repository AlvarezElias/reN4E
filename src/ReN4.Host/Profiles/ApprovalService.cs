using ReN4.Core.Model;
using ReN4.Core.Storage;
using ReN4.Core.Validation;
using ReN4.Host.Api;
using ReN4.Storage;

namespace ReN4.Host.Profiles;

/// <summary>
/// Approvals of sensitive actions for the current user. They are stored in the database, keyed by
/// <see cref="ReN4.Core.Runtime.ApprovalKey"/>, never in the profile.
/// </summary>
public sealed class ApprovalService(Ren4Database db, UserWorkspace workspace)
{
    public async Task<ServiceResult<IReadOnlyList<ApprovalItem>>> ListAsync(string profileId, CancellationToken ct = default)
    {
        var loaded = await LoadAsync(profileId, ct).ConfigureAwait(false);
        if (!loaded.IsOk)
        {
            return ServiceResult<IReadOnlyList<ApprovalItem>>.Fail(loaded.Status, loaded.Message!, loaded.Issues);
        }

        var userId = workspace.Current.UserId;
        IReadOnlyList<ApprovalItem> items = SensitiveActions.Collect(loaded.Value!)
            .Select(a => new ApprovalItem(
                a.Path, a.PageId, a.Control, a.Slot, a.Action.Type, a.Summary, db.Approvals.IsApproved(userId, a.Key), a.Approvable))
            .ToList();
        return ServiceResult<IReadOnlyList<ApprovalItem>>.Ok(items);
    }

    /// <summary>Approves (or revokes) the sensitive action at <paramref name="path"/>, a JSON Pointer to its slot.</summary>
    public async Task<ServiceResult<bool>> SetAsync(string profileId, string? path, bool approve, CancellationToken ct = default)
    {
        var loaded = await LoadAsync(profileId, ct).ConfigureAwait(false);
        if (!loaded.IsOk)
        {
            return ServiceResult<bool>.Fail(loaded.Status, loaded.Message!, loaded.Issues);
        }

        var action = SensitiveActions.Collect(loaded.Value!).FirstOrDefault(a => a.Path == path);
        if (action is null)
        {
            return ServiceResult<bool>.Fail(ServiceStatus.NotFound, "Esa ruta no corresponde a una acción sensible del perfil.");
        }

        if (!action.Approvable)
        {
            return ServiceResult<bool>.Fail(ServiceStatus.Invalid, "Las acciones de un tipo desconocido no se pueden aprobar.");
        }

        Apply(workspace.Current.UserId, action, approve);
        return ServiceResult<bool>.Ok(approve);
    }

    /// <summary>Approves every approvable sensitive action; returns the ones that were still pending.</summary>
    public async Task<ServiceResult<IReadOnlyList<SensitiveAction>>> ApproveAllAsync(string profileId, CancellationToken ct = default)
    {
        var loaded = await LoadAsync(profileId, ct).ConfigureAwait(false);
        if (!loaded.IsOk)
        {
            return ServiceResult<IReadOnlyList<SensitiveAction>>.Fail(loaded.Status, loaded.Message!, loaded.Issues);
        }

        var userId = workspace.Current.UserId;
        IReadOnlyList<SensitiveAction> pending = SensitiveActions.Collect(loaded.Value!)
            .Where(a => a.Approvable && !db.Approvals.IsApproved(userId, a.Key))
            .ToList();
        foreach (var action in pending)
        {
            Apply(userId, action, approve: true);
        }

        return ServiceResult<IReadOnlyList<SensitiveAction>>.Ok(pending);
    }

    private void Apply(string userId, SensitiveAction action, bool approve)
    {
        if (approve)
        {
            db.Approvals.Approve(userId, action.Key, action.Summary);
        }
        else
        {
            db.Approvals.Revoke(userId, action.Key);
        }
    }

    private async Task<ServiceResult<Profile>> LoadAsync(string profileId, CancellationToken ct)
    {
        if (!ProfileValidator.IsValidId(profileId))
        {
            return ServiceResult<Profile>.Fail(ServiceStatus.NotFound, $"No existe el perfil \"{profileId}\".");
        }

        var load = await workspace.Current.Store.LoadAsync(profileId, ct).ConfigureAwait(false);
        return load.Status switch
        {
            LoadStatus.NotFound => ServiceResult<Profile>.Fail(ServiceStatus.NotFound, $"No existe el perfil \"{profileId}\"."),
            LoadStatus.Loaded => ServiceResult<Profile>.Ok(load.Profile!),
            _ => ServiceResult<Profile>.Fail(ServiceStatus.Invalid,
                "El perfil tiene errores: corrígelos antes de aprobar acciones.", load.Issues),
        };
    }
}
