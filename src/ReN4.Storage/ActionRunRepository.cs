using Microsoft.Data.Sqlite;

namespace ReN4.Storage;

/// <summary>Execution log. Stores outcome and timing only: never command output or typed text.</summary>
public sealed class ActionRunRepository
{
    public const int RetentionDays = 30;
    private const int MaxErrorLength = 500;

    private readonly Ren4Database _db;

    internal ActionRunRepository(Ren4Database db) => _db = db;

    public ActionRunRecord Record(
        string userId, string? profileId, string actionType, string trigger, string result,
        long durationMs, string? error = null, DateTimeOffset? startedAt = null)
    {
        var started = startedAt ?? _db.Clock.GetUtcNow();
        var shortError = error is { Length: > MaxErrorLength } ? error[..MaxErrorLength] : error;
        using var connection = _db.OpenConnection();
        Sql.Execute(connection, null, """
            INSERT INTO action_runs (user_id, profile_id, action_type, trigger, result, duration_ms, error, started_at)
            VALUES ($u, $p, $a, $t, $r, $d, $e, $s);
            """,
            ("$u", userId), ("$p", profileId), ("$a", actionType), ("$t", trigger), ("$r", result),
            ("$d", durationMs), ("$e", shortError), ("$s", Sql.Time(started)));
        var id = Sql.Scalar<long>(connection, null, "SELECT last_insert_rowid();");
        return new ActionRunRecord(id, userId, profileId, actionType, trigger, result, durationMs, shortError, started);
    }

    /// <summary>Newest first.</summary>
    public IReadOnlyList<ActionRunRecord> List(string userId, int limit = 100)
    {
        using var connection = _db.OpenConnection();
        using var command = Sql.Command(connection, null, """
            SELECT id, user_id, profile_id, action_type, trigger, result, duration_ms, error, started_at
            FROM action_runs WHERE user_id = $u ORDER BY started_at DESC, id DESC LIMIT $limit;
            """,
            ("$u", userId), ("$limit", Math.Max(limit, 0)));
        using var reader = command.ExecuteReader();
        var items = new List<ActionRunRecord>();
        while (reader.Read())
        {
            items.Add(Read(reader));
        }

        return items;
    }

    /// <summary>Deletes runs older than <see cref="RetentionDays"/> days and returns how many.</summary>
    public int Purge()
    {
        var cutoff = _db.Clock.GetUtcNow().AddDays(-RetentionDays);
        using var connection = _db.OpenConnection();
        return Sql.Execute(connection, null, "DELETE FROM action_runs WHERE started_at < $cutoff;",
            ("$cutoff", Sql.Time(cutoff)));
    }

    private static ActionRunRecord Read(SqliteDataReader reader) => new(
        reader.GetInt64(0), reader.GetString(1), Sql.NullableString(reader, 2), reader.GetString(3),
        reader.GetString(4), reader.GetString(5), reader.GetInt64(6), Sql.NullableString(reader, 7),
        Sql.ParseTime(reader.GetString(8)));
}
