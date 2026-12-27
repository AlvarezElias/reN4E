using System.Text;
using System.Text.Json;
using ReN4.Core.Json;
using ReN4.Core.Model;
using ReN4.Core.Storage;
using ReN4.Core.Validation;
using ReN4.Host.Api;
using ReN4.Storage;

namespace ReN4.Host.Profiles;

public enum ServiceStatus
{
    Ok,
    NotFound,
    Conflict,
    Invalid,
    BadRequest,
}

public sealed record ServiceResult<T>(
    ServiceStatus Status, T? Value = default, string? Message = null, IReadOnlyList<ValidationIssue>? Issues = null)
{
    public bool IsOk => Status == ServiceStatus.Ok;

    public static ServiceResult<T> Ok(T value) => new(ServiceStatus.Ok, value);

    public static ServiceResult<T> Fail(ServiceStatus status, string message, IReadOnlyList<ValidationIssue>? issues = null) =>
        new(status, default, message, issues);
}

/// <summary>Profile operations behind the API: loading, saving with history, deleting to backups, images.</summary>
public sealed class ProfileService(HostServices services)
{
    private const string BackupFolder = "profiles-eliminados";

    private Workspace Current => services.Workspace.Current;

    private Ren4Database Db => services.Database;

    public async Task<ServiceResult<ProfileResponse>> GetAsync(string id, CancellationToken ct = default)
    {
        if (!ProfileValidator.IsValidId(id))
        {
            return NotFound(id);
        }

        var load = await Current.Store.LoadAsync(id, ct).ConfigureAwait(false);
        if (load.Status == LoadStatus.NotFound)
        {
            return NotFound(id);
        }

        string? raw = null;
        if (load.Status != LoadStatus.Loaded
            && await Current.Files.ReadAsync(id, ProfileSchema.FileName, ct).ConfigureAwait(false) is { } bytes)
        {
            raw = Encoding.UTF8.GetString(bytes);
        }

        JsonElement? element = null;
        if (load.Profile is not null)
        {
            using var document = JsonDocument.Parse(ProfileJson.Serialize(load.Profile));
            element = document.RootElement.Clone();
        }

        var status = load.Status switch
        {
            LoadStatus.Loaded => "loaded",
            LoadStatus.UsingLastValid => "usingLastValid",
            _ => "failed",
        };
        return ServiceResult<ProfileResponse>.Ok(new ProfileResponse(id, status, load.Revision, element, load.Issues, raw));
    }

    /// <summary>Creates a new profile from the JSON body. The id comes from the body.</summary>
    public async Task<ServiceResult<SaveResponse>> CreateAsync(byte[] body, bool approveEdited = false, CancellationToken ct = default)
    {
        var parsed = Parse(body);
        if (parsed.Profile is null)
        {
            return ServiceResult<SaveResponse>.Fail(ServiceStatus.Invalid, "El perfil tiene errores.", parsed.Issues);
        }

        if (!ProfileValidator.IsValidId(parsed.Profile.Id))
        {
            return ServiceResult<SaveResponse>.Fail(ServiceStatus.Invalid, "El perfil tiene errores.",
                [new(IssueSeverity.Error, "/id", IssueCodes.IdInvalid, "El id del perfil no es válido: usa minúsculas, números, guion y guion bajo (máximo 64).")]);
        }

        if (await Current.Files.ExistsAsync(parsed.Profile.Id, ProfileSchema.FileName, ct).ConfigureAwait(false))
        {
            return ServiceResult<SaveResponse>.Fail(ServiceStatus.Conflict, $"Ya existe un perfil con el id \"{parsed.Profile.Id}\".");
        }

        return await SaveCoreAsync(parsed.Profile, null, ct, approveEdited).ConfigureAwait(false);
    }

    /// <param name="approveEdited">Only the editor sends this; see <see cref="SaveApprovals"/>.</param>
    public async Task<ServiceResult<SaveResponse>> UpdateAsync(
        string id, byte[] body, string expectedRevision, bool approveEdited = false, CancellationToken ct = default)
    {
        if (!ProfileValidator.IsValidId(id))
        {
            return ServiceResult<SaveResponse>.Fail(ServiceStatus.NotFound, $"No existe el perfil \"{id}\".");
        }

        var parsed = Parse(body);
        if (parsed.Profile is null)
        {
            return ServiceResult<SaveResponse>.Fail(ServiceStatus.Invalid, "El perfil tiene errores.", parsed.Issues);
        }

        if (parsed.Profile.Id != id)
        {
            return ServiceResult<SaveResponse>.Fail(ServiceStatus.Invalid, "El perfil tiene errores.", [MismatchIssue(parsed.Profile.Id, id)]);
        }

        if (!await Current.Files.ExistsAsync(id, ProfileSchema.FileName, ct).ConfigureAwait(false))
        {
            return ServiceResult<SaveResponse>.Fail(ServiceStatus.NotFound, $"No existe el perfil \"{id}\".");
        }

        return await SaveCoreAsync(parsed.Profile, expectedRevision, ct, approveEdited).ConfigureAwait(false);
    }

    public async Task<ServiceResult<ValidateResponse>> ValidateAsync(string id, byte[] body, CancellationToken ct = default)
    {
        var parsed = Parse(body);
        if (parsed.Profile is null)
        {
            return ServiceResult<ValidateResponse>.Ok(new ValidateResponse(false, parsed.Issues));
        }

        var issues = new List<ValidationIssue>();
        if (parsed.Profile.Id != id)
        {
            issues.Add(MismatchIssue(parsed.Profile.Id, id));
        }

        var known = new HashSet<string>(await Current.Files.ListProfilesAsync(ct).ConfigureAwait(false)) { parsed.Profile.Id };
        var profileDirectory = ProfileValidator.IsValidId(parsed.Profile.Id)
            ? Path.Combine(Current.User.ProfilesDirectory, parsed.Profile.Id)
            : null;
        issues.AddRange(ProfileValidator.Validate(parsed.Profile, new ValidationOptions
        {
            KnownProfileIds = known,
            AssetExists = relative => profileDirectory is not null
                && ProfileValidator.IsSafeRelativePath(relative)
                && File.Exists(Path.Combine(profileDirectory, relative)),
        }));
        return ServiceResult<ValidateResponse>.Ok(new ValidateResponse(!issues.HasErrors(), issues));
    }

    /// <summary>Copies a profile, images included, under a new id and name.</summary>
    public async Task<ServiceResult<SaveResponse>> DuplicateAsync(string id, string? newId, string? newName, CancellationToken ct = default)
    {
        if (!ProfileValidator.IsValidId(id))
        {
            return ServiceResult<SaveResponse>.Fail(ServiceStatus.NotFound, $"No existe el perfil \"{id}\".");
        }

        if (!ProfileValidator.IsValidId(newId))
        {
            return ServiceResult<SaveResponse>.Fail(ServiceStatus.Invalid, "El id del perfil nuevo no es válido: usa minúsculas, números, guion y guion bajo (máximo 64).",
                [new(IssueSeverity.Error, "/id", IssueCodes.IdInvalid, "El id no es válido.")]);
        }

        var load = await Current.Store.LoadAsync(id, ct).ConfigureAwait(false);
        if (load.Profile is null)
        {
            return load.Status == LoadStatus.NotFound
                ? ServiceResult<SaveResponse>.Fail(ServiceStatus.NotFound, $"No existe el perfil \"{id}\".")
                : ServiceResult<SaveResponse>.Fail(ServiceStatus.Invalid, "El perfil tiene errores y no se puede duplicar.", load.Issues);
        }

        if (await Current.Files.ExistsAsync(newId!, ProfileSchema.FileName, ct).ConfigureAwait(false))
        {
            return ServiceResult<SaveResponse>.Fail(ServiceStatus.Conflict, $"Ya existe un perfil con el id \"{newId}\".");
        }

        var source = Path.Combine(Current.User.ProfilesDirectory, id);
        var target = Path.Combine(Current.User.ProfilesDirectory, newId!);
        var created = !Directory.Exists(target);
        try
        {
            CopyFolder(source, target);
            var copy = load.Profile with { Id = newId!, Name = string.IsNullOrWhiteSpace(newName) ? load.Profile.Name + " (copia)" : newName.Trim() };
            var saved = await SaveCoreAsync(copy, null, ct).ConfigureAwait(false);
            if (!saved.IsOk && created) Directory.Delete(target, recursive: true);
            return saved;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            if (created && Directory.Exists(target)) Directory.Delete(target, recursive: true);
            return ServiceResult<SaveResponse>.Fail(ServiceStatus.BadRequest, "No se pudo copiar la carpeta del perfil: " + e.Message);
        }
    }

    // Plain files only: links are skipped so a copy can never reach outside the profile folder.
    private static void CopyFolder(string source, string target)
    {
        Directory.CreateDirectory(target);
        foreach (var file in Directory.EnumerateFiles(source))
        {
            if (Path.GetFileName(file) == ProfileSchema.FileName || new FileInfo(file).LinkTarget is not null) continue;
            File.Copy(file, Path.Combine(target, Path.GetFileName(file)));
        }

        foreach (var folder in Directory.EnumerateDirectories(source))
        {
            if (new DirectoryInfo(folder).LinkTarget is null) CopyFolder(folder, Path.Combine(target, Path.GetFileName(folder)));
        }
    }

    /// <summary>Moves the profile folder to <c>backups/</c>. Nothing is ever deleted.</summary>
    public ServiceResult<DeleteResponse> Delete(string id)
    {
        var directory = ProfileValidator.IsValidId(id) ? Path.Combine(Current.User.ProfilesDirectory, id) : null;
        if (directory is null || !Directory.Exists(directory))
        {
            return ServiceResult<DeleteResponse>.Fail(ServiceStatus.NotFound, $"No existe el perfil \"{id}\".");
        }

        var backups = Path.Combine(Db.Paths.BackupsDirectory, BackupFolder);
        Directory.CreateDirectory(backups);
        var stamp = Db.Clock.GetUtcNow().ToString("yyyyMMdd-HHmmss");
        var name = $"{Current.UserId}-{id}-{stamp}";
        var target = Path.Combine(backups, name);
        if (Directory.Exists(target))
        {
            name += "-" + Guid.NewGuid().ToString("N")[..6];
            target = Path.Combine(backups, name);
        }

        Directory.Move(directory, target);
        return ServiceResult<DeleteResponse>.Ok(new DeleteResponse($"{BackupFolder}/{name}"));
    }

    public ServiceResult<IReadOnlyList<HistoryItem>> History(string id)
    {
        if (!ProfileValidator.IsValidId(id))
        {
            return ServiceResult<IReadOnlyList<HistoryItem>>.Fail(ServiceStatus.NotFound, $"No existe el perfil \"{id}\".");
        }

        IReadOnlyList<HistoryItem> items = Db.History.List(Current.UserId, id)
            .Select(e => new HistoryItem(e.Id, e.Revision, e.Source.ToString().ToLowerInvariant(), e.CreatedAt))
            .ToList();
        return ServiceResult<IReadOnlyList<HistoryItem>>.Ok(items);
    }

    public async Task<ServiceResult<SaveResponse>> RestoreAsync(string id, long entryId, CancellationToken ct = default)
    {
        var entry = ProfileValidator.IsValidId(id) ? Db.History.Get(Current.UserId, entryId) : null;
        if (entry is null || entry.ProfileId != id)
        {
            return ServiceResult<SaveResponse>.Fail(ServiceStatus.NotFound, "No existe esa entrada del historial.");
        }

        var parsed = Parse(Encoding.UTF8.GetBytes(entry.Json));
        if (parsed.Profile is null || parsed.Profile.Id != id)
        {
            return ServiceResult<SaveResponse>.Fail(ServiceStatus.Invalid, "La versión guardada ya no es válida y no se puede restaurar.", parsed.Issues);
        }

        var current = await Current.Files.ReadAsync(id, ProfileSchema.FileName, ct).ConfigureAwait(false);
        var expected = current is null ? null : ProfileStore.ComputeRevision(current);
        return await SaveCoreAsync(parsed.Profile, expected, ct).ConfigureAwait(false);
    }

    /// <summary>An existing image of a profile, under the path rules of the assets endpoints.</summary>
    public ServiceResult<FileInfo> FindAsset(string id, string? path)
    {
        var resolved = ResolveAsset(id, path);
        if (!resolved.IsOk)
        {
            return ServiceResult<FileInfo>.Fail(resolved.Status, resolved.Message!);
        }

        var file = new FileInfo(resolved.Value!);
        return file.Exists ? ServiceResult<FileInfo>.Ok(file) : ServiceResult<FileInfo>.Fail(ServiceStatus.NotFound, "No existe esa imagen.");
    }

    public async Task<ServiceResult<(byte[] Data, string ContentType)>> GetAssetAsync(string id, string? path, CancellationToken ct = default)
    {
        var found = FindAsset(id, path);
        if (!found.IsOk)
        {
            return ServiceResult<(byte[], string)>.Fail(found.Status, found.Message!);
        }

        var full = found.Value!.FullName;
        return ServiceResult<(byte[], string)>.Ok((await File.ReadAllBytesAsync(full, ct).ConfigureAwait(false), AssetRules.ContentType(full)));
    }

    public async Task<ServiceResult<string>> PutAssetAsync(string id, string? path, byte[] data, CancellationToken ct = default)
    {
        var resolved = ResolveAsset(id, path);
        if (!resolved.IsOk)
        {
            return resolved;
        }

        if (data.Length == 0 || !AssetRules.HasValidSignature(path!, data))
        {
            return ServiceResult<string>.Fail(ServiceStatus.Invalid, "El contenido no coincide con el tipo de imagen indicado por la extensión.");
        }

        await Current.Files.WriteAtomicAsync(id, path!, data, ct).ConfigureAwait(false);
        return ServiceResult<string>.Ok(path!);
    }

    private ServiceResult<string> ResolveAsset(string id, string? path)
    {
        if (!AssetRules.TryValidatePath(path, out var error))
        {
            return ServiceResult<string>.Fail(ServiceStatus.BadRequest, error!);
        }

        var root = ProfileValidator.IsValidId(id) ? Path.Combine(Current.User.ProfilesDirectory, id) : null;
        if (root is null || !File.Exists(Path.Combine(root, ProfileSchema.FileName)))
        {
            return ServiceResult<string>.Fail(ServiceStatus.NotFound, $"No existe el perfil \"{id}\".");
        }

        var full = Path.GetFullPath(Path.Combine(root, path!));
        if (!full.StartsWith(Path.GetFullPath(root) + Path.DirectorySeparatorChar, StringComparison.Ordinal) || PassesThroughLink(root, full))
        {
            return ServiceResult<string>.Fail(ServiceStatus.BadRequest, "La ruta debe quedarse dentro de la carpeta del perfil.");
        }

        return ServiceResult<string>.Ok(full);
    }

    internal static bool PassesThroughLink(string root, string full)
    {
        var current = root;
        foreach (var segment in Path.GetRelativePath(root, full).Split(Path.DirectorySeparatorChar))
        {
            current = Path.Combine(current, segment);
            if (new FileInfo(current).LinkTarget is not null)
            {
                return true;
            }
        }

        return false;
    }

    private async Task<ServiceResult<SaveResponse>> SaveCoreAsync(
        Profile profile, string? expectedRevision, CancellationToken ct, bool approveEdited = false)
    {
        var workspace = Current;
        var result = await workspace.Store.SaveAsync(profile, expectedRevision, ct).ConfigureAwait(false);

        switch (result.Status)
        {
            case SaveStatus.Invalid:
                return ServiceResult<SaveResponse>.Fail(ServiceStatus.Invalid, "El perfil tiene errores y no se guardó.", result.Issues);
            case SaveStatus.Conflict:
                return ServiceResult<SaveResponse>.Fail(ServiceStatus.Conflict, result.Issues[0].Message, result.Issues);
        }

        // The store read this under the same lock as the write, so it is exactly the version that was replaced.
        var before = result.Previous;

        // Keep the version that was just replaced so it can be restored, even if it was edited by hand.
        if (before is not null)
        {
            var previousRevision = ProfileStore.ComputeRevision(before);
            if (!Db.History.List(workspace.UserId, profile.Id).Any(e => e.Revision == previousRevision))
            {
                Db.History.Add(workspace.UserId, profile.Id, previousRevision, Encoding.UTF8.GetString(before), HistorySource.File);
            }
        }

        var savedEntry = Db.History.Add(workspace.UserId, profile.Id, result.Revision!, Encoding.UTF8.GetString(ProfileJson.ToFileBytes(profile)), HistorySource.Editor);
        var approved = approveEdited ? ApproveEdited(workspace, profile, before, savedEntry.Id) : [];
        return ServiceResult<SaveResponse>.Ok(new SaveResponse(profile.Id, result.Revision!, result.Issues, approved));
    }

    // Runs only after the save succeeded, so a conflict or an invalid profile approves nothing.
    private IReadOnlyList<ApprovedAction> ApproveEdited(Workspace workspace, Profile saved, byte[]? before, long savedEntryId)
    {
        Profile? previous = before is null ? null : ParseStored(before);
        var userId = workspace.UserId;
        var previousRevision = before is null ? null : ProfileStore.ComputeRevision(before);

        // Lazy and newest first: only read if some candidate survives the comparison with the previous version. The
        // entry just added and the version just replaced were already compared, so they are skipped. The entry is
        // skipped by id, not by revision: undoing back to an older file gives the same bytes, and that older entry,
        // where the action was still pending, must count.
        IEnumerable<Profile> Older()
        {
            foreach (var entry in Db.History.List(userId, saved.Id))
            {
                if (entry.Id == savedEntryId || entry.Revision == previousRevision)
                {
                    continue;
                }

                if (ParseStored(Encoding.UTF8.GetBytes(entry.Json)) is { } version)
                {
                    yield return version;
                }
            }
        }

        var selected = SaveApprovals.Select(saved, previous, previousUnreadable: before is not null && previous is null,
            key => Db.Approvals.IsApproved(userId, key), Older);
        var approved = new List<ApprovedAction>();
        foreach (var action in selected)
        {
            Db.Approvals.Approve(userId, action.Key, action.Summary);
            // No summary here: it carries commands and URLs, which can hold secrets (plan §8).
            services.Log($"Acción aprobada al guardar (origen: editor; perfil \"{saved.Id}\"; ruta {action.Path}; tipo {action.Action.Type}).");
            approved.Add(new ApprovedAction(action.Path, action.Summary));
        }

        return approved;
    }

    // Same pipeline as loading a profile (migrate, then deserialize), so older versions are read too.
    private static Profile? ParseStored(byte[] bytes)
    {
        if (!ProfileJson.TryParseNode(bytes, out var node, out _) || node is not System.Text.Json.Nodes.JsonObject root)
        {
            return null;
        }

        if (!new ReN4.Core.Migration.ProfileMigrator().Migrate(root).IsSuccess)
        {
            return null;
        }

        return ProfileJson.TryDeserialize(root, out var profile, out _) ? profile : null;
    }

    private static (Profile? Profile, IReadOnlyList<ValidationIssue> Issues) Parse(byte[] body)
    {
        if (!ProfileJson.TryParseNode(body, out var node, out var issue))
        {
            return (null, [issue!]);
        }

        return ProfileJson.TryDeserialize(node!, out var profile, out issue) ? (profile, []) : (null, [issue!]);
    }

    private static ValidationIssue MismatchIssue(string bodyId, string urlId) =>
        new(IssueSeverity.Error, "/id", IssueCodes.IdMismatch, $"El id \"{bodyId}\" no coincide con el de la dirección (\"{urlId}\").");

    private static ServiceResult<ProfileResponse> NotFound(string id) =>
        ServiceResult<ProfileResponse>.Fail(ServiceStatus.NotFound, $"No existe el perfil \"{id}\".");
}
