using System.Runtime.InteropServices;
using Peninsula.Core.Platform;

namespace Peninsula.Platform.Windows;

/// <summary>
/// Detects fullscreen apps by polling <c>SHQueryUserNotificationState</c>, the same signal Windows
/// uses to decide whether to suppress toasts. Polling once a second keeps idle cost negligible.
/// </summary>
public sealed partial class WindowsFullscreenMonitor(TimeSpan? pollInterval = null) : IFullscreenMonitor
{
    // QUERY_USER_NOTIFICATION_STATE values that mean "something owns the whole screen".
    private const int QunsBusy = 2;
    private const int QunsRunningD3dFullScreen = 3;
    private const int QunsPresentationMode = 4;
    private const uint NearestMonitor = 2; // MONITOR_DEFAULTTONEAREST

    private readonly TimeSpan _interval = pollInterval ?? TimeSpan.FromSeconds(1);
    private readonly CancellationTokenSource _cts = new();
    private Task? _loop;
    private volatile bool _active;
    private volatile string? _monitorId;

    public bool IsFullscreenAppActive => _active;

    public string? FullscreenMonitorId => _monitorId;

    public event EventHandler<bool>? FullscreenChanged;

    public void Start() => _loop ??= Task.Run(PollAsync);

    public void Dispose()
    {
        _cts.Cancel();
        try
        {
            _loop?.Wait(TimeSpan.FromSeconds(2));
        }
        catch (AggregateException)
        {
            // Cancellation during shutdown is expected.
        }

        _cts.Dispose();
    }

    private async Task PollAsync()
    {
        using var timer = new PeriodicTimer(_interval);
        try
        {
            do
            {
                var active = QueryFullscreen();
                var monitorId = active ? CoveredMonitorId() ?? _monitorId : null;
                if (active != _active || monitorId != _monitorId)
                {
                    _active = active;
                    _monitorId = monitorId;
                    FullscreenChanged?.Invoke(this, active);
                }
            }
            while (await timer.WaitForNextTickAsync(_cts.Token).ConfigureAwait(false));
        }
        catch (OperationCanceledException)
        {
            // Normal shutdown.
        }
    }

    private static bool QueryFullscreen() =>
        SHQueryUserNotificationState(out var state) == 0
        && state is QunsBusy or QunsRunningD3dFullScreen or QunsPresentationMode;

    /// <summary>
    /// The screen the foreground window covers completely, or null when it covers none: after a click on another screen the
    /// foreground window is no longer the fullscreen one, and the last known screen still stands.
    /// </summary>
    private static string? CoveredMonitorId()
    {
        var window = GetForegroundWindow();
        if (window == 0 || !GetWindowRect(window, out var bounds))
        {
            return null;
        }

        var monitor = MonitorFromWindow(window, NearestMonitor);
        var info = new MonitorInfo { Size = (uint)Marshal.SizeOf<MonitorInfo>() };
        if (!GetMonitorInfo(monitor, ref info))
        {
            return null;
        }

        var screen = info.Monitor;
        var covers = bounds.Left <= screen.Left && bounds.Top <= screen.Top
            && bounds.Right >= screen.Right && bounds.Bottom >= screen.Bottom;
        return covers ? WindowsMonitorProvider.IdOf(monitor) : null;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        public uint Size;
        public Rect Monitor;
        public Rect Work;
        public uint Flags;
    }

    [LibraryImport("shell32.dll")]
    private static partial int SHQueryUserNotificationState(out int state);

    [LibraryImport("user32.dll")]
    private static partial nint GetForegroundWindow();

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetWindowRect(nint window, out Rect rect);

    [LibraryImport("user32.dll")]
    private static partial nint MonitorFromWindow(nint window, uint flags);

    [LibraryImport("user32.dll", EntryPoint = "GetMonitorInfoW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetMonitorInfo(nint monitor, ref MonitorInfo info);
}
