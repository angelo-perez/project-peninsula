namespace Peninsula.Core.Widgets;

/// <summary>
/// The widgets Peninsula ships with, in default order. Adding a widget means adding a descriptor
/// here and a matching module in ui/src/widgets. See docs/ROADMAP.md for what comes next.
/// </summary>
public static class WidgetCatalog
{
    public static IReadOnlyList<WidgetDescriptor> All { get; } =
    [
        new("clock", "Clock"),
        new("nowplaying", "Now Playing"),
        new("pomodoro", "Pomodoro", Since: 2),
    ];

    public static IReadOnlyList<string> DefaultOrder { get; } = [.. All.Where(w => w.DefaultEnabled).Select(w => w.Id)];

    public static bool IsKnown(string id) => All.Any(w => string.Equals(w.Id, id, StringComparison.Ordinal));
}
