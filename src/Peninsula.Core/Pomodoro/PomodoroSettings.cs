namespace Peninsula.Core.Pomodoro;

/// <summary>Pomodoro preferences, stored inside <c>settings.json</c> under <c>pomodoro</c>.</summary>
public sealed record PomodoroSettings
{
    public const int MinWorkMinutes = 1;
    public const int MaxWorkMinutes = 180;
    public const int MinBreakMinutes = 1;
    public const int MaxBreakMinutes = 60;

    /// <summary>Length of a focus period.</summary>
    public int WorkMinutes { get; init; } = 25;

    /// <summary>Length of a break.</summary>
    public int BreakMinutes { get; init; } = 5;

    /// <summary>Start the next period by itself when one ends. When off, the timer waits for Start.</summary>
    public bool AutoStartNext { get; init; }

    /// <summary>Play a chime when a period ends.</summary>
    public bool Sound { get; init; } = true;

    /// <summary>Returns a copy with the lengths kept inside their limits.</summary>
    public PomodoroSettings Normalized() => this with
    {
        WorkMinutes = Math.Clamp(WorkMinutes, MinWorkMinutes, MaxWorkMinutes),
        BreakMinutes = Math.Clamp(BreakMinutes, MinBreakMinutes, MaxBreakMinutes),
    };
}
