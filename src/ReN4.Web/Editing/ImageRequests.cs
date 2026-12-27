using ReN4.Web.Api;

namespace ReN4.Web.Editing;

/// <summary>
/// The choices that have to bring the image first. They all go through <see cref="ImageChoice"/>, so there is one «latest»
/// whatever the source.
/// </summary>
public static class ImageRequests
{
    public static string RemoteGifKey(string giphyId) => "remote:" + giphyId;

    /// <summary>A GIF the profile still shows from the internet, copied into it.</summary>
    public static ImageRequest RemoteGif(ApiClient api, string giphyId) => new(RemoteGifKey(giphyId), async ct =>
    {
        var download = await api.DownloadGiphyAsync(giphyId, ct);
        return download.IsOk
            ? PickedImage.Copy($"giphy-{giphyId}.gif", download.Value!)
            : PickedImage.Failed(download.Message ?? "No se pudo descargar el GIF.");
    });

    public static string OnlineIconKey(OnlineIconRef icon, string color) => $"iconify:{icon.Prefix}:{icon.Name}:{color}";

    /// <summary>An icon of the public catalogue: the host copies it into a local pack and the profile takes it from there.</summary>
    public static ImageRequest OnlineIcon(ApiClient api, PackLibrary library, OnlineIconRef icon, string color) =>
        new(OnlineIconKey(icon, color), async ct =>
        {
            // Not dropped halfway: once the pack has the icon, the picker has to list it.
            var saved = await api.SaveOnlineIconAsync(icon.Prefix, icon.Name, color, CancellationToken.None);
            if (!saved.IsOk) return PickedImage.Failed(saved.Message ?? "No se pudo guardar el icono.");
            var listed = library.ReloadAsync();
            ct.ThrowIfCancellationRequested();
            var bytes = await api.DownloadIconAsync(saved.Value!.PackId, saved.Value.Path, ct);
            await listed;
            return bytes.IsOk
                ? PickedImage.Copy(ApiClient.OnlineIconFileName(icon.Name, color, icon.Animated), bytes.Value!)
                : PickedImage.Failed(bytes.Message ?? "No se pudo traer el icono.");
        });
}
