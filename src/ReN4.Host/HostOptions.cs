using ReN4.Core.Runtime;
using ReN4.Host.Profiles;
using ReN4.Host.Security;
using ReN4.Storage;

namespace ReN4.Host;

public sealed record HostOptions
{
    public const int DefaultPort = 47821;
    public const int DefaultMaxProfileBytes = 2 * 1024 * 1024;
    public const int DefaultMaxAssetBytes = 32 * 1024 * 1024;
    public const int DefaultMaxPackageBytes = 64 * 1024 * 1024;

    public required DataPaths Paths { get; init; }

    /// <summary>0 lets the system pick a free port (tests).</summary>
    public int Port { get; init; } = DefaultPort;

    /// <summary>Explicit user; otherwise the active user stored in the database.</summary>
    public string? UserId { get; init; }

    internal bool TraceGif { get; init; } = Environment.GetEnvironmentVariable("REN4_TRACE_GIF") == "1";
    internal IGiphyKeys GiphyKeys { get; init; } = new GiphyKeychain();
    internal HttpClient? GiphyClient { get; init; }

    internal Func<CancellationToken, IReadOnlyList<(string Name, string BundleId)>>? AppScanner { get; init; }

    /// <summary>Finds the icon of an app by its id. Tests replace it so they never read the user's apps.</summary>
    internal Func<string, CancellationToken, byte[]?>? AppIcon { get; init; }

    public TimeProvider? Clock { get; init; }
    public int MaxProfileBytes { get; init; } = DefaultMaxProfileBytes;
    public int MaxAssetBytes { get; init; } = DefaultMaxAssetBytes;

    /// <summary>Largest <c>.ren4</c> package the import endpoint accepts.</summary>
    public int MaxPackageBytes { get; init; } = DefaultMaxPackageBytes;

    /// <summary>
    /// <c>StreamDock.app/Contents/Resources</c>, where StreamDock's factory plugins (and their icons) live. Null uses the
    /// default location; an empty or missing folder just means those icons are not found. Tests point it at a temp folder.
    /// </summary>
    public string? StreamDockAppResources { get; init; }

    /// <summary>Folder served as static files. Defaults to <c>wwwroot</c> next to the program.</summary>
    public string? WebRootPath { get; init; }

    /// <summary>Silences the server logs (tests).</summary>
    public bool Quiet { get; init; }

    /// <summary>Writes <c>logs/ren4.log</c> in the data folder. <c>ren4 run</c> turns it on.</summary>
    public bool FileLog { get; init; }

    /// <summary>
    /// Builds the runtime the API talks to. The default is <see cref="Runtime.OfflineDeckRuntime"/>;
    /// the engine replaces it here. The host disposes the runtime it creates.
    /// </summary>
    public Func<HostServices, IDeckRuntime>? RuntimeFactory { get; init; }

    /// <summary>
    /// What the online icon search talks through. Null in production (a plain handler that refuses redirects); tests pass a
    /// fake so nothing ever goes out to the network. Not disposed by the host.
    /// </summary>
    public HttpMessageHandler? OnlineIconsHandler { get; init; }
}

/// <summary>Services shared by the endpoints and handed to the runtime factory.</summary>
public sealed class HostServices
{
    public required HostOptions Options { get; init; }
    public required Ren4Database Database { get; init; }
    public required UserWorkspace Workspace { get; init; }
    public required ProfileCatalog Catalog { get; init; }
    public required AuthService Auth { get; init; }
    public required TimeProvider Clock { get; init; }

    /// <summary>Set once Kestrel is listening (the real port when 0 was requested).</summary>
    public int Port { get; internal set; }

    /// <summary>
    /// Writes a line to <c>logs/ren4.log</c> (does nothing without <see cref="HostOptions.FileLog"/>). For the runtime's own
    /// messages: the log redacts secrets, but callers must still keep typed text and command output out of what they send.
    /// </summary>
    public Action<string> Log { get; internal set; } = static _ => { };

    public IDeckRuntime Runtime { get; internal set; } = null!;
}
