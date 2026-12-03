using ReN4.Core.Runtime;
using ReN4.Web.Api;
using ReN4.Web.Live;

namespace ReN4.Web.Services;

/// <summary>What every screen shares: the session, the profile list, the users and the live device state.</summary>
public sealed class AppState
{
    public AppState(ApiClient api, LiveState live)
    {
        Api = api;
        Live = live;
        live.Changed += () => Changed?.Invoke();
        api.SessionLost += () =>
        {
            SessionLost = true;
            Changed?.Invoke();
        };
    }

    public ApiClient Api { get; }

    public LiveState Live { get; }

    public event Action? Changed;

    public SessionInfo? Session { get; private set; }

    /// <summary>The host answered 401: the editor must be opened again with <c>ren4 open</c>.</summary>
    public bool SessionLost { get; private set; }

    public string? StartupError { get; private set; }

    public bool Ready { get; private set; }

    public IReadOnlyList<ProfileSummary> Profiles { get; private set; } = [];

    public IReadOnlyList<UserItem> Users { get; private set; } = [];

    public async Task StartAsync(CancellationToken ct = default)
    {
        var session = await Api.GetSessionAsync(ct).ConfigureAwait(false);
        if (!session.IsOk)
        {
            SessionLost = session.Status == ApiStatus.Unauthorized;
            StartupError = session.Status == ApiStatus.Unauthorized ? null : session.Message;
            Changed?.Invoke();
            return;
        }

        Session = session.Value;
        await RefreshAllAsync(ct).ConfigureAwait(false);
        Ready = true;
        Changed?.Invoke();
    }

    public async Task RefreshAllAsync(CancellationToken ct = default)
    {
        await RefreshProfilesAsync(ct).ConfigureAwait(false);
        var users = await Api.GetUsersAsync(ct).ConfigureAwait(false);
        if (users.IsOk) Users = users.Value!;
        var status = await Api.GetStatusAsync(ct).ConfigureAwait(false);
        if (status.IsOk) Live.SetStatus(status.Value!);
        Changed?.Invoke();
    }

    public async Task RefreshProfilesAsync(CancellationToken ct = default)
    {
        var profiles = await Api.GetProfilesAsync(ct).ConfigureAwait(false);
        if (profiles.IsOk) Profiles = profiles.Value!;
        Changed?.Invoke();
    }

    public IEnumerable<string> ProfileIds => Profiles.Select(p => p.Id);

    public int TotalPendingApprovals => Profiles.Sum(p => p.PendingApprovals);

    public void Notify(ApiResult<RuntimeCommandResult> result, string okText)
    {
        Live.Notify(result.IsOk ? NoticeKind.Info : NoticeKind.Warning, result.IsOk ? okText : result.Message ?? "No se pudo completar el comando.");
    }
}
