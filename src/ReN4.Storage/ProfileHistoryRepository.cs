using Microsoft.Data.Sqlite;

namespace ReN4.Storage;

/// <summary>Saved copies of profile JSON. The profile file stays the source of truth; this is only history.</summary>
public sealed class ProfileHistoryRepository
{
    public const int MaxPerProfile = 50;

    private readonly Ren4Database _db;

    internal ProfileHistoryRepository(Ren4Database db) => _db = db;

    /// <summary>Adds a revision and drops the oldest ones beyond <see cref="MaxPerProfile"/>, in one transaction.</summary>
    public ProfileHistoryEntry Add(string userId, string profileId, string revision, string json, HistorySource source)
    {
        var now = _db.Clock.GetUtcNow();
        var hash = ContentHash.Sha256(json);
        using var connection = _db.OpenConnection();
        using var tx = connection.BeginTransaction(deferred: false);
        Sql.Execute(connection, tx, """
            INSERT INTO profile_history (user_id, profile_id, revision, content_hash, json, source, created_at)
            VALUES ($u, $p, $r, $h, $j, $s, $now);
            """,
            ("$u", userId), ("$p", profileId), ("$r", revision), ("$h", hash), ("$j", json),
            ("$s", SourceToText(source)), ("$now", Sql.Time(now)));
        var id = Sql.Scalar<long>(connection, tx, "SELECT last_insert_rowid();");
        Sql.Execute(connection, tx, """
            DELETE FROM profile_history WHERE user_id = $u AND profile_id = $p AND id NOT IN (
                SELECT id FROM profile_history WHERE user_id = $u AND profile_id = $p ORDER BY id DESC LIMIT $max);
            """,
            ("$u", userId), ("$p", profileId), ("$max", MaxPerProfile));
        tx.Commit();
        return new ProfileHistoryEntry(id, userId, profileId, revision, hash, json, source, now);
    }

    /// <summary>Newest first.</summary>
    public IReadOnlyList<ProfileHistoryEntry> List(string userId, string profileId, int limit = MaxPerProfile)
    {
        using var connection = _db.OpenConnection();
        using var command = Sql.Command(connection, null, """
            SELECT id, user_id, profile_id, revision, content_hash, json, source, created_at FROM profile_history
            WHERE user_id = $u AND profile_id = $p ORDER BY id DESC LIMIT $limit;
            """,
            ("$u", userId), ("$p", profileId), ("$limit", Math.Max(limit, 0)));
        using var reader = command.ExecuteReader();
        var items = new List<ProfileHistoryEntry>();
        while (reader.Read())
        {
            items.Add(Read(reader));
        }

        return items;
    }

    public ProfileHistoryEntry? Get(string userId, long id)
    {
        using var connection = _db.OpenConnection();
        using var command = Sql.Command(connection, null, """
            SELECT id, user_id, profile_id, revision, content_hash, json, source, created_at FROM profile_history
            WHERE user_id = $u AND id = $id;
            """,
            ("$u", userId), ("$id", id));
        using var reader = command.ExecuteReader();
        return reader.Read() ? Read(reader) : null;
    }

    private static string SourceToText(HistorySource source) => source switch
    {
        HistorySource.Editor => "editor",
        HistorySource.File => "file",
        HistorySource.Import => "import",
        _ => throw new ArgumentOutOfRangeException(nameof(source)),
    };

    private static HistorySource TextToSource(string text) => text switch
    {
        "editor" => HistorySource.Editor,
        "file" => HistorySource.File,
        _ => HistorySource.Import,
    };

    private static ProfileHistoryEntry Read(SqliteDataReader reader) => new(
        reader.GetInt64(0), reader.GetString(1), reader.GetString(2), reader.GetString(3), reader.GetString(4),
        reader.GetString(5), TextToSource(reader.GetString(6)), Sql.ParseTime(reader.GetString(7)));
}
