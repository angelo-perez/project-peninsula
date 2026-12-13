using Peninsula.Core.Platform;

namespace Peninsula.Core.Pomodoro;

/// <summary>An alert sound for platforms without one: stays silent (the island still shows the alert).</summary>
public sealed class NullAlertSound : IAlertSound
{
    public void Play(AlertKind kind)
    {
    }
}
