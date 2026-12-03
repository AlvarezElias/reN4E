namespace ReN4.Interchange.StreamDock;

public sealed record StreamDockImportOptions
{
    /// <summary>
    /// StreamDock profiles made for devices with more keys than the N4E (5x2) are relocated in reading order
    /// onto pages of 10 keys. When false, keys outside the panel are reported as unsupported.
    /// </summary>
    public bool Reflow { get; init; } = true;
}
