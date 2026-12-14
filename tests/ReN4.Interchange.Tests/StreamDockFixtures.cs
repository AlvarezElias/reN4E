using System.Text;
using ReN4.Core.Model;
using ReN4.Core.Storage;
using ReN4.Interchange.StreamDock;

namespace ReN4.Interchange.Tests;

/// <summary>Invented StreamDock profiles built from docs/formato-streamdock.md. All ids and paths are fictitious.</summary>
internal static class Sd
{
    public const string Device = "20GBA9901";

    /// <summary>Device type (<c>DeviceUUID</c>) of the N4 family; the default of every fixture.</summary>
    public const string N4e = "MBox-N4E";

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

    public static string Manifest(string name, string actions, string[]? pages = null, string model = Device, string extra = "",
        string deviceType = N4e) =>
        $$"""
        { "Name": "{{name}}", "Version": "1.0", "DeviceModel": "{{model}}",
          "DeviceUUID": "{{deviceType}}", "DeviceSerialNumber": "SERIE-0000",
          "AppIdentifier": "", "AppIdentifier0": "", "AppIdentifier1": "", "AppIdentifier2": "",
          "Pages": { "Current": "PAG-1", "Pages": [{{string.Join(",", (pages ?? []).Select(p => $"\"{p}\""))}}] },
          "Actions": {{actions}} {{extra}} }
        """;

    /// <summary>Creates <c>parent/uuid.sdProfile</c> with a manifest and returns its path.</summary>
    public static string Profile(string parent, string uuid, string name, string actions, string[]? pages = null,
        string model = Device, string extra = "", string deviceType = N4e)
    {
        var dir = Path.Combine(parent, uuid + ".sdProfile");
        Directory.CreateDirectory(Path.Combine(dir, "Images"));
        File.WriteAllText(Path.Combine(dir, "manifest.json"), Manifest(name, actions, pages, model, extra, deviceType));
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

    /// <summary>One action per coordinate, each with a distinct title so tests can tell where it went.</summary>
    public static string Grid(int columns, int rows) =>
        Actions(Enumerable.Range(0, rows).SelectMany(y => Enumerable.Range(0, columns)
            .Select(x => ($"{x},{y}", Act("system.website", """{ "path": "https://example.org" }""", title: $"K{x}-{y}")))).ToArray());

    /// <summary>The page folder of a profile that sits inside <c>profiles/</c> (so the page list can name it).</summary>
    public static string[] PageList(string profileUuid, params string[] others) =>
        [profileUuid + ".sdProfile", .. others.Select(o => o + ".sdProfile")];
}

internal sealed class SdRun : IDisposable
{
    private readonly TempDir _source = new();
    private readonly TempDir _target = new();
    private readonly bool _dataLayout;

    /// <param name="dataLayout">
    /// Lay the source out like StreamDock's data folder: the profiles go in <c>&lt;data&gt;/profiles</c>, so <c>plugins</c>,
    /// <c>config</c> and <c>images</c> can sit next to them and the importer finds them.
    /// </param>
    public SdRun(bool dataLayout = false)
    {
        _dataLayout = dataLayout;
        if (dataLayout) Directory.CreateDirectory(Path.Combine(_source.Path, "profiles"));
    }

    public string Source => _dataLayout ? Path.Combine(_source.Path, "profiles") : _source.Path;

    /// <summary>The fake StreamDock data folder (only meaningful with the data layout).</summary>
    public string Data => _source.Path;
    public string Target => _target.Path;
    public DiskProfileFileStore Store => new(_target.Path);
    public StreamDockImportResult Result { get; private set; } = null!;

    /// <summary>Imports with the real StreamDock.app folder switched off, so no test depends on (or reads) what is installed.</summary>
    public static StreamDockImportOptions Hermetic(StreamDockImportOptions? options = null)
    {
        options ??= new StreamDockImportOptions();
        return options.AppResourcesPath == StreamDockImportOptions.DefaultAppResourcesPath
            ? options with { AppResourcesPath = null }
            : options;
    }

    public async Task<StreamDockImportResult> ImportAsync(string? path = null, StreamDockImportOptions? options = null)
    {
        Result = await StreamDockImporter.ImportAsync(path ?? Source, Store, Hermetic(options));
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

/// <summary>Fake plugin folders (<c>*.sdPlugin</c>), as they sit in StreamDock.app and in the data folder.</summary>
internal static class SdPlugins
{
    /// <summary>Creates <c>&lt;root&gt;/plugins/&lt;name&gt;.sdPlugin</c> with a manifest and the given files.</summary>
    public static string Create(string root, string name, string actionsJson, params (string Relative, byte[] Bytes)[] files)
    {
        var dir = Path.Combine(root, "plugins", name + ".sdPlugin");
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "manifest.json"), $$"""{ "Name": "Complemento inventado", "Actions": {{actionsJson}} }""");
        foreach (var (relative, bytes) in files)
        {
            var path = Path.Combine(dir, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, bytes);
        }

        return dir;
    }

    /// <summary>An action with the name its manifest gives it.</summary>
    public static string Named(string kind, string name) =>
        $$"""{ "UUID": "com.hotspot.streamdock.{{kind}}", "Name": "{{name}}", "States": [ { "Image": "Images/x/default" } ] }""";

    public static string Action(string kind, params string[] stateImages) =>
        $$"""{ "UUID": "com.hotspot.streamdock.{{kind}}", "Name": "{{kind}}", "States": [ {{string.Join(", ", stateImages.Select(i => $$"""{ "Image": "{{i}}" }"""))}} ] }""";
}
