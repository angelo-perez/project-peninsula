using Peninsula.Core.Appearance;
using Peninsula.Core.Input;
using Peninsula.Core.Placement;
using Peninsula.Core.Pomodoro;
using Peninsula.Core.Widgets;

namespace Peninsula.Core.Settings;

/// <summary>User preferences, stored locally as JSON. Nothing here ever leaves the machine.</summary>
public sealed record AppSettings
{
    /// <summary>
    /// The version of the settings layout. Version 2 added the Pomodoro widget; version 3 made the order of
    /// <see cref="EnabledWidgets"/> the order of the expanded island. A file without a version (written before this
    /// existed) counts as version 1; see <see cref="MigratedFrom"/>.
    /// </summary>
    public const int CurrentVersion = 3;

    public int SettingsVersion { get; init; } = CurrentVersion;

    /// <summary>
    /// Ordered list of enabled widget ids: top to bottom in the expanded island. Disabled widgets are simply
    /// absent. A locked widget (the clock) is always present.
    /// </summary>
    public IReadOnlyList<string> EnabledWidgets { get; init; } = WidgetCatalog.DefaultOrder;

    /// <summary>
    /// Widgets allowed to take over the compact pill while they have something to show (a playing track, a running
    /// timer). With two of them active the pill splits in two; with none the clock shows.
    /// </summary>
    public IReadOnlyList<string> CompactWidgets { get; init; } = ["nowplaying", "pomodoro"];

    public PomodoroSettings Pomodoro { get; init; } = new();

    public bool StartWithWindows { get; init; }

    /// <summary>Whether the welcome tour was finished or skipped. False, also for a file written before it existed, shows it once.</summary>
    public bool TourSeen { get; init; }

    /// <summary>Tuck the island into the screen edge while a fullscreen app or game is running.</summary>
    public bool HideOnFullscreen { get; init; } = true;

    /// <summary>
    /// Drive the player pill's equalizer bars from the audio the machine is playing (system output loopback,
    /// computed locally, never recorded or sent). When off, the bars use a plain animation.
    /// </summary>
    public bool AudioVisualizer { get; init; } = true;

    /// <summary>
    /// How strongly the visualizer reacts to the audio, <see cref="VisualizerSensitivity.Min"/> to
    /// <see cref="VisualizerSensitivity.Max"/> (1 is the default). Read when the player pill starts listening.
    /// </summary>
    public double VisualizerSensitivity { get; init; } = Settings.VisualizerSensitivity.Default; // `Settings.` because the property has the type's name

    /// <summary>Which look the visualizer has (see <see cref="VisualizerStyles"/>); unknown values fall back to the default.</summary>
    public string VisualizerStyle { get; init; } = VisualizerStyles.Default;

    /// <summary>
    /// Ask GitHub once a day whether a newer Peninsula release exists. Off by default: nothing is sent anywhere until
    /// the user turns this on (see <c>UpdateService</c>).
    /// </summary>
    public bool CheckForUpdates { get; init; }

    /// <summary>When the last update check finished (UTC), so a restart does not check again within a day.</summary>
    public DateTimeOffset? LastUpdateCheck { get; init; }

    /// <summary>
    /// The shortcuts the user changed, as action id to combination (for example <c>"toggleExpanded": "Win+Alt+O"</c>); an empty
    /// text means "no shortcut". An action that is not listed has its default (see <see cref="ShortcutCatalog"/>). Whether a
    /// combination is allowed is decided when it is registered (see <see cref="HotkeyPolicy"/>), so a hand-edited file can never
    /// stop the app from starting.
    /// </summary>
    public IReadOnlyDictionary<string, string> Shortcuts { get; init; } = new Dictionary<string, string>();

    /// <summary>The screen slot the island is locked to; the default is the top middle of the primary screen.</summary>
    public IslandPlacement Placement { get; init; } = new();

    /// <summary>How the island looks; the default is the capsule.</summary>
    public IslandAppearance Appearance { get; init; } = new();

    /// <summary>
    /// The hide/show shortcut as older versions saved it. Only read: <see cref="Normalized"/> moves it into
    /// <see cref="Shortcuts"/> and clears it, so it disappears from the file the next time settings are saved.
    /// </summary>
    public string? ToggleHotkey { get; init; }

    /// <summary>
    /// Returns a copy with unknown or duplicate widget ids removed (order preserved), locked widgets put back at the
    /// end if missing, and shortcuts reduced to the entries that differ from their defaults (unknown actions and
    /// unparseable combinations are dropped, so those actions have their defaults again).
    /// </summary>
    public AppSettings Normalized() => this with
    {
        EnabledWidgets = WithLockedWidgets(
            (EnabledWidgets ?? []).Where(WidgetCatalog.IsKnown).Distinct(StringComparer.Ordinal)),
        CompactWidgets = [.. (CompactWidgets ?? []).Where(WidgetCatalog.IsKnown).Distinct(StringComparer.Ordinal)],
        Pomodoro = (Pomodoro ?? new PomodoroSettings()).Normalized(),
        VisualizerStyle = VisualizerStyles.OrDefault(VisualizerStyle),
        VisualizerSensitivity = Settings.VisualizerSensitivity.Clamp(VisualizerSensitivity),
        Shortcuts = NormalizedShortcuts(),
        ToggleHotkey = null,
        Placement = (Placement ?? new IslandPlacement()).Normalized(),
        Appearance = (Appearance ?? new IslandAppearance()).Normalized(),
    };

    private Dictionary<string, string> NormalizedShortcuts()
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        var entries = new List<KeyValuePair<string, string>>(Shortcuts ?? new Dictionary<string, string>());
        if (ToggleHotkey is { } legacy && !entries.Exists(entry => entry.Key == ShortcutCatalog.ToggleVisibility))
        {
            entries.Add(new(ShortcutCatalog.ToggleVisibility, legacy));
        }

        foreach (var (id, text) in entries)
        {
            if (ShortcutCatalog.Find(id) is not { } action)
            {
                continue;
            }

            if (string.IsNullOrWhiteSpace(text))
            {
                if (action.Default is not null)
                {
                    result[id] = string.Empty; // explicitly unbound
                }
            }
            else if (HotkeyBinding.TryParse(text, out var binding) && binding != action.Default)
            {
                result[id] = binding.ToString();
            }
        }

        return result;
    }

    private static List<string> WithLockedWidgets(IEnumerable<string> ids)
    {
        var list = ids.ToList();
        list.AddRange(WidgetCatalog.All.Where(w => w.Locked && !list.Contains(w.Id, StringComparer.Ordinal)).Select(w => w.Id));
        return list;
    }

    /// <summary>
    /// Brings settings read from an older file up to date: widgets introduced after <paramref name="fromVersion"/>
    /// are added to the end of <see cref="EnabledWidgets"/> once, so an existing install finds them. A widget the
    /// user removes afterwards stays removed, because the version is now current. A file older than version 3 also
    /// has its list put in the order the expanded island used to stack the widgets in (it was fixed, whatever the
    /// list said), so an install looks the same as before and the order is the user's to change from then on.
    /// </summary>
    public AppSettings MigratedFrom(int fromVersion)
    {
        if (fromVersion >= CurrentVersion)
        {
            return this;
        }

        var enabled = EnabledWidgets ?? [];
        var added = WidgetCatalog.All
            .Where(w => w.DefaultEnabled && w.Since > fromVersion && !enabled.Contains(w.Id, StringComparer.Ordinal))
            .Select(w => w.Id);
        IEnumerable<string> ids = [.. enabled, .. added];

        if (fromVersion < 3)
        {
            ids = ids.Select((id, index) => (id, index))
                .OrderBy(item => WidgetCatalog.LegacyStackPosition(item.id))
                .ThenBy(item => item.index)
                .Select(item => item.id);
        }

        return this with { EnabledWidgets = [.. ids], SettingsVersion = CurrentVersion };
    }
}
