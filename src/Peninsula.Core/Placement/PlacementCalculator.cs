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

    /// <summary>
    /// Where the top-left corner of a window of this size goes, inside the screen's work area. A <paramref name="flush"/>
    /// island (the notch) touches the top or bottom edge; its gap to the sides stays.
    /// </summary>
    public static (int X, int Y) WindowOrigin(MonitorInfo monitor, int width, int height, IslandPlacement placement, bool flush = false)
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
        var gap = flush ? 0 : margin;
        var y = placement.Edge == IslandPlacement.Bottom ? area.Bottom - gap - height : area.Top + gap;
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
    /// The window origin that leaves the pill exactly where <paramref name="pill"/> is once the page draws it for
    /// <paramref name="placement"/>: the reverse of <see cref="PillRect"/>. Changing slot moves the pill inside its window, and
    /// the host shifts the window by this much first so that a glide starts from where the island is.
    /// </summary>
    public static (int X, int Y) OriginKeeping(ScreenRect pill, int width, int height, IslandPlacement placement)
    {
        ArgumentNullException.ThrowIfNull(placement);
        var x = placement.Align switch
        {
            IslandPlacement.Start => pill.Left,
            IslandPlacement.End => pill.Right - width,
            _ => pill.Left - ((width - (pill.Right - pill.Left)) / 2),
        };
        var y = placement.Edge == IslandPlacement.Bottom ? pill.Bottom - height : pill.Top;
        return (x, y);
    }

    /// <summary>
    /// The slot a drag ends in: on the screen under the pointer, the top or bottom half, and whichever of left, middle and right
    /// is closest (so the lines are a quarter of the way in from each side). Null only when there is no screen at all.
    /// </summary>
    public static IslandPlacement? Nearest(IReadOnlyList<MonitorInfo> monitors, ScreenPoint point)
    {
        ArgumentNullException.ThrowIfNull(monitors);
        if (monitors.Count == 0)
        {
            return null;
        }

        // The mouse hook can report a point just outside every screen while the pointer is pushed against an edge.
        var monitor = monitors.MinBy(candidate => DistanceSquared(candidate.Bounds, point))!;
        var area = monitor.WorkArea;
        var across = (double)(point.X - area.Left) / (area.Right - area.Left);
        return new IslandPlacement
        {
            Edge = point.Y < (area.Top + area.Bottom) / 2 ? IslandPlacement.Top : IslandPlacement.Bottom,
            Align = across < 0.25 ? IslandPlacement.Start : across > 0.75 ? IslandPlacement.End : IslandPlacement.Center,

            // The primary screen means "wherever the primary is", so it keeps working when docking swaps it.
            Monitor = monitor.IsPrimary ? null : monitor.Id,
        };
    }

    private static long DistanceSquared(ScreenRect screen, ScreenPoint point)
    {
        long dx = Math.Max(Math.Max(screen.Left - point.X, point.X - (screen.Right - 1)), 0);
        long dy = Math.Max(Math.Max(screen.Top - point.Y, point.Y - (screen.Bottom - 1)), 0);
        return (dx * dx) + (dy * dy);
    }

    /// <summary>
    /// Whether a fullscreen app concerns the island: only one on the island's own screen does. When either screen is unknown the
    /// island tucks, as it always did.
    /// </summary>
    public static bool IsCoveredByFullscreen(bool active, string? fullscreenMonitorId, string? islandMonitorId) =>
        active && (fullscreenMonitorId is null || islandMonitorId is null
            || string.Equals(fullscreenMonitorId, islandMonitorId, StringComparison.Ordinal));
}
