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
        foreach (var file in order)
        {
            var image = new ProfileImage(file, NameOf(file), animated(file));
            var wanted = filter switch
            {
                ImageFilter.Gifs => image.Animated == true,
                ImageFilter.Icons => image.Animated == false,
                _ => true,
            };
            if (wanted && ImageText.Matches(image.Name, query)) images.Add(image);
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
