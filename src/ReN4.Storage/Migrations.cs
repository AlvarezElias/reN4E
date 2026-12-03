using Microsoft.Data.Sqlite;

namespace ReN4.Storage;

internal sealed record Migration(int Version, string Name, Action<SqliteConnection, SqliteTransaction> Apply);

internal sealed record MigrationResult(bool Success, int CurrentVersion, int SupportedVersion, string? Error);

internal static class Migrations
{
    public static IReadOnlyList<Migration> All { get; } =
    [
        new(1, "initial", Initial),
    ];

    public static MigrationResult Run(SqliteConnection connection, IReadOnlyList<Migration> migrations, TimeProvider clock)
    {
        var supported = migrations.Count == 0 ? 0 : migrations.Max(m => m.Version);

        // Look before touching anything: a database from a newer program stays untouched.
        var existing = ReadVersion(connection, null);
        if (existing > supported)
        {
            return TooNew(existing, supported);
        }

        Sql.Execute(connection, null, "PRAGMA journal_mode = WAL;");
        Sql.Execute(connection, null,
            "CREATE TABLE IF NOT EXISTS schema_migrations (version INTEGER PRIMARY KEY, name TEXT NOT NULL, applied_at TEXT NOT NULL);");

        foreach (var migration in migrations.OrderBy(m => m.Version))
        {
            // BEGIN IMMEDIATE so two processes starting together do not apply the same migration twice.
            using var tx = connection.BeginTransaction(deferred: false);
            var current = ReadVersion(connection, tx);
            if (current > supported)
            {
                return TooNew(current, supported);
            }

            if (migration.Version <= current)
            {
                continue;
            }

            migration.Apply(connection, tx);
            Sql.Execute(connection, tx,
                "INSERT INTO schema_migrations (version, name, applied_at) VALUES ($v, $n, $t);",
                ("$v", migration.Version), ("$n", migration.Name), ("$t", Sql.Time(clock.GetUtcNow())));
            tx.Commit();
        }

        return new MigrationResult(true, ReadVersion(connection, null), supported, null);
    }

    private static MigrationResult TooNew(int found, int supported) =>
        new(false, found, supported,
            $"La base de datos es de una versión más nueva ({found}) que la que soporta este programa ({supported}). No se modificó; actualiza reN4.");

    private static int ReadVersion(SqliteConnection connection, SqliteTransaction? tx)
    {
        if (Sql.Scalar<long?>(connection, tx,
                "SELECT 1 FROM sqlite_master WHERE type = 'table' AND name = 'schema_migrations';") is null)
        {
            return 0;
        }

        return (int)(Sql.Scalar<long?>(connection, tx, "SELECT MAX(version) FROM schema_migrations;") ?? 0);
    }

    private static void Initial(SqliteConnection connection, SqliteTransaction tx) =>
        Sql.Execute(connection, tx, """
            CREATE TABLE users (
                id TEXT PRIMARY KEY,
                display_name TEXT NOT NULL,
                created_at TEXT NOT NULL,
                last_used_at TEXT
            ) WITHOUT ROWID;

            CREATE TABLE app_state (
                key TEXT PRIMARY KEY,
                value TEXT NOT NULL
            ) WITHOUT ROWID;

            CREATE TABLE preferences (
                user_id TEXT NOT NULL REFERENCES users(id) ON DELETE CASCADE,
                key TEXT NOT NULL,
                value_json TEXT NOT NULL,
                PRIMARY KEY (user_id, key)
            ) WITHOUT ROWID;

            CREATE TABLE device_state (
                user_id TEXT NOT NULL REFERENCES users(id) ON DELETE CASCADE,
                serial_number TEXT NOT NULL,
                profile_id TEXT,
                page_id TEXT,
                updated_at TEXT NOT NULL,
                PRIMARY KEY (user_id, serial_number)
            ) WITHOUT ROWID;

            CREATE TABLE approvals (
                user_id TEXT NOT NULL REFERENCES users(id) ON DELETE CASCADE,
                content_hash TEXT NOT NULL,
                summary TEXT NOT NULL,
                approved_at TEXT NOT NULL,
                PRIMARY KEY (user_id, content_hash)
            ) WITHOUT ROWID;

            CREATE TABLE profile_history (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                user_id TEXT NOT NULL REFERENCES users(id) ON DELETE CASCADE,
                profile_id TEXT NOT NULL,
                revision TEXT NOT NULL,
                content_hash TEXT NOT NULL,
                json TEXT NOT NULL,
                source TEXT NOT NULL CHECK (source IN ('editor', 'file', 'import')),
                created_at TEXT NOT NULL
            );
            CREATE INDEX ix_profile_history_profile ON profile_history (user_id, profile_id, id);

            CREATE TABLE action_runs (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                user_id TEXT NOT NULL REFERENCES users(id) ON DELETE CASCADE,
                profile_id TEXT,
                action_type TEXT NOT NULL,
                trigger TEXT NOT NULL,
                result TEXT NOT NULL,
                duration_ms INTEGER NOT NULL,
                error TEXT,
                started_at TEXT NOT NULL
            );
            CREATE INDEX ix_action_runs_started ON action_runs (started_at);
            """);
}
