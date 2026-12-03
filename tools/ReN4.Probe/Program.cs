using System.Diagnostics;
using System.Globalization;
using System.Runtime.Versioning;
using System.Text.Json;
using ReN4.Device;
using ReN4.Device.Models;
using ReN4.Device.Platform.MacOS;
using ReN4.Device.Transport;
using ReN4.Probe.Imaging;

[assembly: SupportedOSPlatform("macos")]

CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

if (!OperatingSystem.IsMacOS())
{
    Console.Error.WriteLine("This probe only runs on macOS.");
    return 2;
}

var command = args.FirstOrDefault() ?? "help";
var options = ParseOptions(args.Skip(1).ToArray());
using var cancel = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    cancel.Cancel();
};

try
{
    return command switch
    {
        "list" => List(),
        "info" => Info(),
        "session" => Session(options, cancel.Token),
        "bench" => Bench(options, cancel.Token),
        "reconnect" => Reconnect(options, cancel.Token),
        _ => Help(),
    };
}
catch (Exception e) when (e is HidException or InvalidOperationException)
{
    Console.Error.WriteLine($"error: {e.Message}");
    return 1;
}

static int Help()
{
    Console.WriteLine("""
        ren4-probe: phase 0 checks for the MiraBox N4 family.

          list                       List HID interfaces of known models. Read only.
          info                       Open the vendor interface and read the firmware. Read only.
          session   [--seconds 600] [--brightness 60] [--capture file.jsonl]
                                     Draw numbered test patterns and log every input.
          bench     [--seconds 10] [--brightness 60]
                                     Measure animation throughput on all 10 keys.
          reconnect [--cycles 20]    Connect, draw and disconnect repeatedly.

        Close the official StreamDock app first. The probe never sends firmware, logo or mode commands.
        """);
    return 0;
}

static int List()
{
    var found = KnownModels.All.SelectMany(m => MacHid.Enumerate(m.VendorId, m.ProductId)).ToList();
    if (found.Count == 0)
    {
        Console.WriteLine("No known N4-family device is connected.");
        return 1;
    }
    foreach (var i in found)
    {
        var model = KnownModels.Find(i.VendorId, i.ProductId);
        var role = model is not null && i.UsagePage == model.UsagePage ? "vendor (used)" : "other (not opened)";
        Console.WriteLine($"{i.UsbId} {model?.Name} usage=0x{i.UsagePage:x4}/0x{i.Usage:x2} {role} " +
                          $"product=\"{i.Product}\" maker=\"{i.Manufacturer}\" version=0x{i.VersionNumber:x4} " +
                          $"transport={i.Transport} location=0x{i.LocationId:x} reports in/out/feature={i.MaxInputReportSize}/{i.MaxOutputReportSize}/{i.MaxFeatureReportSize} " +
                          $"serial={(string.IsNullOrEmpty(i.SerialNumber) ? "none" : "present")}");
    }
    return 0;
}

static int Info()
{
    var (model, info) = FindVendorInterface();
    using var transport = MacHid.Open(info);
    Span<byte> buffer = stackalloc byte[32];
    buffer[0] = 0x01;
    var length = transport.GetFeatureReport(0x01, buffer);
    Console.WriteLine($"model={model.Name} usb={info.UsbId} opened=yes (shared, vendor interface only)");
    if (length <= 0)
    {
        Console.WriteLine("firmware=unavailable (the device refused feature report 1)");
        return 0;
    }
    var raw = buffer[..length].ToArray();
    var text = new string(raw.Select(b => b is >= 0x20 and < 0x7F ? (char)b : '.').ToArray());
    Console.WriteLine($"firmware=\"{text.Trim('.')}\" bytes={length} hex={Convert.ToHexString(raw)}");
    return 0;
}

static int Session(Dictionary<string, string> options, CancellationToken cancel)
{
    var seconds = Int(options, "seconds", 600);
    var capturePath = options.GetValueOrDefault("capture")
                      ?? Path.Combine("captures", $"session-{DateTime.Now:yyyyMMdd-HHmmss}.jsonl");
    Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(capturePath))!);

    using var device = Connect(options);
    var lost = new ManualResetEventSlim();
    device.Lost += e =>
    {
        Console.WriteLine($"lost: {e.Message}");
        lost.Set();
    };

    var patterns = Patterns.Calibration(device.Model);
    device.SetImages(patterns);
    var drawn = device.WaitIdle(TimeSpan.FromSeconds(10));
    Console.WriteLine($"patterns drawn={drawn} images={patterns.Count} jpeg-bytes min/max={patterns.Min(p => p.Jpeg.Length)}/{patterns.Max(p => p.Jpeg.Length)}");
    Console.WriteLine("Expected: keys 1-5 on the top row and 6-10 below, strip zones 1-4 left to right,");
    Console.WriteLine("white square top-left, borders red top / yellow right / blue bottom / green left.");
    Console.WriteLine($"Listening for {seconds}s. Press each control. Capture: {Path.GetFullPath(capturePath)}");

    var clock = Stopwatch.StartNew();
    var counts = new Dictionary<string, int>();
    var writeLock = new Lock();
    using var capture = new StreamWriter(capturePath, append: false) { AutoFlush = true };

    void Record(string label, string action, byte control, byte state, byte[]? raw)
    {
        var t = clock.Elapsed.TotalSeconds;
        lock (writeLock)
        {
            counts[$"{label} {action}"] = counts.GetValueOrDefault($"{label} {action}") + 1;
            Console.WriteLine($"{t,8:F3}s  {label,-10} {action,-12} control=0x{control:x2} state=0x{state:x2}");
            capture.WriteLine(JsonSerializer.Serialize(new
            {
                t = Math.Round(t, 4),
                label,
                action,
                control = $"0x{control:x2}",
                state = $"0x{state:x2}",
                raw = raw is null ? null : Convert.ToHexString(raw.AsSpan(0, Math.Min(raw.Length, 32))),
            }));
        }
    }

    device.Input += e => Record(device.Model.Describe(e), e.Action.ToString(), e.RawControl, e.RawState, null);
    device.UnknownInput += raw => Record("unknown", "-", raw.Length > 9 ? raw[9] : (byte)0, raw.Length > 10 ? raw[10] : (byte)0, raw);

    WaitHandle.WaitAny([lost.WaitHandle, cancel.WaitHandle], TimeSpan.FromSeconds(seconds));
    Console.WriteLine($"session ended after {clock.Elapsed.TotalSeconds:F0}s. Summary:");
    lock (writeLock)
    {
        foreach (var (key, value) in counts.OrderBy(k => k.Key, StringComparer.Ordinal))
            Console.WriteLine($"  {key}: {value}");
    }
    device.Close(handBack: false);
    return 0;
}

static int Bench(Dictionary<string, string> options, CancellationToken cancel)
{
    var seconds = Int(options, "seconds", 10);
    var model = FindVendorInterface().Model;
    const int frameCount = 30;

    var encodeClock = Stopwatch.StartNew();
    var frames = new byte[frameCount][][];
    for (var f = 0; f < frameCount; f++)
    {
        frames[f] = new byte[model.KeyCount][];
        for (var k = 0; k < model.KeyCount; k++)
            frames[f][k] = Patterns.AnimationFrame(model, k, f, frameCount);
    }
    encodeClock.Stop();
    var all = frames.SelectMany(f => f).ToList();
    Console.WriteLine($"encode: {all.Count} key images in {encodeClock.ElapsedMilliseconds} ms " +
                      $"({encodeClock.Elapsed.TotalMilliseconds / all.Count:F2} ms each), jpeg avg={all.Average(j => j.Length):F0} B max={all.Max(j => j.Length)} B");

    using var device = Connect(options);
    var process = Process.GetCurrentProcess();

    var (fullFrames, fullWall, fullCpu) = Measure(seconds, i =>
    {
        var f = frames[i % frameCount];
        device.SetImages(Enumerable.Range(0, model.KeyCount).Select(k => (model.KeyImageIds[k], f[k])));
        return device.WaitIdle(TimeSpan.FromSeconds(5));
    });
    Report("10 keys per frame", fullFrames, fullWall, fullCpu, model.KeyCount);

    var (singleFrames, singleWall, singleCpu) = Measure(Math.Max(3, seconds / 3), i =>
    {
        device.SetImage(model.KeyImageIds[0], frames[i % frameCount][0]);
        return device.WaitIdle(TimeSpan.FromSeconds(5));
    });
    Report("1 key per frame", singleFrames, singleWall, singleCpu, 1);

    var stats = device.Stats;
    Console.WriteLine($"totals: packets={stats.Packets} bytes={stats.Bytes} images={stats.Images} flushes={stats.Flushes}");
    device.SetImages(Patterns.Calibration(model));
    device.WaitIdle(TimeSpan.FromSeconds(10));
    device.Close(handBack: false);
    return 0;

    (int Frames, TimeSpan Wall, TimeSpan Cpu) Measure(int durationSeconds, Func<int, bool> step)
    {
        process.Refresh();
        var cpuStart = process.TotalProcessorTime;
        var wall = Stopwatch.StartNew();
        var count = 0;
        while (wall.Elapsed.TotalSeconds < durationSeconds && !cancel.IsCancellationRequested)
        {
            if (!step(count))
                throw new InvalidOperationException($"The device stopped accepting frames after {count}.");
            count++;
        }
        wall.Stop();
        process.Refresh();
        return (count, wall.Elapsed, process.TotalProcessorTime - cpuStart);
    }

    static void Report(string name, int count, TimeSpan wall, TimeSpan cpu, int imagesPerFrame) =>
        Console.WriteLine($"{name}: {count / wall.TotalSeconds:F1} frames/s ({count * imagesPerFrame / wall.TotalSeconds:F0} images/s), " +
                          $"{wall.TotalMilliseconds / Math.Max(1, count):F2} ms/frame, CPU {cpu.TotalMilliseconds / wall.TotalMilliseconds * 100:F0}% of one core");
}

static int Reconnect(Dictionary<string, string> options, CancellationToken cancel)
{
    var cycles = Int(options, "cycles", 20);
    var failures = 0;
    var durations = new List<double>();
    for (var cycle = 1; cycle <= cycles && !cancel.IsCancellationRequested; cycle++)
    {
        var clock = Stopwatch.StartNew();
        try
        {
            using var device = Connect(options, quiet: true);
            device.SetImage(device.Model.KeyImageIds[0], NumberImage(device.Model, cycle));
            if (!device.WaitIdle(TimeSpan.FromSeconds(5)))
                throw new InvalidOperationException("timed out drawing");
            device.Close(handBack: false);
            durations.Add(clock.Elapsed.TotalMilliseconds);
            Console.WriteLine($"cycle {cycle}: ok in {clock.ElapsedMilliseconds} ms");
        }
        catch (Exception e) when (e is HidException or InvalidOperationException or IOException)
        {
            failures++;
            Console.WriteLine($"cycle {cycle}: FAILED after {clock.ElapsedMilliseconds} ms: {e.Message}");
        }
        Thread.Sleep(300);
    }
    Console.WriteLine($"reconnect: {cycles - failures}/{cycles} ok, avg {(durations.Count > 0 ? durations.Average() : 0):F0} ms per cycle");
    return failures == 0 ? 0 : 1;
}

static byte[] NumberImage(DeviceModel model, int number)
{
    var canvas = new Canvas(model.KeySize.Width, model.KeySize.Height);
    canvas.Fill(new Rgb(90, 30, 20));
    canvas.Border(4);
    canvas.FillRect(8, 8, 14, 14, Rgb.White);
    canvas.DrawNumber(number, model.KeySize.Width / 2, model.KeySize.Height / 2, 52, Rgb.White);
    return MacJpeg.Encode(canvas.Rotated(model.Rotation));
}

static N4Device Connect(Dictionary<string, string> options, bool quiet = false)
{
    var (model, info) = FindVendorInterface();
    var transport = MacHid.Open(info);
    var device = N4Device.Connect(transport, model, new N4DeviceOptions { Brightness = Int(options, "brightness", 60) });
    if (!quiet)
        Console.WriteLine($"connected: {model.Name} {info.UsbId} firmware={device.Firmware ?? "unavailable"} " +
                          $"reports in/out={info.MaxInputReportSize}/{info.MaxOutputReportSize}{(model.Experimental ? " (model not yet verified on hardware)" : "")}");
    return device;
}

static (DeviceModel Model, HidDeviceInfo Info) FindVendorInterface()
{
    foreach (var model in KnownModels.All)
    {
        var info = MacHid.Enumerate(model.VendorId, model.ProductId)
            .FirstOrDefault(i => i.UsagePage == model.UsagePage && i.Usage == model.Usage);
        if (info is not null)
            return (model, info);
    }
    throw new InvalidOperationException("No known N4-family device is connected.");
}

static Dictionary<string, string> ParseOptions(string[] args)
{
    var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    for (var i = 0; i < args.Length; i++)
    {
        if (!args[i].StartsWith("--", StringComparison.Ordinal))
            continue;
        var key = args[i][2..];
        result[key] = i + 1 < args.Length && !args[i + 1].StartsWith("--", StringComparison.Ordinal) ? args[++i] : "true";
    }
    return result;
}

static int Int(Dictionary<string, string> options, string key, int fallback) =>
    options.TryGetValue(key, out var value) && int.TryParse(value, out var parsed) ? parsed : fallback;
