using Microsoft.Data.Sqlite;

namespace ReN4.Storage.Tests;

public class DatabaseTests
{
    [Fact]
    public void ResolveUsesHomeVariableWhenSet()
    {
        var paths = DataPaths.Resolve(name => name == "REN4_HOME" ? "/tmp/ren4-fake-home" : null);

        Assert.Equal("/tmp/ren4-fake-home", paths.Root);
        Assert.Equal("/tmp/ren4-fake-home/ren4.db", paths.DatabaseFile);
    }

    [Fact]
    public void ResolveDefaultsToApplicationSupport()
    {
        var paths = DataPaths.Resolve(_ => null);

        Assert.EndsWith(Path.Combine("Library", "Application Support", "reN4"), paths.Root);
    }

    [Fact]
    public void ResolveIgnoresBlankHomeVariable()
    {
        var paths = DataPaths.Resolve(_ => "  ");

        Assert.EndsWith("reN4", paths.Root);
    }

    [Fact]
    public void EnsureCreatedMakesOwnerOnlyFolders()
    {
        using var home = new TempHome();

        home.Paths.EnsureUserDirectories("owner");

        foreach (var dir in new[] { home.Root, home.Paths.BackupsDirectory, home.Paths.LogsDirectory, home.Paths.ProfilesDirectory("owner") })
        {
            Assert.True(Directory.Exists(dir), dir);
            if (!OperatingSystem.IsWindows())
            {
                Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute, File.GetUnixFileMode(dir));
            }
        }
    }

    [Theory]
    [InlineData("../evil")]
    [InlineData("Owner")]
    [InlineData("")]
    public void UserFoldersRejectUnsafeIds(string id)
    {
        using var home = new TempHome();

        Assert.Throws<ArgumentException>(() => home.Paths.UserDirectory(id));
    }

    [Fact]
    public void FreshDatabaseAppliesInitialMigration()
    {
        using var home = new TempHome();

        var db = home.Open();

        Assert.Equal(1, db.SchemaVersion());
        Assert.True(File.Exists(home.Paths.DatabaseFile));
        foreach (var table in new[] { "users", "app_state", "preferences", "device_state", "approvals", "profile_history", "action_runs", "schema_migrations" })
        {
            Assert.Equal(1L, Db.Scalar<long>(db, $"SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = '{table}';"));
        }
    }

    [Fact]
    public void DatabaseUsesWalAndForeignKeys()
    {
        using var home = new TempHome();
        var db = home.Open();

        Assert.Equal("wal", Db.Scalar<string>(db, "PRAGMA journal_mode;"));
        Assert.Equal(1L, Db.Scalar<long>(db, "PRAGMA foreign_keys;"));
        Assert.Equal(5000L, Db.Scalar<long>(db, "PRAGMA busy_timeout;"));
    }

    [Fact]
    public void ForeignKeysRejectRowsOfUnknownUsers()
    {
        using var home = new TempHome();
        var db = home.Open();

        Assert.Throws<SqliteException>(() => db.Preferences.SetString("ghost", "theme", "dark"));
    }

    [Fact]
    public void ReopeningKeepsDataAndDoesNotReapplyMigrations()
    {
        using var home = new TempHome();
        var first = home.Open();
        first.Users.EnsureOwner("Ana");
        first.Preferences.SetInt32("owner", "brightness", 70);

        var second = home.Open();

        Assert.Equal(1, second.SchemaVersion());
        Assert.Equal(1L, Db.Scalar<long>(second, "SELECT COUNT(*) FROM schema_migrations;"));
        Assert.Equal("Ana", second.Users.Get("owner")!.DisplayName);
        Assert.Equal(70, second.Preferences.GetInt32("owner", "brightness"));
    }

    [Fact]
    public void NewMigrationIsAppliedOnReopen()
    {
        using var home = new TempHome();
        home.Open();
        var extra = new Migration(2, "extra", (c, tx) => Sql.Execute(c, tx, "CREATE TABLE extra (x INTEGER);"));

        var result = Ren4Database.Open(home.Paths, [.. Migrations.All, extra], home.Clock);

        Assert.True(result.IsSuccess);
        Assert.Equal(2, result.Value!.SchemaVersion());
        Assert.Equal(1L, Db.Scalar<long>(result.Value, "SELECT COUNT(*) FROM sqlite_master WHERE name = 'extra';"));
    }

    [Fact]
    public void FailedMigrationRollsBackCompletely()
    {
        using var home = new TempHome();
        home.Open();
        var broken = new Migration(2, "broken", (c, tx) =>
        {
            Sql.Execute(c, tx, "CREATE TABLE half_done (x INTEGER);");
            Sql.Execute(c, tx, "THIS IS NOT SQL;");
        });

        Assert.ThrowsAny<SqliteException>(() => Ren4Database.Open(home.Paths, [.. Migrations.All, broken], home.Clock));

        var db = home.Open();
        Assert.Equal(1, db.SchemaVersion());
        Assert.Equal(0L, Db.Scalar<long>(db, "SELECT COUNT(*) FROM sqlite_master WHERE name = 'half_done';"));
    }

    [Fact]
    public void FutureDatabaseIsReportedAndLeftUntouched()
    {
        using var home = new TempHome();
        home.Paths.EnsureCreated();
        SqliteTestHelpers.CreateFutureDatabase(home.Paths.DatabaseFile, 99);
        var before = File.ReadAllBytes(home.Paths.DatabaseFile);

        var result = Ren4Database.Open(home.Paths, home.Clock);

        Assert.False(result.IsSuccess);
        Assert.Contains("más nueva", result.Error);
        Ren4Database.ReleaseConnections();
        Assert.Equal(before, File.ReadAllBytes(home.Paths.DatabaseFile));
        Assert.False(File.Exists(home.Paths.DatabaseFile + "-wal"));
    }

    [Fact]
    public async Task ParallelWritersDoNotFail()
    {
        using var home = new TempHome();
        var db = home.Open();
        db.Users.EnsureOwner("Ana");

        await Task.WhenAll(Enumerable.Range(0, 40).Select(i => Task.Run(() =>
        {
            db.Preferences.SetInt32("owner", $"key-{i}", i);
            db.ActionRuns.Record("owner", null, "hotkey", "key:1,1", "ok", 5);
        })));

        Assert.Equal(40, db.Preferences.Keys("owner").Count);
        Assert.Equal(40, db.ActionRuns.List("owner", 1000).Count);
    }
}
