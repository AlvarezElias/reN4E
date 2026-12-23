using System.Net;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Extensions.Logging;
using ReN4.Core.Runtime;
using ReN4.Host.Api;
using ReN4.Host.Logging;
using ReN4.Host.Profiles;
using ReN4.Host.Runtime;
using ReN4.Host.Security;
using ReN4.Storage;

namespace ReN4.Host;

/// <summary>The local server, listening on 127.0.0.1 only. Dispose it to stop it and remove <c>run/host.json</c>.</summary>
public sealed class RunningHost : IAsyncDisposable
{
    private readonly WebApplication _app;
    private readonly FileLoggerProvider? _fileLog;
    private readonly Action<RuntimeEvent>? _eventLog;
    private bool _disposed;

    private RunningHost(WebApplication app, HostServices services, FileLoggerProvider? fileLog, Action<RuntimeEvent>? eventLog)
    {
        _app = app;
        Services = services;
        _fileLog = fileLog;
        _eventLog = eventLog;
    }

    public HostServices Services { get; }

    public int Port => Services.Port;

    public string Secret => Services.Auth.Secret;

    public Uri BaseUri => new($"http://127.0.0.1:{Port}/");

    public static async Task<StorageResult<RunningHost>> StartAsync(HostOptions options, CancellationToken cancellationToken = default)
    {
        var clock = options.Clock ?? TimeProvider.System;
        var opened = Ren4Database.Open(options.Paths, clock);
        if (!opened.IsSuccess)
        {
            return StorageResult<RunningHost>.Fail(opened.Error!);
        }

        var db = opened.Value!;
        db.Users.EnsureOwner(Environment.UserName);

        if (RunFile.Read(options.Paths) is { } existing && RunFile.IsAlive(existing))
        {
            return StorageResult<RunningHost>.Fail(
                $"Ya hay un ren4 en ejecución (PID {existing.Pid}, puerto {existing.Port}). Usa \"ren4 open\" para abrir el editor.");
        }

        var workspace = UserWorkspace.Create(db, options.UserId);
        if (!workspace.IsSuccess)
        {
            return StorageResult<RunningHost>.Fail(workspace.Error!);
        }

        if (options.UserId is { Length: > 0 } explicitUser)
        {
            db.AppState.SetActiveUserId(explicitUser);
            db.Users.MarkUsed(explicitUser);
        }

        var services = new HostServices
        {
            Options = options,
            Database = db,
            Workspace = workspace.Value!,
            Catalog = new ProfileCatalog(db, workspace.Value!),
            Auth = new AuthService(clock),
            Clock = clock,
        };

        // The log opens before the runtime so the engine can write to it from its first message.
        FileLoggerProvider? fileLog = null;
        if (options.FileLog)
        {
            try
            {
                fileLog = new FileLoggerProvider(options.Paths.LogsDirectory, clock);
                fileLog.Redactor.AddSecret(services.Auth.Secret);
                var engineLogger = fileLog.CreateLogger("Motor");
                services.Log = message => engineLogger.LogInformation("{Message}", message);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // No log file is no reason to refuse to start.
                fileLog = null;
            }
        }

        try
        {
            if (options.RuntimeFactory is { } factory)
            {
                services.Runtime = factory(services);
            }
            else
            {
                var offline = new OfflineDeckRuntime(db, workspace.Value!, services.Catalog, clock);
                services.Runtime = offline;
                await offline.InitializeAsync(cancellationToken).ConfigureAwait(false);
            }
        }
        catch
        {
            // Cancelled or failed while starting: the log file must not stay open.
            if (services.Runtime is { } partial)
            {
                await DisposeRuntimeAsync(partial).ConfigureAwait(false);
            }

            fileLog?.Dispose();
            throw;
        }

        Action<RuntimeEvent>? eventLog = null;
        if (fileLog is not null)
        {
            eventLog = new RuntimeEventLog(fileLog.CreateLogger("ReN4")).Handle;
            services.Runtime.EventRaised += eventLog;
        }

        var app = BuildApp(options, services, fileLog);
        try
        {
            await app.StartAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (IOException)
        {
            if (eventLog is not null)
            {
                services.Runtime.EventRaised -= eventLog;
            }

            fileLog?.Dispose();
            await app.DisposeAsync().ConfigureAwait(false);
            await DisposeRuntimeAsync(services.Runtime).ConfigureAwait(false);
            return StorageResult<RunningHost>.Fail($"El puerto {options.Port} está en uso. Elige otro con --port.");
        }

        var address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
        services.Port = new Uri(address).Port;

        RunFile.Write(options.Paths, new RunInfo(services.Port, Environment.ProcessId, services.Auth.Secret, DateTimeOffset.UtcNow));
        fileLog?.CreateLogger("ReN4").LogInformation("ren4 {Version} arrancó en el puerto {Port} (usuario \"{User}\").", AuthEndpoints.Version, services.Port, services.Workspace.Current.UserId);
        return StorageResult<RunningHost>.Ok(new RunningHost(app, services, fileLog, eventLog));
    }

    public Task WaitForShutdownAsync(CancellationToken cancellationToken = default) =>
        _app.WaitForShutdownAsync(cancellationToken);

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _fileLog?.CreateLogger("ReN4").LogInformation("ren4 se está cerrando.");
        RunFile.Delete(Services.Options.Paths, Secret);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        try
        {
            await _app.StopAsync(timeout.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
        }

        try
        {
            await _app.DisposeAsync().ConfigureAwait(false);
            if (_eventLog is not null)
            {
                Services.Runtime.EventRaised -= _eventLog;
            }

            await DisposeRuntimeAsync(Services.Runtime).ConfigureAwait(false);
        }
        finally
        {
            // The log is closed last and even when something above failed: that failure is what it most needs to keep.
            _fileLog?.Dispose();
        }
    }

    private static async ValueTask DisposeRuntimeAsync(IDeckRuntime runtime)
    {
        switch (runtime)
        {
            case IAsyncDisposable asyncDisposable:
                await asyncDisposable.DisposeAsync().ConfigureAwait(false);
                break;
            case IDisposable disposable:
                disposable.Dispose();
                break;
        }
    }

    /// <summary>Next to the program, or in <c>Contents/Resources</c> inside <c>ren4.app</c>, where code signing wants data.</summary>
    internal static string DefaultWebRoot(string baseDirectory)
    {
        var bundled = Path.GetFullPath(Path.Combine(baseDirectory, "..", "Resources", "wwwroot"));
        var local = Path.Combine(baseDirectory, "wwwroot");
        return !Directory.Exists(local) && Directory.Exists(bundled) ? bundled : local;
    }

    private static WebApplication BuildApp(HostOptions options, HostServices services, FileLoggerProvider? fileLog)
    {
        var webRoot = options.WebRootPath ?? DefaultWebRoot(AppContext.BaseDirectory);
        var builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions
        {
            ContentRootPath = AppContext.BaseDirectory,
            WebRootPath = webRoot,
            // Fixed so the editor's static web assets manifest (ren4.staticwebassets.runtime.json) is found
            // even when the host runs inside another process (tests).
            ApplicationName = typeof(RunningHost).Assembly.GetName().Name,
        });

        // The editor (ReN4.Web) reaches this project as static web assets: from the manifest next to the dll
        // while developing and, once published, from wwwroot.
        builder.WebHost.UseStaticWebAssets();

        builder.WebHost.ConfigureKestrel(kestrel =>
        {
            kestrel.AddServerHeader = false;
            // Loopback only. There is no network access in v1 (docs/plan.md section 8).
            kestrel.Listen(IPAddress.Loopback, options.Port);
        });

        if (options.Quiet)
        {
            builder.Logging.ClearProviders();
        }

        builder.Logging.SetMinimumLevel(LogLevel.Warning);
        if (fileLog is not null)
        {
            builder.Logging.AddProvider(fileLog);
        }

        var app = builder.Build();
        SecurityMiddleware.Use(app, services);
        app.UseWebSockets();
        app.UseBlazorFrameworkFiles();
        app.UseDefaultFiles();
        // Files of an unknown type are not served, and the 3D model of the editor is one of them.
        var contentTypes = new FileExtensionContentTypeProvider();
        contentTypes.Mappings[".glb"] = "model/gltf-binary";
        app.UseStaticFiles(new StaticFileOptions { ContentTypeProvider = contentTypes });

        AuthEndpoints.Map(app, services);
        ProfileEndpoints.Map(app, services);
        InterchangeEndpoints.Map(app, services);
        IconPackEndpoints.Map(app, services);
        TemplateEndpoints.Map(app, services);
        AppEndpoints.Map(app, services);
        GiphyEndpoints.Map(app, services);
        OnlineIconEndpoints.Map(app, services);
        RuntimeEndpoints.Map(app, services, app.Lifetime);
        app.MapFallbackToFile("index.html");
        return app;
    }
}
