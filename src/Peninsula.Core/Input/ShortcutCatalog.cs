using Peninsula.Core.Widgets;

namespace Peninsula.Core.Input;

/// <summary>One thing a shortcut can do. <paramref name="Default"/> is null for actions that start unbound.</summary>
public sealed record ShortcutAction(string Id, string Name, HotkeyBinding? Default);

/// <summary>
/// The actions a shortcut can trigger, with stable ids that settings and the UI use. Only hide/show and expand/collapse have a
/// default combination; everything else starts unbound so Peninsula takes no key away from another app without a choice.
/// </summary>
public static class ShortcutCatalog
{
    public const string ToggleVisibility = "toggleVisibility";
    public const string ToggleExpanded = "toggleExpanded";
    public const string NextPage = "nextPage";
    public const string PreviousPage = "previousPage";
    public const string PomodoroToggle = "pomodoroToggle";

    /// <summary>Ids of the "jump to a widget's page" actions look like <c>open:pomodoro</c>.</summary>
    public const string OpenPrefix = "open:";

    public static IReadOnlyList<ShortcutAction> All { get; } =
    [
        new(ToggleVisibility, "Hide or show the island", HotkeyBinding.Default),
        new(ToggleExpanded, "Expand or collapse the island", new HotkeyBinding(HotkeyModifiers.Windows | HotkeyModifiers.Alt, "O")),
        new(NextPage, "Next page", null),
        new(PreviousPage, "Previous page", null),
        new(PomodoroToggle, "Start or pause the timer", null),
        .. WidgetCatalog.All.Select(widget => new ShortcutAction(OpenPrefix + widget.Id, $"Open {widget.DisplayName}", null)),
    ];

    public static bool IsKnown(string id) => Find(id) is not null;

    public static ShortcutAction? Find(string id) =>
        All.FirstOrDefault(action => string.Equals(action.Id, id, StringComparison.Ordinal));

    /// <summary>The widget id of an <c>open:</c> action, or null for any other action.</summary>
    public static string? WidgetOf(string actionId) =>
        actionId.StartsWith(OpenPrefix, StringComparison.Ordinal) ? actionId[OpenPrefix.Length..] : null;
}
