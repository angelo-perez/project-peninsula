using Peninsula.Core.Platform;

namespace Peninsula.Core.Placement;

/// <summary>
/// Holds the slot the island is in. The host moves the window and tells the page when <see cref="Changed"/> fires, which it
/// also does when screens are plugged in or out. May be raised on any thread.
/// </summary>
public sealed class PlacementService(IMonitorProvider monitors)
{
    private readonly IMonitorProvider _monitors = monitors ?? throw new ArgumentNullException(nameof(monitors));
    private volatile IslandPlacement _current = new();

    public event EventHandler? Changed;

    public IslandPlacement Current => _current;

    public IReadOnlyList<MonitorInfo> Monitors => _monitors.GetMonitors();

    /// <summary>The screen the island is on right now (see <see cref="PlacementCalculator.Resolve"/>).</summary>
    public MonitorInfo? Monitor => PlacementCalculator.Resolve(Monitors, Current.Monitor);

    public void Apply(IslandPlacement? placement)
    {
        var next = (placement ?? new IslandPlacement()).Normalized();
        if (next == _current)
        {
            return;
        }

        _current = next;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>The screens changed: whoever shows them or places the window should look again.</summary>
    public void RefreshMonitors() => Changed?.Invoke(this, EventArgs.Empty);
}
