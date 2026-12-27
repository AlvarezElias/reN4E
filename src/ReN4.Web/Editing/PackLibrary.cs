using ReN4.Web.Api;

namespace ReN4.Web.Editing;

/// <summary>The installed packs, as the picker lists them.</summary>
public sealed class PackLibrary(ApiClient api, PackSearch search)
{
    private int _request;

    public IReadOnlyList<IconPackInfo> Packs { get; private set; } = [];

    /// <summary>Why the list could not be read. The packs read before stay.</summary>
    public string? Error { get; private set; }

    public event Action? Changed;

    /// <summary>Reads the list again, and with it the images: when the picker opens and after importing a pack.</summary>
    public async Task ReloadAsync()
    {
        var listing = ListAsync(report: true);
        var searching = search.RefreshAsync();
        // The chosen pack may be gone.
        if (await listing && search.PackId is { } id && Packs.All(p => p.Id != id)) await search.SetPackAsync(null);
        await searching;
    }

    /// <summary>
    /// Reads only the list, for a pack that grew while the user chose an image: the results on screen stay as they are,
    /// and a failure says nothing, since a notice above them would push them down.
    /// </summary>
    public Task ReloadListAsync() => ListAsync(report: false);

    // True when this answer was the latest and could be read.
    private async Task<bool> ListAsync(bool report)
    {
        var request = ++_request;
        var result = await api.GetIconPacksAsync();
        if (request != _request) return false;
        if (report) Error = result.IsOk ? null : result.Message ?? "No se pudo leer la lista de packs.";
        if (result.IsOk) Packs = result.Value!.Packs;
        Changed?.Invoke();
        return result.IsOk;
    }
}
