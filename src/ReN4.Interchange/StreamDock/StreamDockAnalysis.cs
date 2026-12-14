namespace ReN4.Interchange.StreamDock;

/// <summary>A profile found in a StreamDock folder, with what the editor needs to let the user choose.</summary>
/// <param name="SourceId">The <c>.sdProfile</c> folder name without the extension: what <c>StreamDockImportOptions.SourceIds</c> takes.</param>
/// <param name="DeviceType">The <c>DeviceUUID</c> of the root manifest, trimmed (the device type, not a serial number).</param>
/// <param name="DeviceName">Readable name of the device type, for example "K1 Pro".</param>
/// <param name="Pages">Pages of the profile, the root one included.</param>
/// <param name="Keys">Keys that have an action (page indicators do not count).</param>
/// <param name="Knobs">Knobs that have an action.</param>
/// <param name="Apps">Apps that activate the profile.</param>
/// <param name="AssignedToN4E">StreamDock has this profile assigned to a device of the N4 family.</param>
public sealed record StreamDockCandidate(
    string SourceId,
    string Name,
    string DeviceType,
    string DeviceName,
    bool IsN4Family,
    int Pages,
    int Keys,
    int Knobs,
    IReadOnlyList<string> Apps,
    bool AssignedToN4E);

public sealed record StreamDockAnalysis(
    bool Success,
    IReadOnlyList<StreamDockCandidate> Candidates,
    IReadOnlyList<ReportMessage> Messages);
