using Peninsula.Core.Input;
using Peninsula.Core.Platform;

namespace Peninsula.Core.Placement;

/// <summary>
/// The geometry of a slot, in physical pixels. The island window is bigger than the pill (ADR-5), so the window goes flush
/// into the slot and the page aligns the pill to the same side of the window. That way a corner pill sits tight in its corner
/// and grows inward when it expands.
/// </summary>
public static class PlacementCalculator
{
    /// <summary>The gap to the screen edge, in device-independent pixels (scaled per screen).</summary>
    public const double MarginDip = 8;

    /// <summary>The chosen screen, or the primary one while the chosen one is unplugged. Null only when there is no screen at all.</summary>
    public static MonitorInfo? Resolve(IReadOnlyList<MonitorInfo> monitors, string? id)
    {
        ArgumentNullException.ThrowIfNull(monitors);
        return monitors.FirstOrDefault(monitor => string.Equals(monitor.Id, id, StringComparison.Ordinal))
            ?? monitors.FirstOrDefault(monitor => monitor.IsPrimary)
            ?? (monitors.Count > 0 ? monitors[0] : null);
    }

    /// <summary>Where the top-left corner of a window of this size goes, inside the screen's work area.</summary>
    public static (int X, int Y) WindowOrigin(MonitorInfo monitor, int width, int height, IslandPlacement placement)
    {
        ArgumentNullException.ThrowIfNull(monitor);
        ArgumentNullException.ThrowIfNull(placement);
        var area = monitor.WorkArea;
        var margin = (int)Math.Round(MarginDip * monitor.Scale);

        var x = placement.Align switch
        {
            IslandPlacement.Start => area.Left + margin,
            IslandPlacement.End => area.Right - margin - width,
            _ => area.Left + ((area.Right - area.Left - width) / 2),
        };
        var y = placement.Edge == IslandPlacement.Bottom ? area.Bottom - margin - height : area.Top + margin;
        return (x, y);
    }

    /// <summary>The rectangle of the pill inside the window, for hit testing the middle click.</summary>
    public static ScreenRect PillRect(ScreenRect window, int width, int height, IslandPlacement placement)
    {
        ArgumentNullException.ThrowIfNull(placement);
        var left = placement.Align switch
        {
            IslandPlacement.Start => window.Left,
            IslandPlacement.End => window.Right - width,
            _ => window.Left + ((window.Right - window.Left - width) / 2),
        };
        var top = placement.Edge == IslandPlacement.Bottom ? window.Bottom - height : window.Top;
        return new ScreenRect(left, top, left + width, top + height);
    }

    /// <summary>
    /// Whether a fullscreen app concerns the island: only one on the island's own screen does. When either screen is unknown the
    /// island tucks, as it always did.
    /// </summary>
    public static bool IsCoveredByFullscreen(bool active, string? fullscreenMonitorId, string? islandMonitorId) =>
        active && (fullscreenMonitorId is null || islandMonitorId is null
            || string.Equals(fullscreenMonitorId, islandMonitorId, StringComparison.Ordinal));
}
