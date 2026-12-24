using ReN4.Core.Json;
using ReN4.Core.Model;
using ReN4.Core.Runtime;
using ReN4.Web.Api;
using ReN4.Web.Editing;

namespace ReN4.Web.Services;

/// <summary>A key or zone of the first page, with the address of its image.</summary>
public sealed record ThumbnailScreen(ControlKind Kind, KeyPreview Preview, string? IconUrl);

/// <summary>
/// The first page of each profile for the profile list. It is drawn from the profile itself, like the replica, so there
/// is no picture to store or to go stale: only profiles whose revision changed are read again.
/// </summary>
public sealed class ProfileThumbnails(ApiClient api)
{
    private sealed record Entry(string? Revision, IReadOnlyList<ThumbnailScreen> Screens);

    private readonly Dictionary<string, Entry> _entries = [];
    private readonly HashSet<string> _loading = [];

    /// <summary>Null while it loads. Empty when the profile cannot be drawn.</summary>
    public IReadOnlyList<ThumbnailScreen>? For(ProfileSummary profile) => _entries.GetValueOrDefault(profile.Id)?.Screens;

    /// <summary>Reads what is missing or changed. Returns whether there is something new to draw.</summary>
    public async Task<bool> LoadAsync(IReadOnlyList<ProfileSummary> profiles, CancellationToken ct = default)
    {
        var pending = profiles
            .Where(p => !(_entries.TryGetValue(p.Id, out var known) && known.Revision == p.Revision) && _loading.Add(p.Id))
            .ToList();
        if (pending.Count == 0) return false;
        try
        {
            await Task.WhenAll(pending.Select(async p =>
            {
                var result = await api.GetProfileAsync(p.Id, ct);
                // After a failed request the old drawing, if any, is better than none.
                if (result.IsOk) _entries[p.Id] = new Entry(p.Revision, Draw(p.Id, result.Value!));
                else _entries.TryAdd(p.Id, new Entry(p.Revision, []));
            }));
        }
        finally
        {
            foreach (var profile in pending) _loading.Remove(profile.Id);
        }

        return true;
    }

    private static IReadOnlyList<ThumbnailScreen> Draw(string id, ProfileDocument document)
    {
        Profile? profile = null;
        try
        {
            if (document.Profile is { } json) profile = ProfileJson.Deserialize(json.GetRawText());
        }
        catch (System.Text.Json.JsonException)
        {
            // A file with errors: the list already says so.
        }

        return profile is { Pages.Count: > 0 } ? Draw(id, profile) : [];
    }

    public static IReadOnlyList<ThumbnailScreen> Draw(string id, Profile profile) =>
    [
        .. DeckItems.For(new EditorState(profile, null), _ => false)
            .Where(item => item.Screen is not null)
            .Select(item => new ThumbnailScreen(
                item.Control.Kind,
                item.Screen!,
                DeckItems.SafeIcon(profile, item.Screen) is { } file ? ApiClient.AssetUrl(id, file) : null)),
    ];
}
