using Microsoft.Data.Sqlite;

namespace ReN4.Storage;

/// <summary>Active profile and page per user and device serial number.</summary>
public sealed class DeviceStateRepository
{
    private readonly Ren4Database _db;

    internal DeviceStateRepository(Ren4Database db) => _db = db;

    public void Set(string userId, string serialNumber, string? profileId, string? pageId)
    {
        using var connection = _db.OpenConnection();
        Sql.Execute(connection, null, """
            INSERT INTO device_state (user_id, serial_number, profile_id, page_id, updated_at)
            VALUES ($u, $s, $p, $g, $now)
            ON CONFLICT(user_id, serial_number) DO UPDATE SET
                profile_id = excluded.profile_id, page_id = excluded.page_id, updated_at = excluded.updated_at;
            """,
            ("$u", userId), ("$s", serialNumber), ("$p", profileId), ("$g", pageId),
            ("$now", Sql.Time(_db.Clock.GetUtcNow())));
    }

    public DeviceStateRecord? Get(string userId, string serialNumber)
    {
        using var connection = _db.OpenConnection();
        using var command = Sql.Command(connection, null,
            "SELECT user_id, serial_number, profile_id, page_id, updated_at FROM device_state WHERE user_id = $u AND serial_number = $s;",
            ("$u", userId), ("$s", serialNumber));
        using var reader = command.ExecuteReader();
        return reader.Read() ? Read(reader) : null;
    }

    public IReadOnlyList<DeviceStateRecord> List(string userId)
    {
        using var connection = _db.OpenConnection();
        using var command = Sql.Command(connection, null,
            "SELECT user_id, serial_number, profile_id, page_id, updated_at FROM device_state WHERE user_id = $u ORDER BY serial_number;",
            ("$u", userId));
        using var reader = command.ExecuteReader();
        var items = new List<DeviceStateRecord>();
        while (reader.Read())
        {
            items.Add(Read(reader));
        }

        return items;
    }

    public bool Delete(string userId, string serialNumber)
    {
        using var connection = _db.OpenConnection();
        return Sql.Execute(connection, null, "DELETE FROM device_state WHERE user_id = $u AND serial_number = $s;",
            ("$u", userId), ("$s", serialNumber)) > 0;
    }

    private static DeviceStateRecord Read(SqliteDataReader reader) => new(
        reader.GetString(0), reader.GetString(1), Sql.NullableString(reader, 2), Sql.NullableString(reader, 3),
        Sql.ParseTime(reader.GetString(4)));
}
