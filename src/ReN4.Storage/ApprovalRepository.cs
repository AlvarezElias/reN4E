using Microsoft.Data.Sqlite;

namespace ReN4.Storage;

/// <summary>
/// Approvals of sensitive actions, keyed by user and content hash. They live here and not in the
/// profile so an imported profile cannot bring its own approvals.
/// </summary>
public sealed class ApprovalRepository
{
    private readonly Ren4Database _db;

    internal ApprovalRepository(Ren4Database db) => _db = db;

    /// <summary>Approves <paramref name="contentHash"/> (64 lowercase hex chars). Re-approving refreshes the summary and time.</summary>
    public ApprovalRecord Approve(string userId, string contentHash, string summary)
    {
        RequireHash(contentHash);
        var now = _db.Clock.GetUtcNow();
        using var connection = _db.OpenConnection();
        Sql.Execute(connection, null, """
            INSERT INTO approvals (user_id, content_hash, summary, approved_at) VALUES ($u, $h, $s, $now)
            ON CONFLICT(user_id, content_hash) DO UPDATE SET summary = excluded.summary, approved_at = excluded.approved_at;
            """,
            ("$u", userId), ("$h", contentHash), ("$s", summary), ("$now", Sql.Time(now)));
        return new ApprovalRecord(userId, contentHash, summary, now);
    }

    public bool Revoke(string userId, string contentHash)
    {
        using var connection = _db.OpenConnection();
        return Sql.Execute(connection, null, "DELETE FROM approvals WHERE user_id = $u AND content_hash = $h;",
            ("$u", userId), ("$h", contentHash)) > 0;
    }

    public bool IsApproved(string userId, string contentHash) => Get(userId, contentHash) is not null;

    public ApprovalRecord? Get(string userId, string contentHash)
    {
        using var connection = _db.OpenConnection();
        using var command = Sql.Command(connection, null,
            "SELECT user_id, content_hash, summary, approved_at FROM approvals WHERE user_id = $u AND content_hash = $h;",
            ("$u", userId), ("$h", contentHash));
        using var reader = command.ExecuteReader();
        return reader.Read() ? Read(reader) : null;
    }

    public IReadOnlyList<ApprovalRecord> List(string userId)
    {
        using var connection = _db.OpenConnection();
        using var command = Sql.Command(connection, null,
            "SELECT user_id, content_hash, summary, approved_at FROM approvals WHERE user_id = $u ORDER BY approved_at, content_hash;",
            ("$u", userId));
        using var reader = command.ExecuteReader();
        var items = new List<ApprovalRecord>();
        while (reader.Read())
        {
            items.Add(Read(reader));
        }

        return items;
    }

    private static void RequireHash(string hash)
    {
        if (!ContentHash.IsValid(hash))
        {
            throw new ArgumentException("El hash debe ser un SHA-256 en hexadecimal minúscula (64 caracteres).", nameof(hash));
        }
    }

    private static ApprovalRecord Read(SqliteDataReader reader) => new(
        reader.GetString(0), reader.GetString(1), reader.GetString(2), Sql.ParseTime(reader.GetString(3)));
}
