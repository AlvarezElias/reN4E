using System.Text.Json.Serialization;

namespace ReN4.Web.Api;

/// <param name="IconUrl">Address of the pack's own icon, when it has one.</param>
public sealed record IconPackInfo(
    string Id, string Name, string? Author, string? Version, string? Url, string? Description, int IconCount, string? IconUrl, bool HasLicense);

public sealed record IconPackProblem(string Id, string Message);

public sealed record IconPackList(IReadOnlyList<IconPackInfo> Packs, IReadOnlyList<IconPackProblem> Problems);

/// <param name="Path">Relative to the pack folder; <see cref="ApiClient.IconFileUrl"/> turns it into an address.</param>
public sealed record IconEntry(string Path, string Name, IReadOnlyList<string> Tags);

public sealed record GifEntry(string PackId, string PackName, string Path, string Name);

public sealed record GifPage(int Total, IReadOnlyList<GifEntry> Items);

public sealed record IconPage(int Total, int Offset, IReadOnlyList<IconEntry> Icons);

public sealed record ImportedIconPack(string Id, string Name, int Icons);

public sealed record OmittedIcon(string? Pack, string? Item, string Reason);

public sealed record IconPackImportReport(bool Success, IReadOnlyList<ImportedIconPack> Imported, IReadOnlyList<OmittedIcon> Omitted, string Summary);

public sealed record IconPackImportRequest(string Path);

// More entries for the JSON context; kept here so they do not collide with other changes to ApiModels.cs.
[JsonSerializable(typeof(IconPackList))]
[JsonSerializable(typeof(GifPage))]
[JsonSerializable(typeof(IconPage))]
[JsonSerializable(typeof(IconPackImportReport))]
[JsonSerializable(typeof(IconPackImportRequest))]
public sealed partial class WebJsonContext;
