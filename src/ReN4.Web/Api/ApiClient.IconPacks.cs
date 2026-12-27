using System.Net.Http.Json;
using ReN4.Web.Editing;

namespace ReN4.Web.Api;

// Icon packs: installed per user on the host, browsed and copied into a profile by the editor.
public sealed partial class ApiClient
{
    /// <summary>Where StreamDock keeps its packs; offered as the starting point of an import.</summary>
    public const string StreamDockIconsFolder = "~/Library/Application Support/HotSpot/StreamDock/icons";

    public static string IconFileUrl(string packId, string path) =>
        $"/api/iconpacks/{Uri.EscapeDataString(packId)}/files/{string.Join('/', path.Split('/').Select(Uri.EscapeDataString))}";

    public static string IconStillUrl(string packId, string path) => IconFileUrl(packId, path) + "?still=true";

    public static string IconPackLicenseUrl(string packId) => $"/api/iconpacks/{Uri.EscapeDataString(packId)}/license";

    public Task<ApiResult<IconPackList>> GetIconPacksAsync(CancellationToken ct = default) =>
        GetAsync("/api/iconpacks", WebJsonContext.Default.IconPackList, ct);

    /// <param name="alternative">The same search in another language; a result may match either.</param>
    public Task<ApiResult<ImageSearchPage>> SearchImagesAsync(
        string query, string? alternative, ImageFilter filter, string? packId, int offset, int limit, CancellationToken ct = default) =>
        GetAsync(
            $"/api/iconpacks/search?q={Uri.EscapeDataString(query)}"
            + (alternative is null ? "" : $"&alt={Uri.EscapeDataString(alternative)}")
            + (filter == ImageFilter.All ? "" : $"&type={(filter == ImageFilter.Gifs ? "gifs" : "icons")}")
            + (packId is null ? "" : $"&pack={Uri.EscapeDataString(packId)}")
            + $"&offset={offset}&limit={limit}",
            WebJsonContext.Default.ImageSearchPage,
            ct);

    public Task<ApiResult<IconPackImportReport>> ImportIconPacksAsync(string path, CancellationToken ct = default) =>
        SendAsync(
            "/api/iconpacks/import",
            HttpMethod.Post,
            JsonContent(new IconPackImportRequest(path), WebJsonContext.Default.IconPackImportRequest),
            WebJsonContext.Default.IconPackImportReport,
            ct);

    public Task<ApiResult<Empty>> DeleteIconPackAsync(string packId, CancellationToken ct = default) =>
        SendNoContentAsync($"/api/iconpacks/{Uri.EscapeDataString(packId)}", HttpMethod.Delete, null, ct);

    /// <summary>The bytes of one icon of a pack, to hand to the profile's asset upload.</summary>
    public Task<ApiResult<byte[]>> DownloadIconAsync(string packId, string path, CancellationToken ct = default) =>
        DownloadBytesAsync(IconFileUrl(packId, path), ct);

    private async Task<ApiResult<byte[]>> DownloadBytesAsync(string url, CancellationToken ct)
    {
        var (response, failure) = await SendCoreAsync(url, HttpMethod.Get, null, ct, null).ConfigureAwait(false);
        if (response is null) return failure!.Fail<byte[]>();
        using (response)
        {
            return response.IsSuccessStatusCode
                ? ApiResult<byte[]>.Ok(await response.Content.ReadAsByteArrayAsync(ct).ConfigureAwait(false))
                : Notify(await FailureAsync<byte[]>(response, ct).ConfigureAwait(false));
        }
    }
}
