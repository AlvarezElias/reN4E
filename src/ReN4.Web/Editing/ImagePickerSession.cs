using ReN4.Web.Api;

namespace ReN4.Web.Editing;

/// <summary>What the image picker remembers while the editor is open: it outlives the panel, so changing key keeps it.</summary>
public sealed class ImagePickerSession
{
    public ImagePickerSession(ProfileSession session, ApiClient api)
    {
        Packs = new PackSearch(api);
        Library = new PackLibrary(api, Packs);
        Choice = new ImageChoice(session);
        Animations = new AssetAnimations(api);
    }

    public PackSearch Packs { get; }

    public PackLibrary Library { get; }

    public ImageChoice Choice { get; }

    public AssetAnimations Animations { get; }

    /// <summary>See <see cref="ProfileImages.Find"/>.</summary>
    public List<string> ProfileOrder { get; } = [];

    /// <summary>«Buscar en internet» is unfolded.</summary>
    public bool Internet { get; set; }

    public void Cancel()
    {
        Packs.Cancel();
        Choice.Cancel();
    }
}
