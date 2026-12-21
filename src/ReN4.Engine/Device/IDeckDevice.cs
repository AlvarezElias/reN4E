using ReN4.Core.Model;
using ReN4.Device.Models;

namespace ReN4.Engine.Device;

public enum DeckSurfaceKind
{
    Key,
    Zone,
}

/// <summary>A JPEG for one key or strip zone. <see cref="Index"/> is zero-based; keys go row by row from the top left.</summary>
public sealed record DeckImage(DeckSurfaceKind Kind, int Index, byte[] Jpeg)
{
    internal ReN4.Device.ImageWriteProbe? Probe { get; init; }
}

/// <summary>Physical layout and image format of a connected deck.</summary>
public sealed record DeckGeometry(
    int Rows, int Columns, int Knobs, int Zones, PixelSize KeySize, PixelSize ZoneSize, int Rotation)
{
    public int KeyCount => Rows * Columns;

    public PanelLayout Layout => new(Rows, Columns, Knobs, Zones);

    public static DeckGeometry FromModel(DeviceModel model) => new(
        model.KeyCount / model.Columns, model.Columns, model.KnobCount, model.ZoneCount,
        model.KeySize, model.ZoneSize, model.Rotation);

    /// <summary>"row,column" from 1,1, the way profiles name keys.</summary>
    public string KeyCoordinate(int keyIndex) => $"{keyIndex / Columns + 1},{keyIndex % Columns + 1}";

    public int? KeyIndex(string coordinate)
    {
        var parts = coordinate.Split(',');
        if (parts.Length != 2 || !int.TryParse(parts[0], out var row) || !int.TryParse(parts[1], out var column))
        {
            return null;
        }

        return row < 1 || row > Rows || column < 1 || column > Columns ? null : (row - 1) * Columns + (column - 1);
    }
}

/// <summary>
/// The deck as the engine sees it. <see cref="N4DeckDevice"/> wraps the real N4E; <c>SimulatedDeck</c> serves tests
/// and development without hardware. Calls may come from any thread but never overlap for one instance.
/// </summary>
public interface IDeckDevice
{
    string ModelName { get; }

    /// <summary>Identifies this unit in <c>device_state</c>.</summary>
    string Serial { get; }

    string? Firmware { get; }

    DeckGeometry Geometry { get; }

    /// <summary>Raised on the device's own thread. Handlers must not block.</summary>
    event Action<ControlEvent>? Input;

    /// <summary>Raised once when the device is unplugged or stops answering.</summary>
    event Action<Exception>? Lost;

    /// <summary>Queues several images that go out together. JPEGs are already rotated and within the size limit.</summary>
    void SetImages(IReadOnlyList<DeckImage> images);

    void SetKeyImage(int keyIndex, byte[] jpeg) => SetImages([new DeckImage(DeckSurfaceKind.Key, keyIndex, jpeg)]);

    void SetZoneImage(int zoneIndex, byte[] jpeg) => SetImages([new DeckImage(DeckSurfaceKind.Zone, zoneIndex, jpeg)]);

    void SetBrightness(int percent);

    /// <summary>Blanks every key and zone.</summary>
    void Clear();

    /// <summary>Stops using the device. With <paramref name="handBack"/> the panel returns to the firmware's own screen.</summary>
    void Close(bool handBack);
}

/// <summary>Finds a deck and takes it over. A missing deck is a normal answer (null), not an error.</summary>
public interface IDeckConnector
{
    /// <param name="onFound">Called when a device is found and the (slow) handshake starts.</param>
    Task<IDeckDevice?> ConnectAsync(Action? onFound, CancellationToken cancellationToken);
}
