namespace ReN4.Storage;

/// <summary>The user a command or request runs as, with that user's folders.</summary>
public sealed record UserContext(UserRecord User, string UserDirectory, string ProfilesDirectory, string SettingsFile)
{
    public string UserId => User.Id;

    /// <summary>
    /// Resolution order: explicit id, then the active user stored in <c>app_state</c>, then <c>owner</c>.
    /// Folders are created if missing. <c>owner</c> must already exist (see <see cref="UserRepository.EnsureOwner"/>).
    /// </summary>
    public static StorageResult<UserContext> Resolve(Ren4Database db, string? explicitUserId = null)
    {
        string id;
        if (!string.IsNullOrWhiteSpace(explicitUserId))
        {
            id = explicitUserId;
            if (!Storage.UserId.IsValid(id))
            {
                return StorageResult<UserContext>.Fail($"El id de usuario \"{id}\" no es válido.");
            }
        }
        else
        {
            id = db.AppState.GetActiveUserId();
        }

        var user = db.Users.Get(id);
        if (user is null)
        {
            return StorageResult<UserContext>.Fail(id == Storage.UserId.Owner
                ? "Todavía no se creó el usuario \"owner\"."
                : $"No existe el usuario \"{id}\".");
        }

        db.Paths.EnsureUserDirectories(id);
        return StorageResult<UserContext>.Ok(new UserContext(
            user, db.Paths.UserDirectory(id), db.Paths.ProfilesDirectory(id), db.Paths.SettingsFile(id)));
    }
}
