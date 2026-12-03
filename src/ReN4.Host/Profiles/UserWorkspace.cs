using ReN4.Core.Storage;
using ReN4.Storage;

namespace ReN4.Host.Profiles;

/// <summary>Everything tied to the user the host currently serves.</summary>
public sealed record Workspace(UserContext User, DiskProfileFileStore Files, ProfileStore Store)
{
    public string UserId => User.UserId;
}

/// <summary>Holds the current <see cref="Workspace"/>; switching the user swaps it as a whole.</summary>
public sealed class UserWorkspace
{
    private readonly Ren4Database _db;
    private volatile Workspace _current;

    private UserWorkspace(Ren4Database db, Workspace current)
    {
        _db = db;
        _current = current;
    }

    public Workspace Current => _current;

    public static StorageResult<UserWorkspace> Create(Ren4Database db, string? userId)
    {
        var context = UserContext.Resolve(db, userId);
        return context.IsSuccess
            ? StorageResult<UserWorkspace>.Ok(new UserWorkspace(db, Build(context.Value!)))
            : StorageResult<UserWorkspace>.Fail(context.Error!);
    }

    public StorageResult<Workspace> Switch(string userId)
    {
        var context = UserContext.Resolve(_db, userId);
        if (!context.IsSuccess)
        {
            return StorageResult<Workspace>.Fail(context.Error!);
        }

        var workspace = Build(context.Value!);
        _current = workspace;
        return StorageResult<Workspace>.Ok(workspace);
    }

    private static Workspace Build(UserContext context)
    {
        var files = new DiskProfileFileStore(context.ProfilesDirectory);
        return new Workspace(context, files, new ProfileStore(files));
    }
}
