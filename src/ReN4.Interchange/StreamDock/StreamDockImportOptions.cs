namespace ReN4.Interchange.StreamDock;

/// <summary>Called with the ids of the existing profiles about to be replaced; returns an error text, or null when the backup is safe.</summary>
public delegate Task<string?> BeforeReplace(IReadOnlyList<string> profileIds, CancellationToken cancellationToken);

public sealed record StreamDockImportOptions
{
    public const string DefaultAppResourcesPath = "/Applications/StreamDock.app/Contents/Resources";

    /// <summary>
    /// Profiles made for other devices with more keys than the N4E are relocated in reading order onto pages
    /// of 10 keys. When false, keys outside the panel are reported as unsupported. Profiles of the N4 family
    /// are never relocated: their 5x3 grid (knobs plus two rows of keys) is exact.
    /// </summary>
    public bool Reflow { get; init; } = true;

    /// <summary>
    /// Source ids (the <c>.sdProfile</c> folder names, without the extension) to import. Null imports only the
    /// profiles of the N4 family, unless <see cref="IncludeOtherDevices"/> is set.
    /// </summary>
    public IReadOnlyCollection<string>? SourceIds { get; init; }

    /// <summary>Import the profiles of every device type, not only the N4 family. Ignored when <see cref="SourceIds"/> is set.</summary>
    public bool IncludeOtherDevices { get; init; }

    /// <summary>
    /// When a profile with the id an import would use already exists, replace it instead of picking <c>id-2</c>.
    /// Pair it with <see cref="BeforeReplace"/> so the old profiles are saved first.
    /// </summary>
    public bool Replace { get; init; }

    public BeforeReplace? BeforeReplace { get; init; }

    /// <summary><c>StreamDock.app/Contents/Resources</c>: holds the factory plugins (<c>plugins/*.sdPlugin</c>). Null skips it.</summary>
    public string? AppResourcesPath { get; init; } = DefaultAppResourcesPath;

    /// <summary>
    /// StreamDock's data folder (the one that contains <c>profiles</c>, <c>plugins</c>, <c>config</c> and <c>images</c>).
    /// Defaults to the parent of the <c>profiles</c> folder being imported.
    /// </summary>
    public string? DataPath { get; init; }

    /// <summary>Whether a macOS app bundle exists. Replaceable so tests do not depend on the machine they run on.</summary>
    public Func<string, bool> AppExists { get; init; } = static path => Directory.Exists(path);
}
