using Microsoft.Data.Sqlite;

namespace ReN4.Storage;

/// <summary>
/// Entry point to <c>ren4.db</c>. Every operation opens its own connection from the
/// Microsoft.Data.Sqlite pool, so instances are safe to share between threads and processes.
/// </summary>
public sealed class Ren4Database
{
    private readonly string _connectionString;

    private Ren4Database(DataPaths paths, TimeProvider clock)
    {
        Paths = paths;
        Clock = clock;
        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = paths.DatabaseFile,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Cache = SqliteCacheMode.Private,
            Pooling = true,
            ForeignKeys = true,
            DefaultTimeout = 10,
        }.ToString();

        Users = new UserRepository(this);
        AppState = new AppStateRepository(this);
        Preferences = new PreferenceRepository(this);
        Devices = new DeviceStateRepository(this);
        Approvals = new ApprovalRepository(this);
        History = new ProfileHistoryRepository(this);
        ActionRuns = new ActionRunRepository(this);
    }

    public DataPaths Paths { get; }

    public TimeProvider Clock { get; }

    public UserRepository Users { get; }

    public AppStateRepository AppState { get; }

    public PreferenceRepository Preferences { get; }

    public DeviceStateRepository Devices { get; }

    public ApprovalRepository Approvals { get; }

    public ProfileHistoryRepository History { get; }

    public ActionRunRepository ActionRuns { get; }

    /// <summary>
    /// Creates the folders, opens <c>ren4.db</c> and applies pending migrations. If the file comes from a
    /// newer program, returns an error and leaves it untouched.
    /// </summary>
    public static StorageResult<Ren4Database> Open(DataPaths paths, TimeProvider? clock = null) =>
        Open(paths, Migrations.All, clock ?? TimeProvider.System);

    internal static StorageResult<Ren4Database> Open(
        DataPaths paths, IReadOnlyList<Migration> migrations, TimeProvider clock)
    {
        paths.EnsureCreated();
        var database = new Ren4Database(paths, clock);
        using (var connection = database.OpenConnection())
        {
            var result = Migrations.Run(connection, migrations, clock);
            if (!result.Success)
            {
                return StorageResult<Ren4Database>.Fail(result.Error!);
            }
        }

        DataPaths.RestrictFile(paths.DatabaseFile);
        return StorageResult<Ren4Database>.Ok(database);
    }

    /// <summary>Highest applied migration version.</summary>
    public int SchemaVersion()
    {
        using var connection = OpenConnection();
        return (int)(Sql.Scalar<long?>(connection, null, "SELECT MAX(version) FROM schema_migrations;") ?? 0);
    }

    /// <summary>Closes pooled connections so the files can be moved or deleted.</summary>
    public static void ReleaseConnections() => SqliteConnection.ClearAllPools();

    internal SqliteConnection OpenConnection()
    {
        var connection = new SqliteConnection(_connectionString);
        connection.Open();
        Sql.Execute(connection, null, "PRAGMA busy_timeout = 5000;");
        return connection;
    }
}
