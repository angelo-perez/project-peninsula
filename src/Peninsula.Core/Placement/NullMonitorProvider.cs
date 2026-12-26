using Peninsula.Core.Platform;

namespace Peninsula.Core.Placement;

/// <summary>For hosts that cannot list screens: there is nothing to choose and the window stays where the host puts it.</summary>
public sealed class NullMonitorProvider : IMonitorProvider
{
    public IReadOnlyList<MonitorInfo> GetMonitors() => [];
}
