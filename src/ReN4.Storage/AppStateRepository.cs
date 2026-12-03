namespace ReN4.Storage;

public sealed class AppStateRepository
{
    private const string ActiveUserKey = "active_user";
    private readonly Ren4Database _db;

    internal AppStateRepository(Ren4Database db) => _db = db;

    public string? Get(string key)
    {
        using var connection = _db.OpenConnection();
        return Sql.Scalar<string>(connection, null, "SELECT value FROM app_state WHERE key = $k;", ("$k", key));
    }

    public void Set(string key, string value)
    {
        using var connection = _db.OpenConnection();
        Sql.Execute(connection, null,
            "INSERT INTO app_state (key, value) VALUES ($k, $v) ON CONFLICT(key) DO UPDATE SET value = excluded.value;",
            ("$k", key), ("$v", value));
    }

    /// <summary>The stored active user, or <c>owner</c> when none is stored or it no longer exists.</summary>
    public string GetActiveUserId()
    {
        var stored = Get(ActiveUserKey);
        return stored is not null && _db.Users.Exists(stored) ? stored : UserId.Owner;
    }

    public StorageResult<string> SetActiveUserId(string userId)
    {
        if (!_db.Users.Exists(userId))
        {
            return StorageResult<string>.Fail($"No existe el usuario \"{userId}\".");
        }

        Set(ActiveUserKey, userId);
        return StorageResult<string>.Ok(userId);
    }
}
