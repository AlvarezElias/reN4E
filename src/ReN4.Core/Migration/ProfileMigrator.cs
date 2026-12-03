using System.Text.Json.Nodes;
using ReN4.Core.Model;

namespace ReN4.Core.Migration;

/// <summary>Upgrades a profile from <see cref="FromVersion"/> to the next version, in memory.</summary>
public interface IProfileMigration
{
    int FromVersion { get; }
    void Migrate(JsonObject profile);
}

public enum MigrationStatus
{
    UpToDate,
    Migrated,
    TooNew,
    Invalid,
    MissingStep,
}

public sealed record MigrationResult(MigrationStatus Status, int FromVersion, string? Message = null)
{
    public bool IsSuccess => Status is MigrationStatus.UpToDate or MigrationStatus.Migrated;
}

/// <summary>
/// Chains migrations by <c>schemaVersion</c> on a JSON tree. Never touches the file: the caller
/// decides whether to save. A newer version is rejected, not downgraded.
/// </summary>
public sealed class ProfileMigrator
{
    private readonly Dictionary<int, IProfileMigration> _steps;
    private readonly int _currentVersion;

    public ProfileMigrator(IEnumerable<IProfileMigration>? migrations = null, int currentVersion = ProfileSchema.CurrentVersion)
    {
        _currentVersion = currentVersion;
        _steps = (migrations ?? []).ToDictionary(m => m.FromVersion);
    }

    public MigrationResult Migrate(JsonObject root)
    {
        if (root["schemaVersion"] is not JsonValue value || !value.TryGetValue<int>(out var version) || version < 1)
        {
            return new(MigrationStatus.Invalid, 0, "Falta `schemaVersion` o no es un entero positivo.");
        }

        if (version > _currentVersion)
        {
            return new(MigrationStatus.TooNew, version,
                $"El perfil usa la versión {version} del formato y esta versión de reN4 solo entiende hasta la {_currentVersion}. Actualiza reN4; el archivo no se modificó.");
        }

        var start = version;
        while (version < _currentVersion)
        {
            if (!_steps.TryGetValue(version, out var step))
            {
                return new(MigrationStatus.MissingStep, start, $"No hay migración desde la versión {version} del formato.");
            }

            step.Migrate(root);
            version++;
            root["schemaVersion"] = version;
        }

        return new(start == version ? MigrationStatus.UpToDate : MigrationStatus.Migrated, start);
    }
}
