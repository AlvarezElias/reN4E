namespace ReN4.Storage.Tests;

public class DataTests
{
    private static (TempHome Home, Ren4Database Db) Setup()
    {
        var home = new TempHome();
        var db = home.Open();
        db.Users.EnsureOwner("Ana");
        db.Users.Create("beto", "Beto");
        return (home, db);
    }

    [Fact]
    public void IconPacksDirectoryIsPerUserAndOwnerOnly()
    {
        var (home, db) = Setup();
        using var _ = home;

        var owner = db.Paths.EnsureIconPacksDirectory("owner");

        Assert.Equal(Path.Combine(db.Paths.UserDirectory("owner"), "iconpacks"), owner);
        Assert.NotEqual(owner, db.Paths.IconPacksDirectory("beto"));
        Assert.True(Directory.Exists(owner));
        if (!OperatingSystem.IsWindows())
        {
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute, File.GetUnixFileMode(owner));
        }

        Assert.Throws<ArgumentException>(() => db.Paths.IconPacksDirectory("../x"));
    }

    [Fact]
    public void PreferencesRoundTripPrimitives()
    {
        var (home, db) = Setup();
        using var _ = home;

        db.Preferences.SetString("owner", "theme", "oscuro");
        db.Preferences.SetInt32("owner", "brightness", 80);
        db.Preferences.SetBoolean("owner", "pinned", true);
        db.Preferences.SetDouble("owner", "gain", 0.5);

        Assert.Equal("oscuro", db.Preferences.GetString("owner", "theme"));
        Assert.Equal(80, db.Preferences.GetInt32("owner", "brightness"));
        Assert.True(db.Preferences.GetBoolean("owner", "pinned"));
        Assert.Equal(0.5, db.Preferences.GetDouble("owner", "gain"));
        Assert.Null(db.Preferences.GetInt32("owner", "missing"));
    }

    [Fact]
    public void PreferencesRoundTripObjectsAsJson()
    {
        var (home, db) = Setup();
        using var _ = home;

        db.Preferences.Set("owner", "panel", new Panel("claro", 5), TestJson.Default.Panel);

        Assert.Equal(new Panel("claro", 5), db.Preferences.Get("owner", "panel", TestJson.Default.Panel));
        Assert.Equal("""{"Theme":"claro","Columns":5}""", db.Preferences.GetRaw("owner", "panel"));
    }

    [Fact]
    public void PreferencesOverwriteDeleteAndMismatch()
    {
        var (home, db) = Setup();
        using var _ = home;
        db.Preferences.SetInt32("owner", "n", 1);
        db.Preferences.SetInt32("owner", "n", 2);

        Assert.Equal(2, db.Preferences.GetInt32("owner", "n"));
        Assert.Null(db.Preferences.GetBoolean("owner", "n"));
        Assert.True(db.Preferences.Delete("owner", "n"));
        Assert.False(db.Preferences.Delete("owner", "n"));
        Assert.Null(db.Preferences.GetInt32("owner", "n"));
    }

    [Fact]
    public void UsersDoNotSeeEachOthersData()
    {
        var (home, db) = Setup();
        using var _ = home;
        var hash = Sha.Of("rm -rf x");

        db.Preferences.SetString("owner", "theme", "oscuro");
        db.DeviceStateSet("owner");
        db.Approvals.Approve("owner", hash, "terminal");
        db.History.Add("owner", "dev", "r1", "{}", HistorySource.Editor);
        db.ActionRuns.Record("owner", "dev", "hotkey", "key", "ok", 3);

        Assert.Null(db.Preferences.GetString("beto", "theme"));
        Assert.Null(db.Devices.Get("beto", "SN1"));
        Assert.False(db.Approvals.IsApproved("beto", hash));
        Assert.Empty(db.History.List("beto", "dev"));
        Assert.Empty(db.ActionRuns.List("beto"));
        Assert.Equal("oscuro", db.Preferences.GetString("owner", "theme"));
    }

    [Fact]
    public void DeviceStateIsPerUserAndSerial()
    {
        var (home, db) = Setup();
        using var _ = home;

        db.Devices.Set("owner", "SN1", "dev", "p1");
        db.Devices.Set("owner", "SN2", "otro", null);
        home.Clock.Advance(TimeSpan.FromMinutes(5));
        db.Devices.Set("owner", "SN1", "dev", "p2");

        var state = db.Devices.Get("owner", "SN1")!;
        Assert.Equal("p2", state.PageId);
        Assert.Equal(home.Clock.GetUtcNow(), state.UpdatedAt);
        Assert.Null(db.Devices.Get("owner", "SN2")!.PageId);
        Assert.Equal(2, db.Devices.List("owner").Count);
        Assert.True(db.Devices.Delete("owner", "SN2"));
        Assert.Single(db.Devices.List("owner"));
    }

    [Fact]
    public void ContentHashIsLowercaseSha256()
    {
        Assert.Equal("ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad", ContentHash.Sha256("abc"));
        Assert.True(ContentHash.IsValid(ContentHash.Sha256("x")));
        Assert.False(ContentHash.IsValid("ABC"));
        Assert.False(ContentHash.IsValid(new string('A', 64)));
    }

    [Fact]
    public void ApprovalsApproveQueryAndRevoke()
    {
        var (home, db) = Setup();
        using var _ = home;
        var hash = Sha.Of("open -a Terminal");

        var approval = db.Approvals.Approve("owner", hash, "Abrir Terminal");

        Assert.True(db.Approvals.IsApproved("owner", hash));
        Assert.Equal("Abrir Terminal", db.Approvals.Get("owner", hash)!.Summary);
        Assert.Equal(approval.ApprovedAt, home.Clock.GetUtcNow());
        Assert.True(db.Approvals.Revoke("owner", hash));
        Assert.False(db.Approvals.IsApproved("owner", hash));
        Assert.False(db.Approvals.Revoke("owner", hash));
    }

    [Fact]
    public void ApprovalDependsOnExactContent()
    {
        var (home, db) = Setup();
        using var _ = home;
        db.Approvals.Approve("owner", Sha.Of("echo hola"), "eco");

        Assert.False(db.Approvals.IsApproved("owner", Sha.Of("echo hola ")));
        Assert.True(db.Approvals.IsApproved("owner", Sha.Of("echo hola")));
    }

    [Fact]
    public void ReapprovingDoesNotDuplicateAndListIsPerUser()
    {
        var (home, db) = Setup();
        using var _ = home;
        var hash = Sha.Of("a");
        db.Approvals.Approve("owner", hash, "uno");
        db.Approvals.Approve("owner", hash, "dos");
        db.Approvals.Approve("beto", Sha.Of("b"), "otro");

        var list = db.Approvals.List("owner");
        Assert.Single(list);
        Assert.Equal("dos", list[0].Summary);
    }

    [Fact]
    public void ApproveRejectsMalformedHash()
    {
        var (home, db) = Setup();
        using var _ = home;

        Assert.Throws<ArgumentException>(() => db.Approvals.Approve("owner", "abc", "x"));
        Assert.Throws<ArgumentException>(() => db.Approvals.Approve("owner", Sha.Of("a").ToUpperInvariant(), "x"));
    }

    [Fact]
    public void HistoryKeepsOnlyLastFiftyPerProfile()
    {
        var (home, db) = Setup();
        using var _ = home;

        for (var i = 1; i <= 60; i++)
        {
            db.History.Add("owner", "dev", $"rev-{i}", $$"""{"n":{{i}}}""", HistorySource.File);
        }

        var list = db.History.List("owner", "dev");
        Assert.Equal(50, list.Count);
        Assert.Equal("rev-60", list[0].Revision);
        Assert.Equal("rev-11", list[^1].Revision);
        Assert.Equal(50L, Db.Scalar<long>(db, "SELECT COUNT(*) FROM profile_history;"));
    }

    [Fact]
    public void HistoryRetentionIsIndependentPerProfileAndUser()
    {
        var (home, db) = Setup();
        using var _ = home;

        for (var i = 0; i < 55; i++)
        {
            db.History.Add("owner", "dev", $"r{i}", "{}", HistorySource.Editor);
        }

        db.History.Add("owner", "otro", "r0", "{}", HistorySource.Editor);
        db.History.Add("beto", "dev", "r0", "{}", HistorySource.Import);

        Assert.Equal(50, db.History.List("owner", "dev").Count);
        Assert.Single(db.History.List("owner", "otro"));
        Assert.Single(db.History.List("beto", "dev"));
    }

    [Fact]
    public void HistoryStoresJsonHashAndSource()
    {
        var (home, db) = Setup();
        using var _ = home;
        var json = """{"name":"Desarrollo"}""";

        var added = db.History.Add("owner", "dev", "abc", json, HistorySource.Import);
        var loaded = db.History.Get("owner", added.Id)!;

        Assert.Equal(json, loaded.Json);
        Assert.Equal(Sha.Of(json), loaded.ContentHash);
        Assert.Equal(HistorySource.Import, loaded.Source);
        Assert.Null(db.History.Get("beto", added.Id));
    }

    [Fact]
    public void ActionRunsPurgeAfterThirtyDays()
    {
        var (home, db) = Setup();
        using var _ = home;
        db.ActionRuns.Record("owner", "dev", "app.open", "key:1,1", "ok", 12);
        home.Clock.Advance(TimeSpan.FromDays(29));
        db.ActionRuns.Record("owner", "dev", "app.open", "key:1,2", "ok", 12);
        home.Clock.Advance(TimeSpan.FromDays(2));

        Assert.Equal(1, db.ActionRuns.Purge());

        var left = db.ActionRuns.List("owner");
        Assert.Single(left);
        Assert.Equal("key:1,2", left[0].Trigger);
    }

    [Fact]
    public void ActionRunsTruncateLongErrors()
    {
        var (home, db) = Setup();
        using var _ = home;

        var run = db.ActionRuns.Record("owner", null, "process.run", "key:1,1", "error", 7, new string('x', 2000));

        Assert.Equal(500, run.Error!.Length);
        Assert.Equal(500, db.ActionRuns.List("owner")[0].Error!.Length);
        Assert.Null(db.ActionRuns.List("owner")[0].ProfileId);
    }

    [Fact]
    public void ValuesWithQuotesAreStoredLiterally()
    {
        var (home, db) = Setup();
        using var _ = home;
        var nasty = "x'); DROP TABLE users; --";

        db.Preferences.SetString("owner", nasty, nasty);

        Assert.Equal(nasty, db.Preferences.GetString("owner", nasty));
        Assert.Equal(2, db.Users.List().Count);
    }
}

internal static class DataTestExtensions
{
    public static void DeviceStateSet(this Ren4Database db, string userId) =>
        db.Devices.Set(userId, "SN1", "dev", "p1");
}
