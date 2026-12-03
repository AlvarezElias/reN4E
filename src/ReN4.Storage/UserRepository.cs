using Microsoft.Data.Sqlite;

namespace ReN4.Storage;

public sealed class UserRepository
{
    private const int SqliteConstraint = 19;
    private readonly Ren4Database _db;

    internal UserRepository(Ren4Database db) => _db = db;

    /// <summary>Creates <c>owner</c> on first run; later calls return it unchanged.</summary>
    public UserRecord EnsureOwner(string displayName)
    {
        var name = string.IsNullOrWhiteSpace(displayName) ? "Propietario" : displayName.Trim();
        using (var connection = _db.OpenConnection())
        {
            Sql.Execute(connection, null,
                "INSERT OR IGNORE INTO users (id, display_name, created_at) VALUES ($id, $name, $now);",
                ("$id", UserId.Owner), ("$name", name), ("$now", Sql.Time(_db.Clock.GetUtcNow())));
        }

        _db.Paths.EnsureUserDirectories(UserId.Owner);
        return Get(UserId.Owner)!;
    }

    public StorageResult<UserRecord> Create(string id, string displayName)
    {
        if (!UserId.IsValid(id))
        {
            return StorageResult<UserRecord>.Fail("El id del usuario debe tener de 1 a 32 caracteres entre a-z, 0-9 y guion.");
        }

        if (string.IsNullOrWhiteSpace(displayName))
        {
            return StorageResult<UserRecord>.Fail("El nombre del usuario no puede estar vacío.");
        }

        try
        {
            using var connection = _db.OpenConnection();
            Sql.Execute(connection, null,
                "INSERT INTO users (id, display_name, created_at) VALUES ($id, $name, $now);",
                ("$id", id), ("$name", displayName.Trim()), ("$now", Sql.Time(_db.Clock.GetUtcNow())));
        }
        catch (SqliteException e) when (e.SqliteErrorCode == SqliteConstraint)
        {
            return StorageResult<UserRecord>.Fail($"Ya existe un usuario con el id \"{id}\".");
        }

        _db.Paths.EnsureUserDirectories(id);
        return StorageResult<UserRecord>.Ok(Get(id)!);
    }

    public UserRecord? Get(string id)
    {
        using var connection = _db.OpenConnection();
        using var command = Sql.Command(connection, null,
            "SELECT id, display_name, created_at, last_used_at FROM users WHERE id = $id;", ("$id", id));
        using var reader = command.ExecuteReader();
        return reader.Read() ? Read(reader) : null;
    }

    public bool Exists(string id) => Get(id) is not null;

    public IReadOnlyList<UserRecord> List()
    {
        using var connection = _db.OpenConnection();
        using var command = Sql.Command(connection, null,
            "SELECT id, display_name, created_at, last_used_at FROM users ORDER BY created_at, id;");
        using var reader = command.ExecuteReader();
        var users = new List<UserRecord>();
        while (reader.Read())
        {
            users.Add(Read(reader));
        }

        return users;
    }

    /// <summary>Stamps <c>last_used_at</c> with now. Returns false if the user does not exist.</summary>
    public bool MarkUsed(string id)
    {
        using var connection = _db.OpenConnection();
        return Sql.Execute(connection, null, "UPDATE users SET last_used_at = $now WHERE id = $id;",
            ("$now", Sql.Time(_db.Clock.GetUtcNow())), ("$id", id)) > 0;
    }

    private static UserRecord Read(SqliteDataReader reader) => new(
        reader.GetString(0),
        reader.GetString(1),
        Sql.ParseTime(reader.GetString(2)),
        Sql.NullableString(reader, 3) is { } used ? Sql.ParseTime(used) : null);
}
