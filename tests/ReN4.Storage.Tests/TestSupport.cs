using System.Text.Json.Serialization;
using Microsoft.Data.Sqlite;

namespace ReN4.Storage.Tests;

/// <summary>A throwaway data folder. Never touches the real reN4 or HotSpot folders.</summary>
internal sealed class TempHome : IDisposable
{
    public TempHome()
    {
        Root = Path.Combine(Path.GetTempPath(), "ren4-storage-tests-" + Guid.NewGuid().ToString("N"));
        Paths = DataPaths.FromRoot(Root);
    }

    public string Root { get; }

    public DataPaths Paths { get; }

    public FakeClock Clock { get; } = new();

    public Ren4Database Open()
    {
        var result = Ren4Database.Open(Paths, Clock);
        Assert.True(result.IsSuccess, result.Error);
        return result.Value!;
    }

    public void Dispose()
    {
        Ren4Database.ReleaseConnections();
        if (Directory.Exists(Root))
        {
            Directory.Delete(Root, recursive: true);
        }
    }
}

internal sealed class FakeClock : TimeProvider
{
    private DateTimeOffset _now = new(2026, 1, 15, 12, 0, 0, TimeSpan.Zero);

    public override DateTimeOffset GetUtcNow() => _now;

    public void Advance(TimeSpan by) => _now += by;
}

internal static class Db
{
    public static T? Scalar<T>(Ren4Database db, string sql)
    {
        using var connection = db.OpenConnection();
        return Sql.Scalar<T>(connection, null, sql);
    }
}

internal sealed record Panel(string Theme, int Columns);

[JsonSerializable(typeof(Panel))]
internal sealed partial class TestJson : JsonSerializerContext;

internal static class Sha
{
    public static string Of(string text) => ContentHash.Sha256(text);
}

internal static class SqliteTestHelpers
{
    public static void CreateFutureDatabase(string path, int version)
    {
        var connection = new SqliteConnection($"Data Source={path};Pooling=False");
        connection.Open();
        using (connection)
        {
            Sql.Execute(connection, null,
                "CREATE TABLE schema_migrations (version INTEGER PRIMARY KEY, name TEXT NOT NULL, applied_at TEXT NOT NULL);");
            Sql.Execute(connection, null,
                "INSERT INTO schema_migrations VALUES ($v, 'future', '2030-01-01T00:00:00.0000000Z');", ("$v", version));
        }
    }
}
