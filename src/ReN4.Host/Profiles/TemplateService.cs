using System.Text.Json;
using ReN4.Core.Actions;
using ReN4.Core.Json;
using ReN4.Core.Model;
using ReN4.Core.Runtime;
using ReN4.Core.Storage;
using ReN4.Core.Validation;
using ReN4.Host.Api;
using ReN4.Interchange;

namespace ReN4.Host.Profiles;

/// <summary>
/// The template library: the packages embedded in the program, which are read-only, and the ones the user saves in
/// <c>users/&lt;id&gt;/templates</c>. Using one makes an independent copy; nothing gets approved along the way.
/// </summary>
internal sealed class TemplateService(HostServices services)
{
    public const string BuiltIn = "builtin";
    public const string Own = "user";
    private const string BackupFolder = "plantillas-eliminadas";

    // The embedded packages never change while the program runs, so they are opened once.
    private static readonly Lazy<Task<IProfileFileStore>> BuiltInStore = new(OpenBuiltInAsync);

    private static readonly Dictionary<string, string> Descriptions = new(StringComparer.Ordinal)
    {
        ["escritorio"] = "Tus apps, ventanas, sonido y micrófono en las teclas. Volumen, brillo de la pantalla y páginas en las perillas.",
    };

    private string UserId => services.Workspace.Current.UserId;

    private string OwnDirectory => services.Database.Paths.TemplatesDirectory(UserId);

    public async Task<TemplateListResponse> ListAsync(CancellationToken ct)
    {
        var installed = InstalledIds(ct);
        var items = new List<TemplateItem>();
        foreach (var source in new[] { BuiltIn, Own })
        {
            var store = await StoreAsync(source).ConfigureAwait(false);
            foreach (var id in await store!.ListProfilesAsync(ct).ConfigureAwait(false))
            {
                items.Add(await DescribeAsync(source, store, id, installed, ct).ConfigureAwait(false));
            }
        }

        return new TemplateListResponse(installed is not null, items);
    }

    public async Task<ServiceResult<(byte[] Data, string ContentType)>> GetAssetAsync(string? source, string? id, string? path, CancellationToken ct)
    {
        if (!AssetRules.TryValidatePath(path, out var error))
        {
            return ServiceResult<(byte[], string)>.Fail(ServiceStatus.BadRequest, error!);
        }

        // Only what the template shows: a file dropped in its folder by hand is not served.
        if (await StoreAsync(source).ConfigureAwait(false) is { } store
            && await ProfileCopier.ReadAsync(store, id ?? "", ct).ConfigureAwait(false) is { Profile: { } profile }
            && ProfileActions.IconFiles(profile).Contains(path, StringComparer.Ordinal)
            && await store.ReadAsync(id!, path!, ct).ConfigureAwait(false) is { } data
            && AssetRules.HasValidSignature(path!, data))
        {
            return ServiceResult<(byte[], string)>.Ok((data, AssetRules.ContentType(path!)));
        }

        return ServiceResult<(byte[], string)>.Fail(ServiceStatus.NotFound, "No existe esa imagen.");
    }

    /// <summary>Creates a profile from a template. It never replaces one, and its sensitive actions keep needing approval.</summary>
    public async Task<ServiceResult<SaveResponse>> UseAsync(string? source, string? templateId, string? id, string? name, CancellationToken ct)
    {
        if (await StoreAsync(source).ConfigureAwait(false) is not { } store) return NotFound<SaveResponse>(templateId);
        if (string.IsNullOrWhiteSpace(name)) return MissingName();

        var result = await ProfileCopier.CopyAsync(
            store, templateId ?? "", services.Workspace.Current.Files, id ?? "", name.Trim(), cancellationToken: ct).ConfigureAwait(false);
        return Respond(result, id, NotFound<SaveResponse>(templateId), $"Ya existe un perfil con el id \"{id}\".");
    }

    /// <summary>Saves a profile as one of the user's templates.</summary>
    public async Task<ServiceResult<SaveResponse>> SaveAsync(TemplateSaveRequest request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Name)) return MissingName();

        services.Database.Paths.EnsureTemplatesDirectory(UserId);
        var includeValues = request.IncludeValues == true;
        var result = await ProfileCopier.CopyAsync(
            new ContainedProfileStore(services.Workspace.Current.User.ProfilesDirectory), request.ProfileId ?? "", new ContainedProfileStore(OwnDirectory), request.Id ?? "", request.Name.Trim(),
            // A copy that took over the same apps would compete with the original for them.
            profile => (includeValues ? profile : ProfileCopier.WithoutPrivateValues(profile)) with { ActivateWhen = null }, ct).ConfigureAwait(false);
        return Respond(result, request.Id,
            ServiceResult<SaveResponse>.Fail(ServiceStatus.NotFound, $"No existe el perfil \"{request.ProfileId}\"."),
            $"Ya tenés una plantilla con el id \"{request.Id}\".");
    }

    /// <summary>Moves one of the user's templates to the backups folder. The built-in ones cannot be deleted.</summary>
    public ServiceResult<DeleteResponse> Delete(string? id)
    {
        var directory = ProfileValidator.IsValidId(id) ? Path.Combine(OwnDirectory, id!) : null;
        if (directory is null || !Directory.Exists(directory)) return NotFound<DeleteResponse>(id);

        var backups = Path.Combine(services.Database.Paths.BackupsDirectory, BackupFolder);
        Directory.CreateDirectory(backups);
        var name = $"{UserId}-{id}-{services.Clock.GetUtcNow():yyyyMMdd-HHmmss}-{Guid.NewGuid().ToString("N")[..6]}";
        Directory.Move(directory, Path.Combine(backups, name));
        return ServiceResult<DeleteResponse>.Ok(new DeleteResponse($"{BackupFolder}/{name}"));
    }

    private async Task<TemplateItem> DescribeAsync(
        string source, IProfileFileStore store, string id, IReadOnlySet<string>? installed, CancellationToken ct)
    {
        var (profile, issue) = await ProfileCopier.ReadAsync(store, id, ct).ConfigureAwait(false);
        if (profile is null)
        {
            // Edited by hand and broken: it stays on the list so it can be deleted.
            return new TemplateItem(source, id, id, null, null, [], [], issue?.Message ?? "No se puede leer.");
        }

        var sensitive = SensitiveActions.Collect(profile)
            .Select(a => new ApprovalItem(a.Path, a.PageId, a.Control, a.Slot, a.Action.Type, a.Summary,
                services.Database.Approvals.IsApproved(UserId, a.Key), a.Approvable))
            .ToList();
        using var json = JsonDocument.Parse(ProfileJson.ToFileBytes(profile));
        return new TemplateItem(source, id, profile.Name, source == BuiltIn ? Descriptions.GetValueOrDefault(id) : null,
            json.RootElement.Clone(), sensitive, Apps(profile, installed));
    }

    /// <summary>Every app the template opens, once, with the first place that uses it.</summary>
    private static List<TemplateApp> Apps(Profile profile, IReadOnlySet<string>? installed) =>
    [
        .. ProfileActions.Enumerate(profile)
            .SelectMany(slot => Opened(slot.Action).Select(app => (slot.Path, App: app)))
            .DistinctBy(found => found.App, StringComparer.OrdinalIgnoreCase)
            .Select(found => new TemplateApp(found.Path, found.App, installed is null ? null : IsInstalled(found.App, installed))),
    ];

    private static IEnumerable<string> Opened(ProfileAction action) => action switch
    {
        AppOpenAction app when (app.BundleId ?? app.Path) is { Length: > 0 } target => [target],
        SequenceAction { Steps: { } steps } => steps.SelectMany(Opened),
        _ => [],
    };

    private static bool IsInstalled(string app, IReadOnlySet<string> installed)
    {
        if (!app.Contains('/')) return installed.Contains(app);
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return Directory.Exists(app.StartsWith("~/", StringComparison.Ordinal) ? Path.Combine(home, app[2..]) : app);
    }

    /// <summary>Null unless the user agreed to let reN4 read the installed apps: then nothing is looked up.</summary>
    private IReadOnlySet<string>? InstalledIds(CancellationToken ct) =>
        AppEndpoints.ReadInstalled(services, ct)?.Select(app => app.BundleId).ToHashSet(StringComparer.OrdinalIgnoreCase);

    private async Task<IProfileFileStore?> StoreAsync(string? source) => source switch
    {
        BuiltIn => await BuiltInStore.Value.ConfigureAwait(false),
        Own => new ContainedProfileStore(OwnDirectory),
        _ => null,
    };

    private static async Task<IProfileFileStore> OpenBuiltInAsync()
    {
        var store = new MemoryProfileStore();
        foreach (var id in Descriptions.Keys)
        {
            await using var package = typeof(TemplateService).Assembly.GetManifestResourceStream($"templates/{id}.ren4")
                ?? throw new InvalidOperationException($"Missing embedded template {id}.");
            var result = await Ren4Importer.ImportAsync(package, store).ConfigureAwait(false);
            if (!result.Success) throw new InvalidOperationException($"Invalid embedded template {id}: {result.ToText()}");
        }

        return store;
    }

    private static ServiceResult<SaveResponse> Respond(
        ProfileCopyResult result, string? id, ServiceResult<SaveResponse> notFound, string exists) => result.Status switch
    {
        ProfileCopyStatus.Copied => ServiceResult<SaveResponse>.Ok(new SaveResponse(id!, result.Revision!, result.Issues!)),
        ProfileCopyStatus.NotFound => notFound,
        ProfileCopyStatus.AlreadyExists => ServiceResult<SaveResponse>.Fail(ServiceStatus.Conflict, exists),
        ProfileCopyStatus.Invalid => ServiceResult<SaveResponse>.Fail(ServiceStatus.Invalid,
            result.Issues!.First(i => i.Severity == IssueSeverity.Error).Message, result.Issues),
        _ => ServiceResult<SaveResponse>.Fail(ServiceStatus.BadRequest, result.Error!),
    };

    private static ServiceResult<SaveResponse> MissingName() =>
        ServiceResult<SaveResponse>.Fail(ServiceStatus.Invalid, "Falta el nombre.");

    private static ServiceResult<T> NotFound<T>(string? id) =>
        ServiceResult<T>.Fail(ServiceStatus.NotFound, $"No existe la plantilla \"{id}\".");
}
