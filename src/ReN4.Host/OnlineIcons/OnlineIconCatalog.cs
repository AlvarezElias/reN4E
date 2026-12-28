using ReN4.Rendering;

namespace ReN4.Host.OnlineIcons;

/// <summary>An icon ready to draw: its body and size, from an accepted collection.</summary>
public sealed record OnlineIcon(RemoteCollection Collection, string Name, RemoteIcon Icon);

/// <summary>One icon found by a search.</summary>
public sealed record OnlineHit(RemoteCollection Collection, string Name, bool Animated);

/// <summary>
/// What the editor may offer: collections with an accepted licence and no palette of their own, and icons that
/// <see cref="SvgIconRasterizer"/> can draw. Collections are cached for 24 hours and icons for a while, in memory only.
/// </summary>
public sealed class OnlineIconCatalog(
    OnlineIconClient client, TimeProvider clock, TimeSpan? searchTimeout = null, int cacheSize = OnlineIconCatalog.DefaultCacheSize)
{
    public static readonly TimeSpan DefaultSearchTimeout = TimeSpan.FromSeconds(20);
    public static readonly TimeSpan CollectionsLifetime = TimeSpan.FromHours(24);
    private const int IconBatch = 40;
    public const int DefaultCacheSize = 4_000;
    private static readonly TimeSpan IconLifetime = TimeSpan.FromHours(1);

    private static readonly HashSet<string> AllowedLicenses = new(StringComparer.OrdinalIgnoreCase)
    {
        "MIT", "Apache-2.0", "ISC", "BSD-2-Clause", "BSD-3-Clause", "CC0-1.0", "CC-BY-3.0", "CC-BY-4.0", "OFL-1.1", "Unlicense",
    };

    private readonly SemaphoreSlim _collectionsGate = new(1, 1);
    private IReadOnlyList<RemoteCollection> _collections = [];
    private DateTimeOffset _collectionsAt = DateTimeOffset.MinValue;
    private readonly Dictionary<string, (DateTimeOffset At, RemoteIcon Icon)> _icons = new(StringComparer.Ordinal);

    public static bool IsAllowed(RemoteCollection collection) =>
        collection.Palette == false && collection.LicenseSpdx is { } spdx && AllowedLicenses.Contains(spdx);

    public async Task<OnlineResult<IReadOnlyList<RemoteCollection>>> GetCollectionsAsync(CancellationToken ct)
    {
        await _collectionsGate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var now = clock.GetUtcNow();
            if (_collections.Count > 0 && now - _collectionsAt < CollectionsLifetime)
            {
                return OnlineResult<IReadOnlyList<RemoteCollection>>.Ok(_collections);
            }

            var fetched = await client.GetCollectionsAsync(ct).ConfigureAwait(false);
            if (fetched.Value is not { } all)
            {
                // An old list is better than none when the service is down.
                return _collections.Count > 0 ? OnlineResult<IReadOnlyList<RemoteCollection>>.Ok(_collections) : fetched;
            }

            _collections = all.Where(IsAllowed).OrderBy(c => c.Name, StringComparer.OrdinalIgnoreCase).ToList();
            _collectionsAt = now;
            return OnlineResult<IReadOnlyList<RemoteCollection>>.Ok(_collections);
        }
        finally
        {
            _collectionsGate.Release();
        }
    }

    /// <summary>Up to <paramref name="limit"/> icons the editor can draw. Collections with another licence never show up.</summary>
    /// <param name="prefix">One collection, which must be offered.</param>
    /// <param name="prefixes">Several collections; the ones not offered are left out without an error.</param>
    public async Task<OnlineResult<IReadOnlyList<OnlineHit>>> SearchAsync(
        string query, string? prefix, int limit, CancellationToken ct, IReadOnlyList<string>? prefixes = null)
    {
        // The whole search has a limit of its own on top of the one of each request.
        using var total = CancellationTokenSource.CreateLinkedTokenSource(ct);
        total.CancelAfter(searchTimeout ?? DefaultSearchTimeout);
        try
        {
            return await SearchCoreAsync(query, prefix, prefixes, limit, total.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return OnlineResult<IReadOnlyList<OnlineHit>>.Fail(OnlineFailure.Network, "La búsqueda en Iconify tardó demasiado. Inténtalo de nuevo.");
        }
    }

    private async Task<OnlineResult<IReadOnlyList<OnlineHit>>> SearchCoreAsync(
        string query, string? prefix, IReadOnlyList<string>? prefixes, int limit, CancellationToken ct)
    {
        var collections = await GetCollectionsAsync(ct).ConfigureAwait(false);
        if (collections.Value is not { } known)
        {
            return OnlineResult<IReadOnlyList<OnlineHit>>.Fail(collections.Failure, collections.Error!);
        }

        var byPrefix = known.ToDictionary(c => c.Prefix, StringComparer.Ordinal);
        if (prefix is not null && !byPrefix.ContainsKey(prefix))
        {
            return OnlineResult<IReadOnlyList<OnlineHit>>.Fail(OnlineFailure.NotFound, "Esa colección no está entre las disponibles.");
        }

        var wanted = prefixes?.Distinct(StringComparer.Ordinal).Where(byPrefix.ContainsKey).ToList();
        if (wanted is { Count: 0 })
        {
            return OnlineResult<IReadOnlyList<OnlineHit>>.Ok([]);
        }

        // Without a collection the service searches everything and most hits are filtered out here, so ask for more. With
        // a list all of them are accepted; a few more make up for the icons that cannot be drawn.
        var scope = prefix ?? (wanted is null ? null : string.Join(',', wanted));
        var asked = prefix is not null ? limit : wanted is not null ? limit + 20 : Math.Min(limit * 3 + 20, 999);
        var hits = await client.SearchAsync(query, scope, asked, ct).ConfigureAwait(false);
        if (hits.Value is not { } found)
        {
            return OnlineResult<IReadOnlyList<OnlineHit>>.Fail(hits.Failure, hits.Error!);
        }

        var candidates = found.Where(h => byPrefix.ContainsKey(h.Prefix) && (wanted is null || wanted.Contains(h.Prefix)))
            .Take(limit + 20).ToList();
        var loaded = new Dictionary<string, IReadOnlyDictionary<string, RemoteIcon>>(StringComparer.Ordinal);
        OnlineResult<IReadOnlyDictionary<string, RemoteIcon>> firstFailure = default;
        var groups = candidates.GroupBy(c => c.Prefix).ToList();
        // A general search spans many collections. Bound simultaneous requests and preserve hit order.
        foreach (var chunk in groups.Chunk(4))
        {
            var answers = await Task.WhenAll(chunk.Select(async group =>
                (group.Key, Icons: await EnsureAsync(group.Key, [.. group.Select(c => c.Name)], ct).ConfigureAwait(false)))).ConfigureAwait(false);

            foreach (var (key, icons) in answers)
            {
                if (icons.Value is { } drawn) loaded[key] = drawn;
                else if (firstFailure.Error is null) firstFailure = icons;
            }
        }

        if (groups.Count > 0 && loaded.Count == 0)
        {
            return OnlineResult<IReadOnlyList<OnlineHit>>.Fail(firstFailure.Failure, firstFailure.Error!);
        }

        var result = new List<OnlineHit>();
        foreach (var hit in candidates)
        {
            if (result.Count >= limit)
            {
                break;
            }

            // Whether an icon can be drawn was decided once, when it was fetched.
            if (loaded.TryGetValue(hit.Prefix, out var icons) && icons.TryGetValue(hit.Name, out var icon) && !icon.Unsupported)
            {
                result.Add(new OnlineHit(byPrefix[hit.Prefix], hit.Name, SvgIconRasterizer.IsAnimated(icon.Body)));
            }
        }

        return OnlineResult<IReadOnlyList<OnlineHit>>.Ok(result);
    }

    public async Task<OnlineResult<OnlineIcon>> GetIconAsync(string prefix, string name, CancellationToken ct)
    {
        if (!OnlineIconClient.IsValidName(prefix) || !OnlineIconClient.IsValidName(name))
        {
            return OnlineResult<OnlineIcon>.Fail(OnlineFailure.Invalid, "El nombre del icono no es válido.");
        }

        var collections = await GetCollectionsAsync(ct).ConfigureAwait(false);
        if (collections.Value is not { } known)
        {
            return OnlineResult<OnlineIcon>.Fail(collections.Failure, collections.Error!);
        }

        if (known.FirstOrDefault(c => c.Prefix == prefix) is not { } collection)
        {
            return OnlineResult<OnlineIcon>.Fail(OnlineFailure.NotFound, "Esa colección no está entre las disponibles (licencia no permitida o con colores propios).");
        }

        var loaded = await EnsureAsync(prefix, [name], ct).ConfigureAwait(false);
        if (loaded.Value is not { } icons)
        {
            return OnlineResult<OnlineIcon>.Fail(loaded.Failure, loaded.Error!);
        }

        if (!icons.TryGetValue(name, out var icon))
        {
            return OnlineResult<OnlineIcon>.Fail(OnlineFailure.NotFound, "No existe ese icono en la colección.");
        }

        return icon.Unsupported
            ? OnlineResult<OnlineIcon>.Fail(OnlineFailure.Unsupported, SvgIconRasterizer.NotSupported)
            : OnlineResult<OnlineIcon>.Ok(new OnlineIcon(collection, name, icon));
    }

    private RemoteIcon? Cached(string prefix, string name)
    {
        lock (_icons)
        {
            return _icons.TryGetValue(prefix + ":" + name, out var entry) && clock.GetUtcNow() - entry.At < IconLifetime ? entry.Icon : null;
        }
    }

    /// <summary>
    /// The icons asked for, from memory or from the service; the ones that do not exist are missing. Callers use what is
    /// returned here, never the cache afterwards: it is shared, and another search may drop anything from it at any time.
    /// </summary>
    private async Task<OnlineResult<IReadOnlyDictionary<string, RemoteIcon>>> EnsureAsync(
        string prefix, IReadOnlyList<string> names, CancellationToken ct)
    {
        var answer = new Dictionary<string, RemoteIcon>(StringComparer.Ordinal);
        List<string> missing = [];
        foreach (var name in names)
        {
            if (Cached(prefix, name) is { } known) answer[name] = known;
            else missing.Add(name);
        }

        foreach (var batch in missing.Chunk(IconBatch))
        {
            var fetched = await client.GetIconsAsync(prefix, batch, ct).ConfigureAwait(false);
            if (fetched.Value is not { } icons)
            {
                return OnlineResult<IReadOnlyDictionary<string, RemoteIcon>>.Fail(fetched.Failure, fetched.Error!);
            }

            // Analysed once, here. An icon that cannot be drawn is remembered without its body, so it is neither analysed
            // again nor kept in memory.
            var checkedIcons = icons.Select(i => (i.Key, Icon: i.Value.Unsupported || !SvgIconRasterizer.IsSupported(i.Value.Body, i.Value.Width, i.Value.Height)
                ? i.Value with { Body = "", Unsupported = true }
                : i.Value)).ToList();
            Remember(prefix, checkedIcons);
            foreach (var (name, icon) in checkedIcons)
            {
                answer[name] = icon;
            }
        }

        return OnlineResult<IReadOnlyDictionary<string, RemoteIcon>>.Ok(answer);
    }

    private void Remember(string prefix, IReadOnlyList<(string Name, RemoteIcon Icon)> icons)
    {
        lock (_icons)
        {
            var excess = _icons.Count + icons.Count - cacheSize;
            if (excess > 0)
            {
                // The oldest leave, a tenth more than needed so they are not sorted again for every batch.
                foreach (var key in _icons.OrderBy(e => e.Value.At).Take(excess + cacheSize / 10).Select(e => e.Key).ToList())
                {
                    _icons.Remove(key);
                }
            }

            foreach (var (name, icon) in icons)
            {
                _icons[prefix + ":" + name] = (clock.GetUtcNow(), icon);
            }
        }
    }
}
