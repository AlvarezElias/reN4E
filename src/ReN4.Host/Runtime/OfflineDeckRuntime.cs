using ReN4.Core.Runtime;
using ReN4.Host.Profiles;
using ReN4.Storage;

namespace ReN4.Host.Runtime;

/// <summary>
/// Stand-in for the engine: reports the device as not connected, reads profiles from disk so the editor
/// works, and answers device commands with a clear message. The engine replaces it through
/// <see cref="HostOptions.RuntimeFactory"/>.
/// </summary>
public sealed class OfflineDeckRuntime(Ren4Database db, UserWorkspace workspace, ProfileCatalog catalog, TimeProvider clock) : IDeckRuntime
{
    private const string NotConnected = "El equipo no está conectado: reN4 está funcionando sin el motor del equipo.";
    private readonly Lock _gate = new();
    private IReadOnlyList<ProfileSummary> _profiles = [];

    public event Action<RuntimeEvent>? EventRaised;

    /// <summary>Reads the profiles from disk; call it once before serving.</summary>
    public async Task InitializeAsync(CancellationToken cancellationToken = default) =>
        await RefreshAsync(cancellationToken).ConfigureAwait(false);

    public RuntimeStatus GetStatus()
    {
        IReadOnlyList<ProfileSummary> profiles;
        lock (_gate)
        {
            profiles = _profiles;
        }

        var userId = workspace.Current.UserId;
        return new RuntimeStatus
        {
            UserId = userId,
            Device = new DeviceStatus
            {
                Connection = DeviceConnection.Disconnected,
                Brightness = db.Preferences.GetInt32(userId, "brightness") ?? 100,
            },
            Profiles = profiles,
        };
    }

    public async Task<RuntimeCommandResult> SwitchUserAsync(string userId, CancellationToken cancellationToken = default)
    {
        var switched = workspace.Switch(userId);
        if (!switched.IsSuccess)
        {
            return RuntimeCommandResult.Fail(switched.Error!);
        }

        await RefreshAsync(cancellationToken).ConfigureAwait(false);
        Raise(new StatusChangedEvent { At = clock.GetUtcNow(), Status = GetStatus() });
        return RuntimeCommandResult.Success;
    }

    public async Task<RuntimeCommandResult> ReloadProfileAsync(string profileId, CancellationToken cancellationToken = default)
    {
        await RefreshAsync(cancellationToken).ConfigureAwait(false);
        var summary = GetStatus().Profiles.FirstOrDefault(p => p.Id == profileId);
        Raise(new ProfileReloadedEvent { At = clock.GetUtcNow(), ProfileId = profileId, Revision = summary?.Revision });
        return RuntimeCommandResult.Success;
    }

    public Task<RuntimeCommandResult> ActivateProfileAsync(string profileId, string? pageId = null, CancellationToken cancellationToken = default) =>
        Task.FromResult(RuntimeCommandResult.Fail(NotConnected + " No se activó el perfil."));

    public Task<RuntimeCommandResult> SetBrightnessAsync(int value, CancellationToken cancellationToken = default) =>
        Task.FromResult(RuntimeCommandResult.Fail(NotConnected + " No se cambió el brillo."));

    public Task<RuntimeCommandResult> TestActionAsync(string profileId, string actionPointer, CancellationToken cancellationToken = default) =>
        Task.FromResult(RuntimeCommandResult.Fail(NotConnected + " No se probó la acción."));

    private async Task RefreshAsync(CancellationToken cancellationToken)
    {
        var profiles = await catalog.SummarizeAsync(cancellationToken).ConfigureAwait(false);
        lock (_gate)
        {
            _profiles = profiles;
        }
    }

    private void Raise(RuntimeEvent runtimeEvent)
    {
        try
        {
            EventRaised?.Invoke(runtimeEvent);
        }
        catch (Exception)
        {
            // Handlers must not throw; one that does cannot be allowed to break the command.
        }
    }
}
