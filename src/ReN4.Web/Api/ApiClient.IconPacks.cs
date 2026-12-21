using System.Net.Http.Json;

namespace ReN4.Web.Api;

// Icon packs: installed per user on the host, browsed and copied into a profile by the editor.
public sealed partial class ApiClient
{
    /// <summary>Where StreamDock keeps its packs; offered as the starting point of an import.</summary>
    public const string StreamDockIconsFolder = "~/Library/Application Support/HotSpot/StreamDock/icons";

    public const int IconPageSize = 200;

    public static string IconFileUrl(string packId, string path) =>
        $"/api/iconpacks/{Uri.EscapeDataString(packId)}/files/{string.Join('/', path.Split('/').Select(Uri.EscapeDataString))}";

    public static string IconPackLicenseUrl(string packId) => $"/api/iconpacks/{Uri.EscapeDataString(packId)}/license";

    public Task<ApiResult<IconPackList>> GetIconPacksAsync(CancellationToken ct = default) =>
        GetAsync("/api/iconpacks", WebJsonContext.Default.IconPackList, ct);

    public Task<ApiResult<GifPage>> SearchGifsAsync(string query, int offset, CancellationToken ct) =>
        GetAsync($"/api/iconpacks/gifs?q={Uri.EscapeDataString(query)}&offset={offset}", WebJsonContext.Default.GifPage, ct);

    public Task<ApiResult<IconPage>> GetIconsAsync(string packId, string? query, int offset, int limit = IconPageSize, CancellationToken ct = default) =>
        GetAsync(
            $"/api/iconpacks/{Uri.EscapeDataString(packId)}/icons?q={Uri.EscapeDataString(query ?? "")}&offset={offset}&limit={limit}",
            WebJsonContext.Default.IconPage,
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
