using Peninsula.Core.Input;

namespace Peninsula.Core.Platform;

/// <summary>
/// Watches global mouse input so the click-through island can react to a deliberate gesture
/// (middle click or middle drag) without ever blocking ordinary clicks. See <see cref="IslandPointerFilter"/>.
/// </summary>
public interface IPointerGestureSource : IDisposable
{
    /// <summary>True while the island accepts real clicks (expanded); enables outside-click dismissal.</summary>
    bool IsInteractive { get; set; }

    /// <summary>The user middle-clicked the island.</summary>
    event EventHandler? ToggleRequested;

    /// <summary>The user clicked somewhere else while the island was interactive.</summary>
    event EventHandler? DismissRequested;

    /// <summary>The user started dragging the island with the middle button; the value is where the press happened.</summary>
    event EventHandler<ScreenPoint>? DragStarted;

    /// <summary>The pointer moved during a drag. Handlers must return quickly.</summary>
    event EventHandler<ScreenPoint>? DragMoved;

    /// <summary>The user let go; the value is where.</summary>
    event EventHandler<ScreenPoint>? DragEnded;

    void Start();
}
