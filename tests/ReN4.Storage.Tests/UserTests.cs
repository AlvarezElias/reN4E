namespace ReN4.Storage.Tests;

public class UserTests
{
    [Fact]
    public void EnsureOwnerCreatesOwnerAndFolders()
    {
        using var home = new TempHome();
        var db = home.Open();

        var owner = db.Users.EnsureOwner("Ana");

        Assert.Equal("owner", owner.Id);
        Assert.Equal("Ana", owner.DisplayName);
        Assert.Equal(home.Clock.GetUtcNow(), owner.CreatedAt);
        Assert.Null(owner.LastUsedAt);
        Assert.True(Directory.Exists(home.Paths.ProfilesDirectory("owner")));
    }

    [Fact]
    public void EnsureOwnerIsIdempotentAndKeepsFirstName()
    {
        using var home = new TempHome();
        var db = home.Open();
        db.Users.EnsureOwner("Ana");

        var again = db.Users.EnsureOwner("Otro");

        Assert.Equal("Ana", again.DisplayName);
        Assert.Single(db.Users.List());
    }

    [Fact]
    public void CreateAddsUserWithFolders()
    {
        using var home = new TempHome();
        var db = home.Open();

        var result = db.Users.Create("sofia-2", "Sofía");

        Assert.True(result.IsSuccess);
        Assert.Equal("Sofía", db.Users.Get("sofia-2")!.DisplayName);
        Assert.True(Directory.Exists(home.Paths.ProfilesDirectory("sofia-2")));
    }

    [Theory]
    [InlineData("")]
    [InlineData("Owner")]
    [InlineData("con espacio")]
    [InlineData("../x")]
    [InlineData("a_b")]
    [InlineData("123456789012345678901234567890123")]
    public void CreateRejectsInvalidIds(string id)
    {
        using var home = new TempHome();
        var db = home.Open();

        var result = db.Users.Create(id, "Nombre");

        Assert.False(result.IsSuccess);
        Assert.Empty(db.Users.List());
    }

    [Fact]
    public void CreateAcceptsMaxLengthId()
    {
        using var home = new TempHome();
        var db = home.Open();

        Assert.True(db.Users.Create(new string('a', 32), "Largo").IsSuccess);
    }

    [Fact]
    public void CreateRejectsDuplicateAndBlankName()
    {
        using var home = new TempHome();
        var db = home.Open();
        db.Users.Create("ana", "Ana");

        Assert.Contains("Ya existe", db.Users.Create("ana", "Otra").Error);
        Assert.False(db.Users.Create("luis", "  ").IsSuccess);
    }

    [Fact]
    public void ListIsOrderedByCreation()
    {
        using var home = new TempHome();
        var db = home.Open();
        db.Users.EnsureOwner("Ana");
        home.Clock.Advance(TimeSpan.FromMinutes(1));
        db.Users.Create("beto", "Beto");

        Assert.Equal(["owner", "beto"], db.Users.List().Select(u => u.Id));
    }

    [Fact]
    public void MarkUsedStampsLastUse()
    {
        using var home = new TempHome();
        var db = home.Open();
        db.Users.EnsureOwner("Ana");
        home.Clock.Advance(TimeSpan.FromHours(2));

        Assert.True(db.Users.MarkUsed("owner"));
        Assert.False(db.Users.MarkUsed("nadie"));

        Assert.Equal(home.Clock.GetUtcNow(), db.Users.Get("owner")!.LastUsedAt);
    }

    [Fact]
    public void ActiveUserDefaultsToOwnerAndCanChange()
    {
        using var home = new TempHome();
        var db = home.Open();
        db.Users.EnsureOwner("Ana");
        db.Users.Create("beto", "Beto");

        Assert.Equal("owner", db.AppState.GetActiveUserId());
        Assert.True(db.AppState.SetActiveUserId("beto").IsSuccess);
        Assert.Equal("beto", db.AppState.GetActiveUserId());
        Assert.False(db.AppState.SetActiveUserId("nadie").IsSuccess);
        Assert.Equal("beto", db.AppState.GetActiveUserId());
    }

    [Fact]
    public void ActiveUserFallsBackToOwnerWhenStoredOneIsGone()
    {
        using var home = new TempHome();
        var db = home.Open();
        db.Users.EnsureOwner("Ana");
        db.AppState.Set("active_user", "fantasma");

        Assert.Equal("owner", db.AppState.GetActiveUserId());
    }

    [Fact]
    public void UserContextPrefersExplicitThenStoredThenOwner()
    {
        using var home = new TempHome();
        var db = home.Open();
        db.Users.EnsureOwner("Ana");
        db.Users.Create("beto", "Beto");
        db.Users.Create("carla", "Carla");

        Assert.Equal("owner", UserContext.Resolve(db).Value!.UserId);

        db.AppState.SetActiveUserId("beto");
        Assert.Equal("beto", UserContext.Resolve(db).Value!.UserId);
        Assert.Equal("carla", UserContext.Resolve(db, "carla").Value!.UserId);
    }

    [Fact]
    public void UserContextExposesUserFolders()
    {
        using var home = new TempHome();
        var db = home.Open();
        db.Users.EnsureOwner("Ana");

        var context = UserContext.Resolve(db).Value!;

        Assert.Equal(home.Paths.ProfilesDirectory("owner"), context.ProfilesDirectory);
        Assert.Equal(Path.Combine(home.Paths.UserDirectory("owner"), "settings.json"), context.SettingsFile);
        Assert.True(Directory.Exists(context.ProfilesDirectory));
    }

    [Fact]
    public void UserContextFailsForUnknownOrInvalidUsers()
    {
        using var home = new TempHome();
        var db = home.Open();

        Assert.Contains("owner", UserContext.Resolve(db).Error);
        db.Users.EnsureOwner("Ana");
        Assert.Contains("No existe", UserContext.Resolve(db, "nadie").Error);
        Assert.False(UserContext.Resolve(db, "../x").IsSuccess);
    }
}
