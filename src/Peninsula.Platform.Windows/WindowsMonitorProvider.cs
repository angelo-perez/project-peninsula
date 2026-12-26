using System.Globalization;
using System.Runtime.InteropServices;
using Peninsula.Core.Input;
using Peninsula.Core.Platform;

namespace Peninsula.Platform.Windows;

/// <summary>
/// Lists the screens in physical pixels (the app is per-monitor DPI aware, see app.manifest). A screen is identified by its
/// device interface name, which follows the physical monitor; the <c>\\.\DISPLAY1</c> names are handed out again after
/// docking or a restart.
/// </summary>
public sealed unsafe partial class WindowsMonitorProvider : IMonitorProvider
{
    private const uint MonitorInfoPrimary = 1;
    private const uint GetDeviceInterfaceName = 1;
    private const int EffectiveDpi = 0;

    public IReadOnlyList<MonitorInfo> GetMonitors()
    {
        var handles = new List<nint>();
        EnumDisplayMonitors(0, 0, (monitor, _, _, _) =>
        {
            handles.Add(monitor);
            return 1;
        }, 0);

        var result = new List<MonitorInfo>(handles.Count);
        foreach (var handle in handles)
        {
            if (Describe(handle) is { } monitor)
            {
                result.Add(monitor);
            }
        }

        return result;
    }

    /// <summary>The id of the screen behind a Windows monitor handle, or null when it cannot be read.</summary>
    internal static string? IdOf(nint monitor) => Describe(monitor)?.Id;

    private static MonitorInfo? Describe(nint handle)
    {
        var info = new MonitorInfoEx { Size = (uint)sizeof(MonitorInfoEx) };
        if (!GetMonitorInfo(handle, &info))
        {
            return null;
        }

        var device = new string(info.Device);
        var id = device;
        var display = new DisplayDevice { Size = (uint)sizeof(DisplayDevice) };
        if (EnumDisplayDevices(device, 0, &display, GetDeviceInterfaceName) && new string(display.DeviceId) is { Length: > 0 } path)
        {
            id = path;
        }

        var scale = GetDpiForMonitor(handle, EffectiveDpi, out var dpi, out _) == 0 && dpi > 0 ? dpi / 96.0 : 1.0;
        var number = device[(device.TrimEnd("0123456789".ToCharArray()).Length)..];
        var name = string.Create(CultureInfo.InvariantCulture, $"Display {(number.Length > 0 ? number : "1")}");

        return new MonitorInfo(
            id, name, info.Monitor.ToScreenRect(), info.Work.ToScreenRect(), scale, (info.Flags & MonitorInfoPrimary) != 0);
    }

    private delegate int MonitorCallback(nint monitor, nint deviceContext, nint rect, nint data);

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;

        public readonly ScreenRect ToScreenRect() => new(Left, Top, Right, Bottom);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfoEx
    {
        public uint Size;
        public Rect Monitor;
        public Rect Work;
        public uint Flags;
        public fixed char Device[32];
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DisplayDevice
    {
        public uint Size;
        public fixed char DeviceName[32];
        public fixed char DeviceString[128];
        public uint StateFlags;
        public fixed char DeviceId[128];
        public fixed char DeviceKey[128];
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool EnumDisplayMonitors(nint deviceContext, nint clip, MonitorCallback callback, nint data);

    [LibraryImport("user32.dll", EntryPoint = "GetMonitorInfoW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetMonitorInfo(nint monitor, MonitorInfoEx* info);

    [LibraryImport("user32.dll", EntryPoint = "EnumDisplayDevicesW", StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool EnumDisplayDevices(string device, uint index, DisplayDevice* display, uint flags);

    [LibraryImport("shcore.dll")]
    private static partial int GetDpiForMonitor(nint monitor, int type, out uint dpiX, out uint dpiY);
}
