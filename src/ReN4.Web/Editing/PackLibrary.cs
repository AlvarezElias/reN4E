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
        var listing = ReloadListAsync();
        var searching = search.RefreshAsync();
        // The chosen pack may be gone.
        if (await listing && search.PackId is { } id && Packs.All(p => p.Id != id)) await search.SetPackAsync(null);
        await searching;
    }

    /// <summary>
    /// Reads only the list, for a pack that grew while the user chose an image: the results on screen stay as they are.
    /// True when this answer was the latest and could be read.
    /// </summary>
    public async Task<bool> ReloadListAsync()
    {
        var request = ++_request;
        var result = await api.GetIconPacksAsync();
        if (request != _request) return false;
        Error = result.IsOk ? null : result.Message ?? "No se pudo leer la lista de packs.";
        if (result.IsOk) Packs = result.Value!.Packs;
        Changed?.Invoke();
        return result.IsOk;
    }
}
