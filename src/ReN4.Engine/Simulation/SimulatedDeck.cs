using ReN4.Device.Models;
using ReN4.Engine.Device;

namespace ReN4.Engine.Simulation;

/// <summary>
/// A deck without hardware: it records what the engine draws and lets a test or a developer inject inputs.
/// Injected events are raised on the caller's thread, like the HID callback.
/// </summary>
public sealed class SimulatedDeck : IDeckDevice
{
    private readonly Lock _gate = new();
    private readonly List<DeckImage> _draws = [];
    private readonly List<int> _brightness = [];
    private readonly Dictionary<(DeckSurfaceKind, int), byte[]> _current = [];
    private int _clears;
    private bool _closed;
    private bool? _handedBack;

    public SimulatedDeck(DeckGeometry? geometry = null, string serial = "SIM-0001", string modelName = "MiraBox N4E (simulado)")
    {
        Geometry = geometry ?? DeckGeometry.FromModel(KnownModels.MiraboxN4E);
        Serial = serial;
        ModelName = modelName;
    }

    public string ModelName { get; }

    public string Serial { get; }

    public string? Firmware => "SIMULADO";

    public DeckGeometry Geometry { get; }

    public event Action<ControlEvent>? Input;

    public event Action<Exception>? Lost;

    /// <summary>Every image sent, in order.</summary>
    public IReadOnlyList<DeckImage> Draws
    {
        get
        {
            lock (_gate)
            {
                return [.. _draws];
            }
        }
    }

    public int DrawCount
    {
        get
        {
            lock (_gate)
            {
                return _draws.Count;
            }
        }
    }

    public IReadOnlyList<int> BrightnessLog
    {
        get
        {
            lock (_gate)
            {
                return [.. _brightness];
            }
        }
    }

    public int ClearCount => Volatile.Read(ref _clears);

    public bool IsClosed => Volatile.Read(ref _closed);

    /// <summary>True or false once closed; null while open.</summary>
    public bool? HandedBack
    {
        get
        {
            lock (_gate)
            {
                return _handedBack;
            }
        }
    }

    /// <summary>The last JPEG drawn on a key, or null.</summary>
    public byte[]? KeyImage(int keyIndex) => Current(DeckSurfaceKind.Key, keyIndex);

    public byte[]? ZoneImage(int zoneIndex) => Current(DeckSurfaceKind.Zone, zoneIndex);

    /// <summary>How many times that key was drawn.</summary>
    public int KeyDraws(int keyIndex) => CountDraws(DeckSurfaceKind.Key, keyIndex);

    public int ZoneDraws(int zoneIndex) => CountDraws(DeckSurfaceKind.Zone, zoneIndex);

    public void SetImages(IReadOnlyList<DeckImage> images)
    {
        lock (_gate)
        {
            if (_closed)
            {
                throw new ObjectDisposedException(nameof(SimulatedDeck));
            }

            foreach (var image in images)
            {
                _draws.Add(image);
                _current[(image.Kind, image.Index)] = image.Jpeg;
            }
        }
    }

    public void SetBrightness(int percent)
    {
        lock (_gate)
        {
            _brightness.Add(percent);
        }
    }

    public void Clear()
    {
        lock (_gate)
        {
            _current.Clear();
        }

        Interlocked.Increment(ref _clears);
    }

    public void Close(bool handBack)
    {
        lock (_gate)
        {
            if (_closed)
            {
                return;
            }

            _closed = true;
            _handedBack = handBack;
        }
    }

    public void Press(int keyIndex) => Raise(ControlKind.Key, keyIndex, InputAction.Down);

    public void Release(int keyIndex) => Raise(ControlKind.Key, keyIndex, InputAction.Up);

    /// <summary>Keys are numbered from the top left, row by row. Row and column start at 1.</summary>
    public int KeyAt(int row, int column) => (row - 1) * Geometry.Columns + (column - 1);

    /// <summary>Strip zones report only a release.</summary>
    public void Tap(int zoneIndex) => Raise(ControlKind.Zone, zoneIndex, InputAction.Up);

    /// <summary>Knobs report only the press.</summary>
    public void PressKnob(int knobIndex) => Raise(ControlKind.Knob, knobIndex, InputAction.Down);

    public void RotateLeft(int knobIndex, int clicks = 1)
    {
        for (var i = 0; i < clicks; i++)
        {
            Raise(ControlKind.Knob, knobIndex, InputAction.RotateLeft);
        }
    }

    public void RotateRight(int knobIndex, int clicks = 1)
    {
        for (var i = 0; i < clicks; i++)
        {
            Raise(ControlKind.Knob, knobIndex, InputAction.RotateRight);
        }
    }

    public void Swipe(bool left) => Raise(ControlKind.Swipe, 0, left ? InputAction.SwipeLeft : InputAction.SwipeRight);

    /// <summary>Simulates unplugging the cable.</summary>
    public void Disconnect() => Lost?.Invoke(new IOException("Equipo simulado desconectado."));

    private void Raise(ControlKind kind, int index, InputAction action) =>
        Input?.Invoke(new ControlEvent(kind, index, action, 0, 0));

    private byte[]? Current(DeckSurfaceKind kind, int index)
    {
        lock (_gate)
        {
            return _current.GetValueOrDefault((kind, index));
        }
    }

    private int CountDraws(DeckSurfaceKind kind, int index)
    {
        lock (_gate)
        {
            return _draws.Count(d => d.Kind == kind && d.Index == index);
        }
    }
}

/// <summary>Hands out <see cref="SimulatedDeck"/>s while <see cref="Available"/> is true.</summary>
public sealed class SimulatedDeckConnector : IDeckConnector
{
    private int _attempts;
    private volatile SimulatedDeck? _current;

    public SimulatedDeckConnector(bool available = true) => Available = available;

    public volatile bool Available;

    /// <summary>Number of times the engine looked for a deck.</summary>
    public int Attempts => Volatile.Read(ref _attempts);

    /// <summary>The deck most recently handed out.</summary>
    public SimulatedDeck? Current => _current;

    public Func<SimulatedDeck> Factory { get; set; } = () => new SimulatedDeck();

    /// <summary>Stands in for the slow handshake with a real deck: awaited after it was found and before it is handed out.</summary>
    public Func<CancellationToken, Task>? Handshake { get; set; }

    public async Task<IDeckDevice?> ConnectAsync(Action? onFound, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _attempts);
        if (!Available)
        {
            return null;
        }

        onFound?.Invoke();
        if (Handshake is { } handshake)
        {
            await handshake(cancellationToken).ConfigureAwait(false);
        }

        var deck = Factory();
        _current = deck;
        return deck;
    }
}
