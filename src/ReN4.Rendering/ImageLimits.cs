namespace ReN4.Rendering;

/// <summary>Defenses against hostile or accidental huge images.</summary>
public sealed record ImageLimits
{
    public int MaxFrames { get; init; } = 300;
    public int MaxFrameWidth { get; init; } = 4096;
    public int MaxFrameHeight { get; init; } = 4096;
    public long MaxDecodedBytes { get; init; } = 64L * 1024 * 1024;
    public int MaxInputBytes { get; init; } = 32 * 1024 * 1024;

    public static ImageLimits Default { get; } = new();
}
