namespace Peninsula.Core.Widgets;

/// <summary>
/// The widgets Peninsula ships with, in default order. The order is also the stacking order in the expanded island,
/// top to bottom. Adding a widget means adding a descriptor here and a matching module in ui/src/widgets.
/// See docs/ROADMAP.md for what comes next.
/// </summary>
public static class WidgetCatalog
{
    public static IReadOnlyList<WidgetDescriptor> All { get; } =
    [
        new("nowplaying", "Now Playing"),
        new("pomodoro", "Pomodoro", Since: 2),
        // Off until the user turns it on: it records what they copy (in memory only), so it must be their choice.
        new("clipboard", "Clipboard", DefaultEnabled: false, Since: 4),
        new("clock", "Clock", Locked: true),
    ];

    public static IReadOnlyList<string> DefaultOrder { get; } = [.. All.Where(w => w.DefaultEnabled).Select(w => w.Id)];

    /// <summary>
    /// The order the expanded island stacked its widgets in before the order became the user's choice (settings
    /// version 3): it was fixed per widget, whatever the settings listed.
    /// </summary>
    private static readonly string[] LegacyStack = ["nowplaying", "pomodoro", "clock"];

    /// <summary>Where <paramref name="id"/> sat in the legacy stack; widgets it did not know come after those it did.</summary>
    internal static int LegacyStackPosition(string id)
    {
        var at = Array.IndexOf(LegacyStack, id);
        return at >= 0 ? at : int.MaxValue;
    }

    public static bool IsKnown(string id) => All.Any(w => string.Equals(w.Id, id, StringComparison.Ordinal));
}
