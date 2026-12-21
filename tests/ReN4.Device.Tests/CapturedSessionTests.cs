using System.Text;
using System.Text.Json;
using ReN4.Device;
using ReN4.Device.Models;
using ReN4.Device.Protocol;
using ReN4.Device.Transport;

namespace ReN4.Device.Tests;

/// <summary>
/// Replays a session recorded on a real N4E (firmware V3.293N4E.01.007) through the input interpreter.
/// The device is never opened: a fake transport hands over the same 512-byte reports.
/// </summary>
public class CapturedSessionTests
{
    public sealed record Line(int Number, string Label, string Action, byte Control, byte State);

    private static readonly string CapturePath = Path.Combine(AppContext.BaseDirectory, "Fixtures", "n4e-01.007-session.jsonl");

    private static List<Line> Load()
    {
        var lines = new List<Line>();
        var number = 0;
        foreach (var text in File.ReadLines(CapturePath).Where(l => l.Length > 0))
        {
            number++;
            using var json = JsonDocument.Parse(text);
            var root = json.RootElement;
            lines.Add(new Line(
                number,
                root.GetProperty("label").GetString()!,
                root.GetProperty("action").GetString()!,
                Hex(root.GetProperty("control").GetString()!),
                Hex(root.GetProperty("state").GetString()!)));
        }

        return lines;
    }

    private static byte Hex(string text) => Convert.ToByte(text.Replace("0x", ""), 16);

    public static TheoryData<int> LineNumbers
    {
        get
        {
            var data = new TheoryData<int>();
            foreach (var line in Load())
            {
                data.Add(line.Number);
            }

            return data;
        }
    }

    /// <summary>An input report as the firmware sends it: 512 bytes, control at byte 9 and state at byte 10.</summary>
    private static byte[] Report(byte control, byte state)
    {
        var report = new byte[512];
        Encoding.ASCII.GetBytes("ACK").CopyTo(report, 0);
        report[9] = control;
        report[10] = state;
        return report;
    }

    private sealed class FakeTransport : IHidTransport
    {
        public HidDeviceInfo Info { get; } = new(
            0x6603, 0x1007, 0xFFA0, 0x01, "Fixture", "MiraBox N4E (fixture)", "SERIE-DE-PRUEBA", 0, "USB", 0, 512, 512, 0);

        public int Writes { get; private set; }

        public event InputReportHandler? InputReport;

        public event Action? Removed;

        public void WriteOutput(ReadOnlySpan<byte> payload) => Writes++;

        public int GetFeatureReport(byte reportId, Span<byte> buffer) => -1;

        public void Receive(byte[] report) => InputReport?.Invoke(report);

        public void Unplug() => Removed?.Invoke();

        public void Dispose()
        {
        }
    }

    private static N4Device Connect(FakeTransport transport) =>
        N4Device.Connect(transport, KnownModels.MiraboxN4E, new N4DeviceOptions
        {
            ReclaimSettle = TimeSpan.Zero,
            WakeSettle = TimeSpan.Zero,
            HeartbeatInterval = TimeSpan.FromHours(1),
        });

    [Fact]
    public async Task Only_the_last_image_for_a_slot_is_timed_through_flush()
    {
        var transport = new FakeTransport();
        using var device = Connect(transport);
        var first = new ImageWriteProbe();
        var last = new ImageWriteProbe();
        var id = KnownModels.MiraboxN4E.KeyImageIds[0];
        device.SetTrackedImages([(id, [1], first), (id, [2], last)]);
        Assert.Null(await first.Completion.WaitAsync(TimeSpan.FromSeconds(3)));
        var timing = await last.Completion.WaitAsync(TimeSpan.FromSeconds(3));
        Assert.NotNull(timing);
        Assert.True(timing.Queue >= TimeSpan.Zero);
        Assert.True(timing.WriteThroughFlush >= TimeSpan.Zero);
        Assert.Equal(1, device.Stats.Images);
        Assert.Equal(1, device.Stats.Flushes);
    }

    [Fact]
    public void The_capture_is_the_recorded_session()
    {
        var lines = Load();
        Assert.Equal(97, lines.Count);
        Assert.Equal(10, lines.Count(l => l.Label.StartsWith("key", StringComparison.Ordinal) && l.Action == "Down"));
        Assert.Equal(4, lines.Count(l => l.Label.StartsWith("zone", StringComparison.Ordinal)));
        Assert.Equal(4, lines.Count(l => l.Label.StartsWith("knob", StringComparison.Ordinal) && l.Action == "Down"));
    }

    [Theory]
    [MemberData(nameof(LineNumbers))]
    public void Each_recorded_report_decodes_to_the_expected_control_and_action(int number)
    {
        var line = Load()[number - 1];
        var report = Report(line.Control, line.State);

        var parsed = N4Protocol.ParseInput(report);

        Assert.Equal((line.Control, line.State), parsed);
        var decoded = KnownModels.MiraboxN4E.Decode(parsed!.Value.Control, parsed.Value.State);
        Assert.NotNull(decoded);
        Assert.Equal(Enum.Parse<InputAction>(line.Action), decoded.Value.Action);
        Assert.Equal(line.Label, KnownModels.MiraboxN4E.Describe(decoded.Value));
    }

    [Fact]
    public void Replaying_the_whole_session_through_the_device_gives_every_event_in_order()
    {
        var transport = new FakeTransport();
        using var device = Connect(transport);
        var events = new List<ControlEvent>();
        var unknown = new List<byte[]>();
        device.Input += events.Add;
        device.UnknownInput += unknown.Add;

        var lines = Load();
        foreach (var line in lines)
        {
            transport.Receive(Report(line.Control, line.State));
        }

        Assert.Empty(unknown);
        Assert.Equal(lines.Count, events.Count);
        Assert.Equal(
            lines.Select(l => (l.Label, l.Action)),
            events.Select(e => (KnownModels.MiraboxN4E.Describe(e), e.Action.ToString())));
    }

    [Fact]
    public void Keys_report_press_and_release_and_strip_zones_only_release()
    {
        var lines = Load();
        var keys = lines.Where(l => l.Label.StartsWith("key", StringComparison.Ordinal)).ToList();
        var zones = lines.Where(l => l.Label.StartsWith("zone", StringComparison.Ordinal)).ToList();

        Assert.Equal(20, keys.Count);
        Assert.Equal(keys.Select(k => k.Label).Distinct().Count() * 2, keys.Count);
        Assert.All(zones, z => Assert.Equal("Up", z.Action));
    }

    [Fact]
    public void Knobs_report_only_presses_plus_one_event_per_rotation_click()
    {
        var knobs = Load().Where(l => l.Label.StartsWith("knob", StringComparison.Ordinal)).ToList();

        Assert.All(knobs, k => Assert.Contains(k.Action, new[] { "Down", "RotateLeft", "RotateRight" }));
        Assert.Equal(4, knobs.Count(k => k.Action == "Down"));
        Assert.Equal(69, knobs.Count(k => k.Action is "RotateLeft" or "RotateRight"));
    }

    [Fact]
    public void Every_key_zone_and_knob_of_the_panel_appears_in_the_capture()
    {
        var labels = Load().Select(l => l.Label).ToHashSet();
        var model = KnownModels.MiraboxN4E;

        for (var key = 0; key < model.KeyCount; key++)
        {
            Assert.Contains(model.Describe(new ControlEvent(ControlKind.Key, key, InputAction.Down, 0, 0)), labels);
        }

        for (var zone = 0; zone < model.ZoneCount; zone++)
        {
            Assert.Contains($"zone {zone + 1}", labels);
        }

        for (var knob = 0; knob < model.KnobCount; knob++)
        {
            Assert.Contains($"knob {knob + 1}", labels);
        }
    }

    [Fact]
    public void Acknowledgement_reports_without_a_control_are_not_inputs()
    {
        var transport = new FakeTransport();
        using var device = Connect(transport);
        var events = new List<ControlEvent>();
        var unknown = new List<byte[]>();
        device.Input += events.Add;
        device.UnknownInput += unknown.Add;

        transport.Receive(Report(0, 0));
        transport.Receive(new byte[5]);
        transport.Receive(Report(0xEE, 1));

        Assert.Empty(events);
        Assert.Single(unknown);
    }
}
