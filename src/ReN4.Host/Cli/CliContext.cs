using ReN4.Core.Runtime;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using ReN4.Device.Platform.MacOS;
using ReN4.Platform.MacOS;

namespace ReN4.Host.Cli;

/// <summary>Opens a URL in the user's browser. Replaceable so tests never open anything.</summary>
public interface IBrowserLauncher
{
    bool TryOpen(string url);
}

/// <summary>What <c>ren4 doctor</c> asks of the machine. Replaceable so tests never touch the device.</summary>
public interface IDoctorEnvironment
{
    bool IsPortFree(int port);

    /// <summary>Descriptions of the N4E's HID interfaces, found by enumeration only (never opened).</summary>
    IReadOnlyList<string> FindDeviceInterfaces();

    /// <summary>Names of running processes that look like the official StreamDock software.</summary>
    IReadOnlyList<string> FindStreamDockProcesses();

    /// <summary>
    /// Reads the macOS permissions and tools ren4 needs. Only reads: it never asks for a permission or shows a macOS prompt.
    /// Null when it cannot be checked (not macOS).
    /// </summary>
    PermissionsReportResult? CheckPermissions();
}

public sealed class SystemBrowserLauncher : IBrowserLauncher
{
    public bool TryOpen(string url)
    {
        if (!OperatingSystem.IsMacOS())
        {
            return false;
        }

        try
        {
            var info = new ProcessStartInfo("/usr/bin/open") { UseShellExecute = false };
            info.ArgumentList.Add(url);
            using var process = Process.Start(info);
            return process is not null;
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            return false;
        }
    }
}

public sealed class SystemDoctorEnvironment : IDoctorEnvironment
{
    private const ushort VendorId = 0x6603;
    private const ushort ProductId = 0x1007;

    public bool IsPortFree(int port)
    {
        try
        {
            var listener = new TcpListener(IPAddress.Loopback, port);
            listener.Start();
            listener.Stop();
            return true;
        }
        catch (SocketException)
        {
            return false;
        }
    }

    public IReadOnlyList<string> FindDeviceInterfaces()
    {
        if (!OperatingSystem.IsMacOS())
        {
            return [];
        }

        return MacHid.Enumerate(VendorId, ProductId)
            .Select(i => $"{i.Product ?? "MiraBox N4E"} (página de uso 0x{i.UsagePage:X4})")
            .ToList();
    }

    public PermissionsReportResult? CheckPermissions() =>
        OperatingSystem.IsMacOS() ? new PermissionsReport().Create() : null;

    public IReadOnlyList<string> FindStreamDockProcesses()
    {
        var names = new List<string>();
        foreach (var process in Process.GetProcesses())
        {
            using (process)
            {
                if (process.ProcessName.Contains("StreamDock", StringComparison.OrdinalIgnoreCase)
                    || process.ProcessName.Contains("HotSpot", StringComparison.OrdinalIgnoreCase))
                {
                    names.Add(process.ProcessName);
                }
            }
        }

        return names.Distinct().Order().ToList();
    }
}

/// <summary>Everything the commands touch from outside, so tests can substitute it.</summary>
public sealed class CliContext
{
    internal Service.MenuBar? Menu { get; init; }
    public required TextWriter Out { get; init; }
    public required TextWriter Error { get; init; }
    public Func<string, string?> GetEnvironmentVariable { get; init; } = Environment.GetEnvironmentVariable;
    public IBrowserLauncher Browser { get; init; } = new SystemBrowserLauncher();
    public IDoctorEnvironment Doctor { get; init; } = new SystemDoctorEnvironment();
    public TimeProvider Clock { get; init; } = TimeProvider.System;
    public Service.IServiceEnvironment Service { get; init; } = new Service.SystemServiceEnvironment();

    /// <summary>
    /// <c>StreamDock.app/Contents/Resources</c> for importing StreamDock profiles. Null uses the default location;
    /// tests point it at an empty folder so they never read what is installed.
    /// </summary>
    public string? StreamDockAppResources { get; init; }

    /// <summary>Cancelling it stops <c>ren4 run</c>.</summary>
    public CancellationToken Shutdown { get; init; }

    /// <summary>Lets the caller adjust the host that <c>ren4 run</c> starts (for example the runtime factory).</summary>
    public Func<HostOptions, HostOptions>? ConfigureHost { get; init; }

    /// <summary>
    /// Creates the runtime that drives the real N4E for <c>ren4 run</c>. Only <c>Program</c> sets it;
    /// without it (tests, <c>--offline</c>) the host runs without the device.
    /// </summary>
    public Func<HostServices, IDeckRuntime>? DeviceRuntime { get; init; }
}
