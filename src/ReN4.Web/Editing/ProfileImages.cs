using ReN4.Core.Model;
using ReN4.Core.Validation;
using ReN4.Web.Api;

namespace ReN4.Web.Editing;

/// <param name="Animated">Null while it is not known yet whether a WebP moves.</param>
public sealed record ProfileImage(string File, string Name, bool? Animated);

/// <summary>The images the draft uses, as the picker offers them again.</summary>
public static class ProfileImages
{
    /// <param name="order">
    /// The order already on screen. Images the draft no longer uses leave it and new ones join at the end, so choosing one
    /// does not shuffle the rest.
    /// </param>
    public static IReadOnlyList<ProfileImage> Find(
        Profile profile, string query, ImageFilter filter, Func<string, bool?> animated, List<string> order)
    {
        var used = ProfileControls.IconFiles(profile).Where(ProfileValidator.IsSafeRelativePath).Distinct(StringComparer.Ordinal).ToList();
        order.RemoveAll(file => !used.Contains(file));
        order.AddRange(used.Where(file => !order.Contains(file)).ToList());

        var images = new List<ProfileImage>();
        var matches = ImageText.Matcher(query);
        foreach (var file in order)
        {
            var image = new ProfileImage(file, NameOf(file), animated(file));
            var wanted = filter switch
            {
                ImageFilter.Gifs => image.Animated == true,
                ImageFilter.Icons => image.Animated == false,
                _ => true,
            };
            if (wanted && matches(image.Name)) images.Add(image);
        }

        return images;
    }

    /// <summary>The file name without the folder, the extension and the content hash that uploads add.</summary>
    public static string NameOf(string file)
    {
        var name = Path.GetFileNameWithoutExtension(file);
        return name.Length > 9 && name[^9] == '-' && name[^8..].All(char.IsAsciiHexDigitLower) ? name[..^9] : name;
    }
}

/// <summary>
/// What «En este perfil» keeps on screen. It takes a new shape only when what was searched changes, never because an image
/// was chosen: nothing under the pointer may move.
/// </summary>
public sealed class ProfileShelf
{
    private readonly List<ProfileImage> _images = [];
    private object? _criteria;
    private bool _settled;

    public IReadOnlyList<ProfileImage> Images => _images;

    /// <summary>Rows of the grid, filled or not.</summary>
    public int Rows { get; private set; } = 1;

    /// <summary>Neither the profile nor the packs had anything when the search was made.</summary>
    public bool Nothing { get; private set; }

    /// <param name="criteria">What was searched; compared with the one of the call before.</param>
    /// <param name="found">The images of the draft that match now.</param>
    /// <param name="settled">False while the filter still does not know which images move: the shelf is not fixed yet.</param>
    public void Update(object criteria, IReadOnlyList<ProfileImage> found, bool packsEmpty, bool expanded, int columns, bool settled = true)
    {
        if (!criteria.Equals(_criteria) || !_settled)
        {
            _criteria = criteria;
            _settled = settled;
            _images.Clear();
            _images.AddRange(found);
            Rows = expanded ? Math.Max(1, (found.Count + columns - 1) / columns) : 1;
            Nothing = packsEmpty && found.Count == 0;
            return;
        }

        // An image replaced by this choice keeps its place; a new one joins at the end.
        foreach (var image in found)
        {
            var at = _images.FindIndex(i => i.File == image.File);
            if (at < 0) _images.Add(image);
            else _images[at] = image;
        }
    }
}

/// <summary>Whether each image of a profile moves. Only a WebP needs asking the host; the rest follows from the extension.</summary>
public sealed class AssetAnimations(ApiClient api)
{
    private readonly Dictionary<(string Profile, string File), bool> _known = [];
    private readonly HashSet<(string Profile, string File)> _asked = [];

    public bool? Of(string profileId, string file) =>
        IconNaming.IsGif(file) ? true
        : !IconNaming.IsAnimatable(file) ? false
        : _known.TryGetValue((profileId, file), out var animated) ? animated : null;

    /// <summary>Asks about the files not known yet. True when something was learned.</summary>
    public async Task<bool> LearnAsync(string profileId, IEnumerable<string> files, CancellationToken ct = default)
    {
        var learned = false;
        foreach (var file in files.Where(f => Of(profileId, f) is null && !_asked.Contains((profileId, f))).ToList())
        {
            if (!_asked.Add((profileId, file))) continue;
            var result = await api.IsAssetAnimatedAsync(profileId, file, ct);
            if (result.Status is ApiStatus.Unreachable or ApiStatus.Unauthorized)
            {
                _asked.Remove((profileId, file));
                continue;
            }

            // An image that cannot be read does not move.
            _known[(profileId, file)] = result.IsOk && result.Value;
            learned = true;
        }

        return learned;
    }
}
