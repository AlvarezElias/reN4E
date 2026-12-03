using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using ReN4.Device.Transport;
using static ReN4.Device.Platform.MacOS.CoreFoundation;

namespace ReN4.Device.Platform.MacOS;

/// <summary>
/// HID access through IOKit directly, so macOS needs no native library besides the system frameworks.
/// Devices are opened without exclusive access and only the interface that is asked for is opened.
/// </summary>
[SupportedOSPlatform("macos")]
public static unsafe class MacHid
{
    private static readonly Lock ManagerLock = new();
    private static nint _manager;

    /// <summary>Lists every HID interface with the given ids. Null matches any id.</summary>
    public static IReadOnlyList<HidDeviceInfo> Enumerate(ushort? vendorId = null, ushort? productId = null)
    {
        var result = new List<HidDeviceInfo>();
        WithDevices(vendorId, productId, device =>
        {
            result.Add(ReadInfo(device));
            return false;
        });
        return result.OrderBy(i => i.LocationId).ThenBy(i => i.UsagePage).ToList();
    }

    /// <summary>Opens the interface described by <paramref name="info"/>.</summary>
    public static IHidTransport Open(HidDeviceInfo info)
    {
        nint match = 0;
        WithDevices(info.VendorId, info.ProductId, device =>
        {
            var candidate = ReadInfo(device);
            if (candidate.UsagePage != info.UsagePage || candidate.Usage != info.Usage || candidate.LocationId != info.LocationId)
                return false;
            match = CFRetain(device);
            return true;
        });

        if (match == 0)
            throw new HidException($"{info.UsbId} (usage page 0x{info.UsagePage:x4}) is no longer connected.");
        return new MacHidTransport(match, ReadInfo(match));
    }

    private static void WithDevices(ushort? vendorId, ushort? productId, Func<nint, bool> visit)
    {
        lock (ManagerLock)
        {
            if (_manager == 0)
                _manager = IOKit.IOHIDManagerCreate(0, IOKit.OptionsNone);

            var matching = CFDictionaryCreateMutable(0, 0, TypeDictionaryKeyCallBacks, TypeDictionaryValueCallBacks);
            try
            {
                if (vendorId is { } vid)
                    SetNumber(matching, "VendorID", vid);
                if (productId is { } pid)
                    SetNumber(matching, "ProductID", pid);
                IOKit.IOHIDManagerSetDeviceMatching(_manager, matching);
            }
            finally
            {
                CFRelease(matching);
            }

            var set = IOKit.IOHIDManagerCopyDevices(_manager);
            if (set == 0)
                return;
            try
            {
                var count = (int)CFSetGetCount(set);
                var devices = new nint[count];
                fixed (nint* p = devices)
                    CFSetGetValues(set, p);
                foreach (var device in devices)
                {
                    if (visit(device))
                        return;
                }
            }
            finally
            {
                CFRelease(set);
            }
        }
    }

    private static void SetNumber(nint dictionary, string key, long value)
    {
        var cfKey = CreateString(key);
        var cfValue = CreateNumber(value);
        CFDictionarySetValue(dictionary, cfKey, cfValue);
        CFRelease(cfKey);
        CFRelease(cfValue);
    }

    internal static nint Property(nint device, string key)
    {
        var cfKey = CreateString(key);
        try
        {
            return IOKit.IOHIDDeviceGetProperty(device, cfKey);
        }
        finally
        {
            CFRelease(cfKey);
        }
    }

    private static HidDeviceInfo ReadInfo(nint device)
    {
        long Number(string key) => ReadNumber(Property(device, key)) ?? 0;
        string? Text(string key) => ReadString(Property(device, key));

        return new HidDeviceInfo(
            VendorId: (ushort)Number("VendorID"),
            ProductId: (ushort)Number("ProductID"),
            UsagePage: (ushort)Number("PrimaryUsagePage"),
            Usage: (ushort)Number("PrimaryUsage"),
            Manufacturer: Text("Manufacturer"),
            Product: Text("Product"),
            SerialNumber: Text("SerialNumber"),
            VersionNumber: (int)Number("VersionNumber"),
            Transport: Text("Transport"),
            LocationId: Number("LocationID"),
            MaxInputReportSize: (int)Number("MaxInputReportSize"),
            MaxOutputReportSize: (int)Number("MaxOutputReportSize"),
            MaxFeatureReportSize: (int)Number("MaxFeatureReportSize"));
    }
}

[SupportedOSPlatform("macos")]
internal sealed unsafe class MacHidTransport : IHidTransport
{
    private readonly nint _device;
    private readonly GCHandle _self;
    private readonly byte* _inputBuffer;
    private readonly int _inputBufferSize;
    private readonly Thread _loopThread;
    private readonly ManualResetEventSlim _loopStarted = new();
    private readonly Lock _writeLock = new();
    private nint _runLoop;
    private volatile bool _closing;
    private int _removed;
    private int _disposed;

    public HidDeviceInfo Info { get; }
    public event InputReportHandler? InputReport;
    public event Action? Removed;

    internal MacHidTransport(nint retainedDevice, HidDeviceInfo info)
    {
        _device = retainedDevice;
        Info = info;

        var status = IOKit.IOHIDDeviceOpen(_device, IOKit.OptionsNone);
        if (status != 0)
        {
            CFRelease(_device);
            throw new HidException($"Cannot open {info.UsbId}: {IOKit.Describe(status)}.", status);
        }

        _inputBufferSize = info.MaxInputReportSize > 0 ? info.MaxInputReportSize : 1024;
        _inputBuffer = (byte*)NativeMemory.AllocZeroed((nuint)_inputBufferSize);
        _self = GCHandle.Alloc(this);

        _loopThread = new Thread(RunLoop) { IsBackground = true, Name = $"hid-{info.UsbId}" };
        _loopThread.Start();
        _loopStarted.Wait();
    }

    public void WriteOutput(ReadOnlySpan<byte> payload)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
        int status;
        lock (_writeLock)
        {
            fixed (byte* p = payload)
                status = IOKit.IOHIDDeviceSetReport(_device, IOKit.ReportTypeOutput, 0, p, payload.Length);
        }
        if (status != 0)
            throw new HidException($"Write to {Info.UsbId} failed: {IOKit.Describe(status)}.", status);
    }

    public int GetFeatureReport(byte reportId, Span<byte> buffer)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
        nint length = buffer.Length;
        int status;
        fixed (byte* p = buffer)
            status = IOKit.IOHIDDeviceGetReport(_device, IOKit.ReportTypeFeature, reportId, p, &length);
        return status == 0 ? (int)length : -1;
    }

    private void RunLoop()
    {
        _runLoop = CFRunLoopGetCurrent();
        var context = GCHandle.ToIntPtr(_self);
        IOKit.IOHIDDeviceRegisterInputReportCallback(_device, _inputBuffer, _inputBufferSize, &OnInputReport, context);
        IOKit.IOHIDDeviceRegisterRemovalCallback(_device, &OnRemoved, context);
        IOKit.IOHIDDeviceScheduleWithRunLoop(_device, _runLoop, RunLoopDefaultMode);
        _loopStarted.Set();

        while (!_closing)
            CFRunLoopRunInMode(RunLoopDefaultMode, 0.25, 0);

        IOKit.IOHIDDeviceRegisterInputReportCallback(_device, _inputBuffer, _inputBufferSize, null, 0);
        IOKit.IOHIDDeviceRegisterRemovalCallback(_device, null, 0);
        IOKit.IOHIDDeviceUnscheduleFromRunLoop(_device, _runLoop, RunLoopDefaultMode);
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnInputReport(nint context, int result, nint sender, int type, uint reportId, byte* report, nint length)
    {
        if (GCHandle.FromIntPtr(context).Target is not MacHidTransport self || self._closing)
            return;
        try
        {
            self.InputReport?.Invoke(new ReadOnlySpan<byte>(report, (int)length));
        }
        catch
        {
            // A handler must never unwind into IOKit; handlers report their own errors.
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnRemoved(nint context, int result, nint sender)
    {
        if (GCHandle.FromIntPtr(context).Target is not MacHidTransport self)
            return;
        if (Interlocked.Exchange(ref self._removed, 1) != 0)
            return;
        try
        {
            self.Removed?.Invoke();
        }
        catch
        {
            // See OnInputReport.
        }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
            return;

        _closing = true;
        if (_runLoop != 0)
            CFRunLoopStop(_runLoop);
        if (Thread.CurrentThread != _loopThread)
            _loopThread.Join(TimeSpan.FromSeconds(2));

        lock (_writeLock)
        {
            IOKit.IOHIDDeviceClose(_device, IOKit.OptionsNone);
            CFRelease(_device);
        }
        NativeMemory.Free(_inputBuffer);
        _self.Free();
        _loopStarted.Dispose();
    }
}
