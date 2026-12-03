namespace ReN4.Device.Transport;

public sealed record HidDeviceInfo(
    ushort VendorId,
    ushort ProductId,
    ushort UsagePage,
    ushort Usage,
    string? Manufacturer,
    string? Product,
    string? SerialNumber,
    int VersionNumber,
    string? Transport,
    long LocationId,
    int MaxInputReportSize,
    int MaxOutputReportSize,
    int MaxFeatureReportSize)
{
    public string UsbId => $"{VendorId:x4}:{ProductId:x4}";
}

public delegate void InputReportHandler(ReadOnlySpan<byte> report);

/// <summary>One open HID interface. Implementations exist per operating system.</summary>
public interface IHidTransport : IDisposable
{
    HidDeviceInfo Info { get; }

    /// <summary>Sends an output report with report id 0. <paramref name="payload"/> excludes the report-id byte.</summary>
    void WriteOutput(ReadOnlySpan<byte> payload);

    /// <summary>Reads a feature report. Returns the number of bytes read, or -1 if the device refused.</summary>
    int GetFeatureReport(byte reportId, Span<byte> buffer);

    /// <summary>Raised on a background thread. The span is only valid during the call.</summary>
    event InputReportHandler? InputReport;

    /// <summary>Raised once when the device is unplugged.</summary>
    event Action? Removed;
}

public sealed class HidException(string message, int code = 0) : IOException(message)
{
    public int Code { get; } = code;
}
