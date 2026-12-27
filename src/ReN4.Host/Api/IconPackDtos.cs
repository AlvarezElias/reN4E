using System.Text.Json.Serialization;

namespace ReN4.Host.Api;

public sealed record IconPackImportRequest(string? Path);

/// <param name="IconUrl">Address of the pack's own icon, or null when it has none.</param>
public sealed record IconPackItem(
    string Id, string Name, string? Author, string? Version, string? Url, string? Description, int IconCount, string? IconUrl, bool HasLicense);

public sealed record IconPackProblemItem(string Id, string Message);

public sealed record IconPackListResponse(IReadOnlyList<IconPackItem> Packs, IReadOnlyList<IconPackProblemItem> Problems);

/// <param name="Path">Relative to the pack folder (for example <c>icons/cat.png</c>); it goes after <c>/files/</c>.</param>
public sealed record IconItem(string Path, string Name, IReadOnlyList<string> Tags);

public sealed record IconPageResponse(int Total, int Offset, IReadOnlyList<IconItem> Icons);

public sealed record ImportedIconPackItem(string Id, string Name, int Icons);

/// <param name="Pack">The folder the item belongs to; null when it is about the whole import.</param>
public sealed record OmittedIconItem(string? Pack, string? Item, string Reason);

public sealed record IconPackImportResponse(
    bool Success, IReadOnlyList<ImportedIconPackItem> Imported, IReadOnlyList<OmittedIconItem> Omitted, string Summary);

// More entries for the host's JSON context; kept in this file so it does not collide with other changes to Dtos.cs.
[JsonSerializable(typeof(IconPackImportRequest))]
[JsonSerializable(typeof(IconPackListResponse))]
[JsonSerializable(typeof(ReN4.Host.IconPacks.IconSearchPage))]
[JsonSerializable(typeof(IconPageResponse))]
[JsonSerializable(typeof(IconPackImportResponse))]
public sealed partial class HostJsonContext;
