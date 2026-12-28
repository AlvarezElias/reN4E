namespace ReN4.Web.Api;

// Icons from a public catalogue (Iconify), searched and drawn by the host: the editor never talks to the internet.
public sealed partial class ApiClient
{
    public const int OnlineSearchLimit = 120;
    public const string OnlineDefaultColor = "#ffffff";

    /// <summary>Address of the thumbnail the host draws. <paramref name="color"/> is <c>#RRGGBB</c>.</summary>
    /// <param name="still">Of an animated icon, one frame with its drawing instead of the animation.</param>
    public static string OnlinePreviewUrl(string prefix, string name, string color, int size = 64, bool animated = false, bool still = false) =>
        $"/api/icons/online/preview/{Uri.EscapeDataString(prefix)}/{Uri.EscapeDataString(name)}.{(animated ? "webp" : "png")}?size={size}&color={Uri.EscapeDataString(color)}{(animated && still ? "&still=true" : "")}";

    /// <summary>The name the picked icon gets in the profile's assets, for example <c>arrow-left-ffffff.png</c>.</summary>
    public static string OnlineIconFileName(string name, string color, bool animated = false) =>
        $"{name}-{color.TrimStart('#').ToLowerInvariant()}.{(animated ? "webp" : "png")}";

    public Task<ApiResult<OnlineSettings>> GetOnlineIconSettingsAsync(CancellationToken ct = default) =>
        GetAsync("/api/icons/online/settings", WebJsonContext.Default.OnlineSettings, ct);

    public Task<ApiResult<OnlineSettings>> SetOnlineIconsEnabledAsync(bool enabled, CancellationToken ct = default) =>
        SendAsync(
            "/api/icons/online/settings",
            HttpMethod.Put,
            JsonContent(new OnlineSettings(enabled), WebJsonContext.Default.OnlineSettings),
            WebJsonContext.Default.OnlineSettings,
            ct);

    public Task<ApiResult<OnlineCollectionList>> GetOnlineCollectionsAsync(CancellationToken ct = default) =>
        GetAsync("/api/icons/online/collections", WebJsonContext.Default.OnlineCollectionList, ct);

    public Task<ApiResult<OnlineSearchResult>> SearchOnlineIconsAsync(string query, string? prefix, int limit = OnlineSearchLimit, CancellationToken ct = default) =>
        GetAsync(
            $"/api/icons/online/search?q={Uri.EscapeDataString(query)}&limit={limit}" + (string.IsNullOrEmpty(prefix) ? "" : $"&prefix={Uri.EscapeDataString(prefix)}"),
            WebJsonContext.Default.OnlineSearchResult,
            ct);

    /// <summary>Searches only in <paramref name="prefixes"/>. The host leaves out the ones it does not offer.</summary>
    public Task<ApiResult<OnlineSearchResult>> SearchOnlineIconsInAsync(string query, IReadOnlyList<string> prefixes, int limit = OnlineSearchLimit, CancellationToken ct = default) =>
        GetAsync(
            $"/api/icons/online/search?q={Uri.EscapeDataString(query)}&limit={limit}&prefixes={string.Join(',', prefixes.Select(Uri.EscapeDataString))}",
            WebJsonContext.Default.OnlineSearchResult,
            ct);

    /// <summary>Draws the icon in the chosen colour and stores it in the local pack <c>iconify-&lt;prefix&gt;</c>.</summary>
    public Task<ApiResult<OnlineSaved>> SaveOnlineIconAsync(string prefix, string name, string color, CancellationToken ct = default) =>
        SendAsync(
            "/api/icons/online/save",
            HttpMethod.Post,
            JsonContent(new OnlineSaveRequest(prefix, name, color), WebJsonContext.Default.OnlineSaveRequest),
            WebJsonContext.Default.OnlineSaved,
            ct);
}
