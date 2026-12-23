using ReN4.Web.Live;

namespace ReN4.Web.Editing;

/// <summary>One screen of the model, in the device's own pixels.</summary>
public sealed record SceneScreen
{
    public required string Id { get; init; }
    public required int Width { get; init; }
    public required int Height { get; init; }
    public required string From { get; init; }
    public string? To { get; init; }
    public string? Image { get; init; }
    public bool Cover { get; init; }
    public string? SymbolPath { get; init; }
    public string? SymbolColor { get; init; }
    public IReadOnlyList<TitleLine> Title { get; init; } = [];
    public double TitleSize { get; init; }
    public string? TitleColor { get; init; }

    /// <summary>A free key: the editor draws a plus sign that the device does not show.</summary>
    public bool Empty { get; init; }
}

/// <summary>
/// Everything wwwroot/js/deck3d.js needs to draw the model. It is the whole state and not a list of changes, so a
/// missed or merged update never leaves the model out of step with the device.
/// </summary>
public sealed record DeckScene
{
    public required IReadOnlyList<SceneScreen> Screens { get; init; }
    public string? Selected { get; init; }
    public IReadOnlyList<string> Lit { get; init; } = [];
    public IReadOnlyList<string> Held { get; init; } = [];
    public IReadOnlyDictionary<string, ControlMotion> Motion { get; init; } = new Dictionary<string, ControlMotion>();
    public DeviceLink Link { get; init; }

    /// <param name="live">Null for a preview, which is drawn as a connected device nobody is touching.</param>
    public static DeckScene Build(
        IReadOnlyList<DeckItem> items, ControlRef? selected, LiveState? live, Func<ControlRef, bool> isLit, Func<KeyPreview, string?> imageUrl)
    {
        var controls = items.Select(item => item.Control).ToList();
        return new DeckScene
        {
            Screens = [.. items.Where(item => item.Screen is not null).Select(item => ToScreen(item, item.Screen!, imageUrl, editable: live is not null))],
            Selected = selected?.Path,
            Lit = [.. controls.Where(isLit).Select(control => control.Path)],
            Held = [.. controls.Where(control => live?.IsHeld(control) == true).Select(control => control.Path)],
            Motion = live is null ? [] : controls.Where(control => live.MotionOf(control) != default)
                .ToDictionary(control => control.Path, live.MotionOf),
            Link = live?.Link ?? DeviceLink.Connected,
        };
    }

    private static SceneScreen ToScreen(DeckItem item, KeyPreview screen, Func<KeyPreview, string?> imageUrl, bool editable) => new()
    {
        Id = item.Control.Path,
        Width = screen.Width,
        Height = screen.Height,
        From = screen.BackgroundFrom,
        To = screen.BackgroundTo,
        Image = imageUrl(screen),
        Cover = screen.IconCover,
        SymbolPath = screen.Symbol?.Path,
        SymbolColor = screen.Symbol?.Color,
        Title = screen.Title,
        TitleSize = screen.TitleSize,
        TitleColor = screen.TitleColor,
        Empty = editable && item.IsEmpty && item.Control.Kind == ControlKind.Key,
    };
}
