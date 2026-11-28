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

    private readonly TimeSpan _interval = pollInterval ?? TimeSpan.FromSeconds(1);
    private readonly CancellationTokenSource _cts = new();
    private Task? _loop;
    private volatile bool _active;

    public bool IsFullscreenAppActive => _active;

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
                if (active != _active)
                {
                    _active = active;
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

    [LibraryImport("shell32.dll")]
    private static partial int SHQueryUserNotificationState(out int state);
}
