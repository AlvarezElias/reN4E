using ReN4.Core.Model;

namespace ReN4.Interchange;

/// <summary>A profile with its asset files, held in memory until everything is validated.</summary>
public sealed class ProfileBundle
{
    public required Profile Profile { get; init; }

    /// <summary>Files by path relative to the profile folder (for example <c>assets/icon.png</c>).</summary>
    public required IReadOnlyDictionary<string, byte[]> Assets { get; init; }
}
