namespace ReN4.Web.Services;

/// <summary>A set of colours of <c>wwwroot/css/themes.css</c>. The browser remembers the chosen one (<c>js/theme.js</c>).</summary>
public sealed record Theme(string Id, string Name)
{
    /// <summary>The first one is the default.</summary>
    public static IReadOnlyList<Theme> All { get; } =
    [
        new("lima", "Lima"),
        new("medianoche", "Medianoche"),
        new("brasa", "Brasa"),
    ];
}
