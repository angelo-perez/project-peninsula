using Peninsula.Core.Input;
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

    /// <summary>
    /// Drive the player pill's equalizer bars from the audio the machine is playing (system output loopback,
    /// computed locally, never recorded or sent). When off, the bars use a plain animation.
    /// </summary>
    public bool AudioVisualizer { get; init; } = true;

    /// <summary>Global shortcut that hides and shows the island, for example <c>Win+Alt+P</c>.</summary>
    public string ToggleHotkey { get; init; } = HotkeyBinding.Default.ToString();

    /// <summary>
    /// Returns a copy with unknown or duplicate widget ids removed (order preserved) and an
    /// unparseable hotkey replaced by the default.
    /// </summary>
    public AppSettings Normalized() => this with
    {
        EnabledWidgets = [.. EnabledWidgets.Where(WidgetCatalog.IsKnown).Distinct(StringComparer.Ordinal)],
        ToggleHotkey = HotkeyBinding.TryParse(ToggleHotkey, out var hotkey)
            ? hotkey.ToString()
            : HotkeyBinding.Default.ToString(),
    };
}
