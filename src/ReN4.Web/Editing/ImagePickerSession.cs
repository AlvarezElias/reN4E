using ReN4.Web.Api;

namespace ReN4.Web.Editing;

/// <summary>What the image picker remembers while the editor is open: it outlives the panel, so changing key keeps it.</summary>
public sealed class ImagePickerSession(ProfileSession session, ApiClient api)
{
    public PackSearch Packs { get; } = new(api);

    public ImageChoice Choice { get; } = new(session);

    public AssetAnimations Animations { get; } = new(api);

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
