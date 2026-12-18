using System.Text.Json.Serialization;
using ReN4.Core.Actions;

namespace ReN4.Core.Model;

// Fields are lenient on load (defaults instead of "required") so the validator can
// report missing data with a precise path instead of failing the whole parse.

public sealed record Profile
{
    [JsonPropertyName("$schema")]
    public string? Schema { get; init; }
    public int SchemaVersion { get; init; } = ProfileSchema.CurrentVersion;
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public ActivateWhen? ActivateWhen { get; init; }
    public IReadOnlyDictionary<string, string>? Variables { get; init; }
    /// <summary>Knobs shared by every page; a page replaces one by defining the same number. See <see cref="ProfileControls"/>.</summary>
    public IReadOnlyDictionary<string, KnobSpec>? Knobs { get; init; }
    /// <summary>Strip shared by every page, zone by zone and swipe by swipe.</summary>
    public StripSpec? Strip { get; init; }
    public IReadOnlyList<Page> Pages { get; init; } = [];
}

public sealed record ActivateWhen
{
    public IReadOnlyList<string>? Apps { get; init; }
}

public sealed record Page
{
    public string Id { get; init; } = "";
    public string? Name { get; init; }
    /// <summary>Keys by "row,column", starting at "1,1".</summary>
    public IReadOnlyDictionary<string, KeySpec>? Keys { get; init; }
    /// <summary>Knobs by "1" to "4".</summary>
    public IReadOnlyDictionary<string, KnobSpec>? Knobs { get; init; }
    public StripSpec? Strip { get; init; }
}

/// <summary>Optional overrides for one position in a control's press cycle.</summary>
public readonly record struct ControlState
{
    public string? Title { get; init; }
    public IconSpec? Icon { get; init; }
    public KeyStyle? Style { get; init; }
    public ProfileAction? OnPress { get; init; }

    public KeySpec Apply(KeySpec key) => key with
    {
        Title = Title ?? key.Title, Icon = Icon ?? key.Icon, Style = Style ?? key.Style, OnPress = OnPress ?? key.OnPress,
    };

    public KnobSpec Apply(KnobSpec knob) => knob with
    {
        Title = Title ?? knob.Title, Icon = Icon ?? knob.Icon, OnPress = OnPress ?? knob.OnPress,
    };
}

/// <summary>When present, the two states follow a system reading instead of cycling on press.</summary>
public sealed record StateSource
{
    public string Type { get; init; } = "";
    public string? BundleId { get; init; }
}

public sealed record KeySpec
{
    public StateSource? StateSource { get; init; }
    public IReadOnlyList<ControlState>? States { get; init; }
    public string? Title { get; init; }
    public IconSpec? Icon { get; init; }
    public KeyStyle? Style { get; init; }
    public ProfileAction? OnPress { get; init; }
    public ProfileAction? OnRelease { get; init; }
    public ProfileAction? OnLongPress { get; init; }
}

public sealed record KnobSpec
{
    public StateSource? StateSource { get; init; }
    public IReadOnlyList<ControlState>? States { get; init; }
    public string? Title { get; init; }
    public IconSpec? Icon { get; init; }
    public ProfileAction? OnRotateLeft { get; init; }
    public ProfileAction? OnRotateRight { get; init; }
    public ProfileAction? OnPress { get; init; }
}

public sealed record StripSpec
{
    /// <summary>Touch zones by "1" to "4".</summary>
    public IReadOnlyDictionary<string, ZoneSpec>? Zones { get; init; }
    public ProfileAction? OnSwipeLeft { get; init; }
    public ProfileAction? OnSwipeRight { get; init; }
}

public sealed record ZoneSpec
{
    public ProfileAction? OnTap { get; init; }
}

public sealed record IconSpec
{
    /// <summary>Path relative to the profile folder.</summary>
    public string? File { get; init; }
    public string? GiphyId { get; init; }
    public static bool ValidGiphyId(string? id) => id is { Length: >= 1 and <= 64 } && id.All(char.IsAsciiLetterOrDigit);

    /// <summary>"contain" or "cover".</summary>
    public string? Fit { get; init; }
    public int? MaxFps { get; init; }
}

public sealed record KeyStyle
{
    public BackgroundSpec? Background { get; init; }
    public string? TitleColor { get; init; }
    public int? TitleSize { get; init; }
    /// <summary>"top", "middle" or "bottom".</summary>
    public string? TitlePosition { get; init; }
    public bool? ShowTitle { get; init; }
}

/// <summary>Solid color (<see cref="Color"/>) or two-color gradient (<see cref="From"/>, <see cref="To"/>).</summary>
public sealed record BackgroundSpec
{
    public string? Color { get; init; }
    public string? From { get; init; }
    public string? To { get; init; }
    [JsonIgnore]
    public bool IsGradient => Color is null;
}
