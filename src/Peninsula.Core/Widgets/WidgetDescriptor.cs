namespace Peninsula.Core.Widgets;

/// <summary>Describes a widget that the island can show. The UI module with the same <see cref="Id"/> renders it.</summary>
/// <param name="Id">Stable identifier, also the key used in settings and in ui/src/widgets.</param>
/// <param name="DisplayName">Human-readable name for the settings screen.</param>
/// <param name="DefaultEnabled">Whether new installs start with the widget turned on.</param>
/// <param name="Since">
/// The settings version that introduced the widget (see <c>AppSettings.CurrentVersion</c>). A settings file older
/// than that gets the widget added once, so existing installs discover it.
/// </param>
/// <param name="Locked">
/// The widget cannot be turned off (the clock: it is what the compact pill shows when nothing else is active).
/// Settings that lack a locked widget get it added back.
/// </param>
public sealed record WidgetDescriptor(
    string Id,
    string DisplayName,
    bool DefaultEnabled = true,
    int Since = 1,
    bool Locked = false);
