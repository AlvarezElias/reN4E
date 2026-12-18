using System.Text.Json.Serialization;

namespace ReN4.Host.Api;

public sealed record OnlineAuthor(string? Name, string? Url);

public sealed record OnlineLicense(string? Title, string? Spdx, string? Url);

public sealed record OnlineCollectionItem(string Prefix, string Name, OnlineAuthor Author, OnlineLicense License, int Total);

public sealed record OnlineCollectionsResponse(IReadOnlyList<OnlineCollectionItem> Collections);

public sealed record OnlineIconItem(string Prefix, string Name, bool Animated = false);

public sealed record OnlineSearchResponse(IReadOnlyList<OnlineIconItem> Icons);

/// <param name="Color"><c>#RRGGBB</c> (or <c>RGB</c>, with or without <c>#</c>); white when missing.</param>
public sealed record OnlineSaveRequest(string? Prefix, string? Name, string? Color);

/// <param name="Path">Relative to the pack folder, ready for <c>/api/iconpacks/{packId}/files/{path}</c>.</param>
public sealed record OnlineSaveResponse(string PackId, string Path);

public sealed record OnlineSettings(bool Enabled);

// More entries for the host's JSON context; kept in this file so it does not collide with other changes to Dtos.cs.
[JsonSerializable(typeof(OnlineCollectionsResponse))]
[JsonSerializable(typeof(OnlineSearchResponse))]
[JsonSerializable(typeof(OnlineSaveRequest))]
[JsonSerializable(typeof(OnlineSaveResponse))]
[JsonSerializable(typeof(OnlineSettings))]
public sealed partial class HostJsonContext;
