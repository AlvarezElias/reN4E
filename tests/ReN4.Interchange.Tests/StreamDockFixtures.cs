using System.Text;
using ReN4.Core.Model;
using ReN4.Core.Storage;
using ReN4.Interchange.StreamDock;

namespace ReN4.Interchange.Tests;

/// <summary>Invented StreamDock profiles built from docs/formato-streamdock.md. All ids and paths are fictitious.</summary>
internal static class Sd
{
    public const string Device = "20GBA9901";

    public static string Act(string kind, string settings = "{}", string controller = "Keypad", string? image = "a.png",
        string title = "Título", string extra = "", bool plugin = false)
    {
        var uuid = plugin ? $"com.mirabox.streamdock.{kind}" : $"com.hotspot.streamdock.{kind}";
        var state = image is null
            ? $$"""{ "Title": "{{title}}" }"""
            : $$"""{ "Image": "{{image}}", "Title": "{{title}}", "TitleColor": "#ffffff", "FontSize": 12, "TitleAlignment": "bottom", "ShowTitle": true }""";
        return $$"""
            { "UUID": "{{uuid}}", "ActionID": "id-ficticio", "Name": "Accion", "Controller": "{{controller}}", "State": 0,
              "States": [ {{state}} ], "Settings": {{settings}} {{extra}} }
            """;
    }

    public static string Actions(params (string Coordinate, string Action)[] items) =>
        "{ " + string.Join(", ", items.Select(i => $"\"{i.Coordinate}\": {i.Action}")) + " }";

    public static string Manifest(string name, string actions, string[]? pages = null, string model = Device, string extra = "") =>
        $$"""
        { "Name": "{{name}}", "Version": "1.0", "DeviceModel": "{{model}}",
          "DeviceUUID": "DISPOSITIVO-FICTICIO", "DeviceSerialNumber": "SERIE-0000",
          "AppIdentifier": "", "AppIdentifier0": "", "AppIdentifier1": "", "AppIdentifier2": "",
          "Pages": { "Current": "PAG-1", "Pages": [{{string.Join(",", (pages ?? []).Select(p => $"\"{p}\""))}}] },
          "Actions": {{actions}} {{extra}} }
        """;

    /// <summary>Creates <c>parent/uuid.sdProfile</c> with a manifest and returns its path.</summary>
    public static string Profile(string parent, string uuid, string name, string actions, string[]? pages = null,
        string model = Device, string extra = "")
    {
        var dir = Path.Combine(parent, uuid + ".sdProfile");
        Directory.CreateDirectory(Path.Combine(dir, "Images"));
        File.WriteAllText(Path.Combine(dir, "manifest.json"), Manifest(name, actions, pages, model, extra));
        File.WriteAllText(Path.Combine(dir, "manifest.json.A.bak"), "{}");
        return dir;
    }

    public static string Page(string profileDir, string uuid, string actions)
    {
        var dir = Path.Combine(profileDir, "profiles", uuid + ".sdProfile");
        Directory.CreateDirectory(Path.Combine(dir, "Images"));
        File.WriteAllText(Path.Combine(dir, "manifest.json"), Manifest("pagina", actions));
        return dir;
    }

    public static void Image(string dir, string name, byte[]? bytes = null) =>
        File.WriteAllBytes(Path.Combine(dir, "Images", name), bytes ?? Samples.Png);

    public static string Hotkey(int code, bool cmd = false, bool shift = false, bool ctrl = false, bool option = false) =>
        $$"""{ "KeyCmd": {{cmd.ToString().ToLowerInvariant()}}, "KeyCtrl": {{ctrl.ToString().ToLowerInvariant()}}, "KeyOption": {{option.ToString().ToLowerInvariant()}}, "KeyShift": {{shift.ToString().ToLowerInvariant()}}, "NativeCode": -1, "VKeyCode": {{code}}, "QTKeyCode": -1, "KeyModifiers": 65536 }""";

    public static string Hotkey(int vkey, int native) =>
        $$"""{ "KeyCmd": false, "KeyCtrl": false, "KeyOption": false, "KeyShift": false, "NativeCode": {{native}}, "VKeyCode": {{vkey}}, "QTKeyCode": -1, "KeyModifiers": 65536 }""";

    public static string EmptyHotkey() => Hotkey(-1, -1);

    /// <summary>One key action per coordinate, each with a distinct title so tests can tell where it went.</summary>
    public static string Grid(int columns, int rows) =>
        Actions(Enumerable.Range(0, rows).SelectMany(y => Enumerable.Range(0, columns)
            .Select(x => ($"{x},{y}", Act("system.website", """{ "path": "https://example.org" }""", title: $"K{x}-{y}")))).ToArray());
}

internal sealed class SdRun : IDisposable
{
    private readonly TempDir _source = new();
    private readonly TempDir _target = new();

    public string Source => _source.Path;
    public string Target => _target.Path;
    public DiskProfileFileStore Store => new(_target.Path);
    public StreamDockImportResult Result { get; private set; } = null!;

    public async Task<StreamDockImportResult> ImportAsync(string? path = null, StreamDockImportOptions? options = null)
    {
        Result = await StreamDockImporter.ImportAsync(path ?? Source, Store, options);
        return Result;
    }

    public ReN4.Core.Model.Profile Load(string id) => Samples.Load(Target, id);

    public KeySpec Key(string profileId, string key, int page = 0) => Load(profileId).Pages[page].Keys![key];

    public ActionReportEntry Entry(string sourceType) => Result.Actions.Single(a => a.SourceType.EndsWith(sourceType, StringComparison.Ordinal));

    public void Dispose()
    {
        _source.Dispose();
        _target.Dispose();
    }
}
