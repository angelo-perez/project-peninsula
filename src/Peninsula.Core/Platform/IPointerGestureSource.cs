namespace Peninsula.Core.Platform;

/// <summary>
/// Watches global mouse clicks so the click-through island can react to a deliberate gesture
/// (middle click) without ever blocking ordinary clicks. See <see cref="Input.IslandPointerFilter"/>.
/// </summary>
public interface IPointerGestureSource : IDisposable
{
    /// <summary>True while the island accepts real clicks (expanded); enables outside-click dismissal.</summary>
    bool IsInteractive { get; set; }

    /// <summary>The user middle-clicked the island.</summary>
    event EventHandler? ToggleRequested;

    /// <summary>The user clicked somewhere else while the island was interactive.</summary>
    event EventHandler? DismissRequested;

    void Start();
}
