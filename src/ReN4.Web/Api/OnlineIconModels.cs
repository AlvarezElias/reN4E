using System.Text.Json.Serialization;

namespace ReN4.Web.Api;

public sealed record OnlineAuthor(string? Name, string? Url);

public sealed record OnlineLicense(string? Title, string? Spdx, string? Url);

public sealed record OnlineCollection(string Prefix, string Name, OnlineAuthor Author, OnlineLicense License, int Total);

public sealed record OnlineCollectionList(IReadOnlyList<OnlineCollection> Collections);

public sealed record OnlineIconRef(string Prefix, string Name, bool Animated = false);

public sealed record OnlineSearchResult(IReadOnlyList<OnlineIconRef> Icons);

public sealed record OnlineSaveRequest(string Prefix, string Name, string Color);

/// <param name="Path">Relative to the pack folder; <see cref="ApiClient.IconFileUrl"/> turns it into an address.</param>
public sealed record OnlineSaved(string PackId, string Path);

public sealed record OnlineSettings(bool Enabled);

// More entries for the JSON context; kept here so they do not collide with other changes to ApiModels.cs.
[JsonSerializable(typeof(OnlineCollectionList))]
[JsonSerializable(typeof(OnlineSearchResult))]
[JsonSerializable(typeof(OnlineSaveRequest))]
[JsonSerializable(typeof(OnlineSaved))]
[JsonSerializable(typeof(OnlineSettings))]
public sealed partial class WebJsonContext;
