// Session handling follows FreeDock (src/freedock/device/n4.py, MIT, Copyright (c) 2026 agentkyo),
// including its hardware-tested resync and reclaim sequences. See THIRD_PARTY_NOTICES.md.

using System.Diagnostics;
using System.Text;
using ReN4.Device.Models;
using ReN4.Device.Protocol;
using ReN4.Device.Transport;

namespace ReN4.Device;

public sealed record N4DeviceOptions
{
    public int Brightness { get; init; } = 60;
    public TimeSpan HeartbeatInterval { get; init; } = TimeSpan.FromSeconds(8);

    /// <summary>Pause the firmware needs after a hand-back before it accepts images again.</summary>
    public TimeSpan ReclaimSettle { get; init; } = TimeSpan.FromSeconds(1);

    /// <summary>Pause after waking the panel before it shows images.</summary>
    public TimeSpan WakeSettle { get; init; } = TimeSpan.FromMilliseconds(500);
}

public readonly record struct N4DeviceStats(long Packets, long Bytes, long Images, long Flushes);

/// <summary>
/// An open N4-family device. One writer thread owns the USB link: commands go out in order and, for each
/// image slot, only the newest image is kept, so slow USB drops stale animation frames instead of lagging.
/// </summary>
public sealed class N4Device : IDisposable
{
    private readonly IHidTransport _transport;
    private readonly N4DeviceOptions _options;
    // A plain object rather than System.Threading.Lock: the writer needs Monitor.Wait and Monitor.PulseAll.
    private readonly object _gate = new();
    private readonly Queue<byte[]> _commands = new();
    private readonly record struct PendingImage(byte[] Jpeg, ImageWriteProbe? Probe);
    private readonly Dictionary<byte, PendingImage> _images = [];
    private readonly Thread _writer;
    private bool _running = true;
    private bool _busy;
    private int _lost;
    private int _disposed;
    private long _packets, _bytes, _imagesSent, _flushes;

    public DeviceModel Model { get; }
    public HidDeviceInfo Info => _transport.Info;
    public string? Firmware { get; }

    /// <summary>Raised on the transport's thread for every input the model understands.</summary>
    public event Action<ControlEvent>? Input;

    /// <summary>Raised with the raw report for inputs the model does not understand.</summary>
    public event Action<byte[]>? UnknownInput;

    /// <summary>Raised once when the device is unplugged or stops accepting data.</summary>
    public event Action<Exception>? Lost;

    public N4DeviceStats Stats => new(
        Interlocked.Read(ref _packets), Interlocked.Read(ref _bytes),
        Interlocked.Read(ref _imagesSent), Interlocked.Read(ref _flushes));

    private N4Device(IHidTransport transport, DeviceModel model, N4DeviceOptions options)
    {
        _transport = transport;
        Model = model;
        _options = options;
        Firmware = ReadFirmware(transport);

        _transport.InputReport += OnInputReport;
        _transport.Removed += () => ReportLost(new HidException($"{Info.UsbId} was disconnected."));

        Send(N4Protocol.Heartbeat());
        Resync();
        Reclaim();

        _writer = new Thread(WriterLoop) { IsBackground = true, Name = "n4-writer" };
        _writer.Start();
    }

    /// <summary>Takes over the panel. On failure the transport is disposed.</summary>
    public static N4Device Connect(IHidTransport transport, DeviceModel model, N4DeviceOptions? options = null)
    {
        try
        {
            return new N4Device(transport, model, options ?? new N4DeviceOptions());
        }
        catch
        {
            transport.Dispose();
            throw;
        }
    }

    public void SetImage(byte imageId, byte[] jpeg)
    {
        if (jpeg.Length > N4Protocol.MaxImageBytes)
            throw new ArgumentException($"Image is {jpeg.Length} bytes; the firmware accepts at most {N4Protocol.MaxImageBytes}.", nameof(jpeg));
        lock (_gate)
        {
            QueueImage(imageId, jpeg, null);
            Monitor.PulseAll(_gate);
        }
    }

    /// <summary>Queues several images that the writer sends together, followed by a single flush.</summary>
    public void SetImages(IEnumerable<(byte ImageId, byte[] Jpeg)> images) =>
        SetTrackedImages(images.Select(i => (i.ImageId, i.Jpeg, (ImageWriteProbe?)null)));

    public void SetTrackedImages(IEnumerable<(byte ImageId, byte[] Jpeg, ImageWriteProbe? Probe)> images)
    {
        lock (_gate)
        {
            foreach (var (id, jpeg, probe) in images)
            {
                if (jpeg.Length > N4Protocol.MaxImageBytes)
                    throw new ArgumentException($"Image for slot {id} is {jpeg.Length} bytes; the limit is {N4Protocol.MaxImageBytes}.", nameof(images));
                QueueImage(id, jpeg, probe);
            }
            Monitor.PulseAll(_gate);
        }
    }

    private void QueueImage(byte id, byte[] jpeg, ImageWriteProbe? probe)
    {
        if (!_running)
        {
            probe?.Drop();
            return;
        }
        if (_images.TryGetValue(id, out var previous)) previous.Probe?.Drop();
        probe?.Enqueue();
        _images[id] = new PendingImage(jpeg, probe);
    }

    private void DropImages()
    {
        foreach (var image in _images.Values) image.Probe?.Drop();
        _images.Clear();
    }

    public void SetBrightness(int percent) => Enqueue(N4Protocol.Brightness(percent));

    public void Clear(byte imageId = N4Protocol.ClearAll)
    {
        lock (_gate)
        {
            if (imageId == N4Protocol.ClearAll)
                DropImages();
            else if (_images.Remove(imageId, out var cleared))
                cleared.Probe?.Drop();
        }
        Enqueue(N4Protocol.Clear(imageId), N4Protocol.Flush());
    }

    public void SleepScreen() => Enqueue(N4Protocol.Sleep());

    public void WakeScreen() => Enqueue(N4Protocol.Wake());

    /// <summary>Waits until everything queued so far is on the wire. Returns false on timeout.</summary>
    public bool WaitIdle(TimeSpan timeout)
    {
        var deadline = Stopwatch.GetTimestamp() + (long)(timeout.TotalSeconds * Stopwatch.Frequency);
        lock (_gate)
        {
            while (_running && (_busy || _commands.Count > 0 || _images.Count > 0))
            {
                var remaining = deadline - Stopwatch.GetTimestamp();
                if (remaining <= 0)
                    return false;
                Monitor.Wait(_gate, TimeSpan.FromSeconds((double)remaining / Stopwatch.Frequency));
            }
            return _running;
        }
    }

    private void Enqueue(params byte[][] packets)
    {
        lock (_gate)
        {
            foreach (var packet in packets)
                _commands.Enqueue(packet);
            Monitor.PulseAll(_gate);
        }
    }

    private void WriterLoop()
    {
        var lastBeat = Stopwatch.GetTimestamp();
        var beatTicks = (long)(_options.HeartbeatInterval.TotalSeconds * Stopwatch.Frequency);

        while (true)
        {
            byte[][] commands;
            KeyValuePair<byte, PendingImage>[] images;
            lock (_gate)
            {
                while (_running && _commands.Count == 0 && _images.Count == 0
                       && Stopwatch.GetTimestamp() - lastBeat < beatTicks)
                    Monitor.Wait(_gate, TimeSpan.FromSeconds(1));
                if (!_running)
                    break;

                commands = [.. _commands];
                _commands.Clear();
                images = [.. _images];
                _images.Clear();
                _busy = true;
            }

            try
            {
                foreach (var command in commands)
                    Send(command);

                if (images.Length > 0)
                {
                    var tracked = false;
                    var sent = 0;
                    foreach (var (id, image) in images)
                    {
                        // When closing, stop between images and never inside one.
                        if (!Volatile.Read(ref _running))
                            break;
                        if (image.Probe is { } probe)
                        {
                            tracked = true;
                            probe.Start();
                        }
                        foreach (var packet in N4Protocol.Image(id, image.Jpeg))
                            Send(packet);
                        sent++;
                        Interlocked.Increment(ref _imagesSent);
                    }
                    Send(N4Protocol.Flush());
                    Interlocked.Increment(ref _flushes);
                    if (tracked || sent != images.Length)
                    {
                        var flushed = Stopwatch.GetTimestamp();
                        for (var i = 0; i < images.Length; i++)
                        {
                            if (i < sent) images[i].Value.Probe?.Finish(flushed);
                            else images[i].Value.Probe?.Drop();
                        }
                    }
                }

                if (Stopwatch.GetTimestamp() - lastBeat >= beatTicks)
                {
                    Send(N4Protocol.Heartbeat());
                    lastBeat = Stopwatch.GetTimestamp();
                }
            }
            catch (Exception e)
            {
                foreach (var image in images) image.Value.Probe?.Drop();
                ReportLost(e);
                lock (_gate)
                {
                    _running = false;
                    DropImages();
                    _busy = false;
                    Monitor.PulseAll(_gate);
                }
                return;
            }

            lock (_gate)
            {
                _busy = false;
                Monitor.PulseAll(_gate);
            }
        }
    }

    private void Send(byte[] packet)
    {
        _transport.WriteOutput(packet);
        Interlocked.Increment(ref _packets);
        Interlocked.Add(ref _bytes, packet.Length);
    }

    /// <summary>
    /// After a <c>BAT</c> header the firmware swallows the announced number of bytes as JPEG data, so a program
    /// that died mid-upload leaves it reading our commands as pixels. Blank packets drain the largest possible image.
    /// </summary>
    private void Resync()
    {
        var blank = N4Protocol.Blank();
        for (var i = 0; i < N4Protocol.MaxImageBytes / N4Protocol.PacketSize; i++)
            Send(blank);
        Send(N4Protocol.Flush());
    }

    /// <summary>Hand-back, pause, then heartbeat, wake and brightness: the order FreeDock found reliable on hardware.</summary>
    private void Reclaim()
    {
        Send(N4Protocol.HandBack());
        Thread.Sleep(_options.ReclaimSettle);
        Send(N4Protocol.Heartbeat());
        Send(N4Protocol.Wake());
        Send(N4Protocol.Brightness(_options.Brightness));
        Thread.Sleep(_options.WakeSettle);
    }

    private static string? ReadFirmware(IHidTransport transport)
    {
        Span<byte> buffer = stackalloc byte[32];
        buffer[0] = 0x01;
        var length = transport.GetFeatureReport(0x01, buffer);
        if (length <= 0)
            return null;

        var text = new StringBuilder();
        foreach (var b in buffer[..Math.Min(length, buffer.Length)])
        {
            if (b == 0 && text.Length > 0)
                break;
            if (b is >= 0x20 and < 0x7F)
                text.Append((char)b);
        }
        var value = text.ToString().Trim();
        return value.Length >= 3 ? value : null;
    }

    private void OnInputReport(ReadOnlySpan<byte> report)
    {
        if (N4Protocol.ParseInput(report) is not { } parsed)
            return;
        if (Model.Decode(parsed.Control, parsed.State) is { } decoded)
            Input?.Invoke(decoded);
        else
            UnknownInput?.Invoke(report.ToArray());
    }

    private void ReportLost(Exception reason)
    {
        if (Interlocked.Exchange(ref _lost, 1) == 0)
            Lost?.Invoke(reason);
    }

    /// <summary>
    /// Stops the writer after the image in progress and releases the device. A hand-back returns the panel to
    /// the firmware's own screen; the next session reclaims it either way.
    /// </summary>
    public void Close(bool handBack)
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
            return;

        lock (_gate)
        {
            _running = false;
            DropImages();
            Monitor.PulseAll(_gate);
        }
        if (Thread.CurrentThread != _writer)
            _writer.Join(TimeSpan.FromSeconds(3));

        if (handBack && Volatile.Read(ref _lost) == 0)
        {
            try
            {
                Send(N4Protocol.Clear());
                Send(N4Protocol.Flush());
                Send(N4Protocol.HandBack());
            }
            catch (IOException)
            {
                // The device is going away anyway.
            }
        }
        _transport.Dispose();
    }

    public void Dispose() => Close(handBack: false);
}
