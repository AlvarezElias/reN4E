using System.Text.Json.Serialization;

namespace ReN4.Web.Api;

public sealed record GiphyKey([property: JsonIgnore(Condition = JsonIgnoreCondition.Never)] string? Key);
/// <param name="Preview">A small animation, loaded by the browser from GIPHY.</param>
/// <param name="Still">The same image without moving.</param>
public sealed record GiphyItem(string Id, string Preview, string Still, string Credit, string Title);
public sealed record GiphyResults(List<GiphyItem> Items);
[JsonSerializable(typeof(GiphyKey))]
[JsonSerializable(typeof(GiphyResults))]
public sealed partial class WebJsonContext;

public sealed partial class ApiClient
{
    public Task<ApiResult<OnlineSettings>> GiphySettingsAsync(CancellationToken ct) =>
        GetAsync("/api/giphy/settings", WebJsonContext.Default.OnlineSettings, ct);

    public Task<ApiResult<OnlineSettings>> ConfigureGiphyAsync(string? key, CancellationToken ct) =>
        SendAsync("/api/giphy/settings", HttpMethod.Put, JsonContent(new GiphyKey(key), WebJsonContext.Default.GiphyKey),
            WebJsonContext.Default.OnlineSettings, ct);

    public Task<ApiResult<GiphyResults>> SearchGiphyAsync(string query, CancellationToken ct) =>
        GetAsync("/api/giphy/search?q=" + Uri.EscapeDataString(query), WebJsonContext.Default.GiphyResults, ct);

    public async Task<ApiResult<byte[]>> DownloadGiphyAsync(string id, CancellationToken ct)
    {
        var selected = await SelectGiphyAsync(id, ct);
        if (!selected.IsOk) return selected.Fail<byte[]>();
        return await DownloadBytesAsync("/api/giphy/download/" + Uri.EscapeDataString(id), ct);
    }

    public Task<ApiResult<OnlineSettings>> SelectGiphyAsync(string id, CancellationToken ct) =>
        SendAsync("/api/giphy/select/" + Uri.EscapeDataString(id), HttpMethod.Post,
            JsonContent(new OnlineSettings(true), WebJsonContext.Default.OnlineSettings), WebJsonContext.Default.OnlineSettings, ct);
}
