namespace Peninsula.Core.Platform;

/// <summary>Which chime to play.</summary>
public enum AlertKind
{
    /// <summary>A focus period ended: time for a break.</summary>
    FocusEnded,

    /// <summary>A break ended: time to focus.</summary>
    BreakEnded,
}

/// <summary>
/// Plays the short sound that goes with an alert. Implementations must return at once (play in the background),
/// must never throw, and may be called from any thread.
/// </summary>
public interface IAlertSound
{
    void Play(AlertKind kind);
}
