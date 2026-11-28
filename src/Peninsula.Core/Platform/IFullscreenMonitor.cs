namespace Peninsula.Core.Platform;

/// <summary>Reports when another app (a game, a video, a presentation) takes over the whole screen.</summary>
public interface IFullscreenMonitor : IDisposable
{
    bool IsFullscreenAppActive { get; }

    event EventHandler<bool>? FullscreenChanged;

    void Start();
}
