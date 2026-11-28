namespace Peninsula.Core.Widgets;

/// <summary>Describes a widget that the island can show. The UI module with the same <see cref="Id"/> renders it.</summary>
/// <param name="Id">Stable identifier, also the key used in settings and in ui/src/widgets.</param>
/// <param name="DisplayName">Human-readable name for the settings screen.</param>
/// <param name="DefaultEnabled">Whether new installs start with the widget turned on.</param>
public sealed record WidgetDescriptor(string Id, string DisplayName, bool DefaultEnabled = true);
