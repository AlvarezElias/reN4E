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

    /// <summary>Reads the list again, and with it the images: after importing a pack or saving an icon into one.</summary>
    public async Task ReloadAsync()
    {
        var request = ++_request;
        var listing = api.GetIconPacksAsync();
        var searching = search.RefreshAsync();
        var result = await listing;
        if (request == _request)
        {
            Error = result.IsOk ? null : result.Message ?? "No se pudo leer la lista de packs.";
            if (result.IsOk) Packs = result.Value!.Packs;
            Changed?.Invoke();
            // The chosen pack may be gone.
            if (result.IsOk && search.PackId is { } id && Packs.All(p => p.Id != id)) await search.SetPackAsync(null);
        }

        await searching;
    }
}
