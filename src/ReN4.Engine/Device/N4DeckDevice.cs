using ReN4.Device;
using ReN4.Device.Models;
using ReN4.Device.Platform.MacOS;
using ReN4.Device.Transport;

namespace ReN4.Engine.Device;

/// <summary>Adapter from <see cref="N4Device"/> to the engine's <see cref="IDeckDevice"/>.</summary>
public sealed class N4DeckDevice : IDeckDevice
{
    private readonly N4Device _device;

    public N4DeckDevice(N4Device device)
    {
        _device = device;
        Geometry = DeckGeometry.FromModel(device.Model);
        _device.Input += e => Input?.Invoke(e);
        _device.Lost += e => Lost?.Invoke(e);
    }

    public string ModelName => _device.Model.Name;

    public string Serial => _device.Info.SerialNumber is { Length: > 0 } serial ? serial : _device.Model.Id;

    public string? Firmware => _device.Firmware;

    public DeckGeometry Geometry { get; }

    public event Action<ControlEvent>? Input;

    public event Action<Exception>? Lost;

    public void SetImages(IReadOnlyList<DeckImage> images)
    {
        var model = _device.Model;
        _device.SetTrackedImages(images.Select(image => (
            image.Kind == DeckSurfaceKind.Key ? model.KeyImageIds[image.Index] : model.ZoneImageIds[image.Index],
            image.Jpeg, image.Probe)));
    }

    public void SetBrightness(int percent) => _device.SetBrightness(percent);

    public void Clear() => _device.Clear();

    public void Close(bool handBack) => _device.Close(handBack);
}

/// <summary>Looks for a MiraBox N4E (or the models given) over HID and takes it over.</summary>
public sealed class N4DeckConnector : IDeckConnector
{
    private readonly IReadOnlyList<DeviceModel> _models;
    private readonly N4DeviceOptions? _options;

    public N4DeckConnector(IReadOnlyList<DeviceModel>? models = null, N4DeviceOptions? options = null)
    {
        _models = models ?? [KnownModels.MiraboxN4E];
        _options = options;
    }

    public Task<IDeckDevice?> ConnectAsync(Action? onFound, CancellationToken cancellationToken) =>
        // Enumerating and the handshake block (the firmware needs about 1.5 s of pauses): keep them off the caller's thread.
        Task.Run(() => TryConnect(onFound, cancellationToken), cancellationToken);

    private IDeckDevice? TryConnect(Action? onFound, CancellationToken cancellationToken)
    {
        if (!OperatingSystem.IsMacOS())
        {
            return null;
        }

        foreach (var model in _models)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var info = MacHid.Enumerate(model.VendorId, model.ProductId)
                .FirstOrDefault(i => i.UsagePage == model.UsagePage && i.Usage == model.Usage);
            if (info is null)
            {
                continue;
            }

            onFound?.Invoke();
            try
            {
                var transport = MacHid.Open(info);
                return new N4DeckDevice(N4Device.Connect(transport, model, _options));
            }
            catch (Exception e) when (e is HidException or InvalidOperationException or IOException)
            {
                // Busy, unplugged halfway or refused: the next scan tries again.
                return null;
            }
        }

        return null;
    }
}
