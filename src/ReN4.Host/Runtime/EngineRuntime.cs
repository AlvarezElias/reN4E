using ReN4.Core.Runtime;
using ReN4.Engine;
using ReN4.Platform.MacOS;

namespace ReN4.Host.Runtime;

/// <summary>
/// The real device runtime for <c>ren4 run</c>: the engine plus the front-app watcher it uses,
/// which the engine does not own. Tests never create it, so they never touch the N4E.
/// </summary>
internal sealed class EngineRuntime : IDeckRuntime, IAsyncDisposable
{
    private readonly FrontmostApp _frontmost;
    private readonly DeckEngine _engine;

    private EngineRuntime(FrontmostApp frontmost, DeckEngine engine)
    {
        _frontmost = frontmost;
        _engine = engine;
    }

    public static EngineRuntime Create(HostServices services, TextWriter log) =>
        Create(services, message => WriteLine(log, services.Log, message));

    /// <summary>Console and file both get the engine's messages; a closed terminal must not stop the file.</summary>
    internal static void WriteLine(TextWriter console, Action<string> file, string message)
    {
        file(message);
        try
        {
            console.WriteLine(message);
        }
        catch (Exception e) when (e is IOException or ObjectDisposedException or UnauthorizedAccessException)
        {
            // The terminal is gone (its tab was closed); the shutdown is already on its way.
        }
    }

    internal static EngineRuntime Create(HostServices services, Action<string> log)
    {
        var frontmost = new FrontmostApp();
        var engine = new DeckEngine(
            DeckEngineDependencies.CreateDefault(services.Database, frontmost),
            new DeckEngineOptions
            {
                UserId = services.Workspace.Current.UserId,
                LoadGiphy = (user, id, ct) => Api.GiphyEndpoints.Play(services, user, id, ct),
                TraceGif = services.Options.TraceGif,
                Log = log,
            });
        return new EngineRuntime(frontmost, engine);
    }

    public async Task<RuntimeCommandResult> StartAsync(CancellationToken cancellationToken)
    {
        // The engine reads the current app when it starts, so polling must already be running.
        await _frontmost.StartAsync(cancellationToken).ConfigureAwait(false);
        return await _engine.StartAsync(cancellationToken).ConfigureAwait(false);
    }

    public event Action<RuntimeEvent>? EventRaised
    {
        add => _engine.EventRaised += value;
        remove => _engine.EventRaised -= value;
    }

    internal void RefreshGiphy() => _engine.RefreshGiphy();

    public RuntimeStatus GetStatus() => _engine.GetStatus();

    public Task<RuntimeCommandResult> SwitchUserAsync(string userId, CancellationToken cancellationToken = default) =>
        _engine.SwitchUserAsync(userId, cancellationToken);

    public Task<RuntimeCommandResult> ActivateProfileAsync(string profileId, string? pageId = null, CancellationToken cancellationToken = default) =>
        _engine.ActivateProfileAsync(profileId, pageId, cancellationToken);

    public Task<RuntimeCommandResult> ReloadProfileAsync(string profileId, CancellationToken cancellationToken = default) =>
        _engine.ReloadProfileAsync(profileId, cancellationToken);

    public Task<RuntimeCommandResult> SetBrightnessAsync(int value, CancellationToken cancellationToken = default) =>
        _engine.SetBrightnessAsync(value, cancellationToken);

    public Task<RuntimeCommandResult> TestActionAsync(string profileId, string actionPointer, CancellationToken cancellationToken = default) =>
        _engine.TestActionAsync(profileId, actionPointer, cancellationToken);

    public async ValueTask DisposeAsync()
    {
        await _engine.DisposeAsync().ConfigureAwait(false);
        await _frontmost.DisposeAsync().ConfigureAwait(false);
    }
}
