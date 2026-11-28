using Peninsula.Core.Widgets;

namespace Peninsula.Core.Settings;

/// <summary>User preferences, stored locally as JSON. Nothing here ever leaves the machine.</summary>
public sealed record AppSettings
{
    /// <summary>Ordered list of enabled widget ids. Disabled widgets are simply absent.</summary>
    public IReadOnlyList<string> EnabledWidgets { get; init; } = WidgetCatalog.DefaultOrder;

    public bool StartWithWindows { get; init; }

    /// <summary>Tuck the island into the screen edge while a fullscreen app or game is running.</summary>
    public bool HideOnFullscreen { get; init; } = true;

    /// <summary>Returns a copy with unknown or duplicate widget ids removed, preserving order.</summary>
    public AppSettings Normalized() => this with
    {
        EnabledWidgets = [.. EnabledWidgets.Where(WidgetCatalog.IsKnown).Distinct(StringComparer.Ordinal)],
    };
}
