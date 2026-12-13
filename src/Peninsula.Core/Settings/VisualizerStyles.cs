namespace Peninsula.Core.Settings;

/// <summary>
/// The looks the player pill's audio visualizer can have. The ids match <c>ui/src/widgets/visualizer.ts</c>;
/// the UI draws them, Core only remembers which one the user picked.
/// </summary>
public static class VisualizerStyles
{
    public const string Default = "framed";

    public static IReadOnlyList<string> All { get; } = ["framed", "sunburst", "segments", "breathing", "blob", "dots"];

    public static bool IsKnown(string? id) => id is not null && All.Contains(id, StringComparer.Ordinal);

    /// <summary>The id itself when it is known, otherwise the default.</summary>
    public static string OrDefault(string? id) => IsKnown(id) ? id! : Default;
}
