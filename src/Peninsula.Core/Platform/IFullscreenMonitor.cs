namespace Peninsula.Core.Platform;

/// <summary>Reports when another app (a game, a video, a presentation) takes over the whole screen.</summary>
public interface IFullscreenMonitor : IDisposable
{
    bool IsFullscreenAppActive { get; }

    /// <summary>The <see cref="MonitorInfo.Id"/> of the screen that app covers, or null when it cannot be told.</summary>
    string? FullscreenMonitorId { get; }

    /// <summary>Raised when a fullscreen app appears, leaves or moves to another screen; the value says whether one is active.</summary>
    event EventHandler<bool>? FullscreenChanged;

    void Start();
}
