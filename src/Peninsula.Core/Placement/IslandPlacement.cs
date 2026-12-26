namespace Peninsula.Core.Placement;

/// <summary>
/// The slot the island is locked to: a screen edge, a position along it, and a screen. No pixels are stored, so a change of
/// resolution or scaling cannot strand the island. The values are strings so that a hand-edited or newer settings file with an
/// unknown value is repaired instead of failing to load.
/// </summary>
public sealed record IslandPlacement
{
    public const string Top = "top";
    public const string Bottom = "bottom";
    public const string Start = "start";
    public const string Center = "center";
    public const string End = "end";

    /// <summary>The edges that are built. <c>left</c> and <c>right</c> are reserved for the upright pill.</summary>
    public static IReadOnlyList<string> Edges { get; } = [Top, Bottom];

    /// <summary>Positions along an edge, from left to right.</summary>
    public static IReadOnlyList<string> Alignments { get; } = [Start, Center, End];

    public string Edge { get; init; } = Top;

    public string Align { get; init; } = Center;

    /// <summary>The <see cref="Platform.MonitorInfo.Id"/> of the chosen screen; null follows the primary screen.</summary>
    public string? Monitor { get; init; }

    public IslandPlacement Normalized() => this with
    {
        Edge = Edges.Contains(Edge, StringComparer.Ordinal) ? Edge : Top,
        Align = Alignments.Contains(Align, StringComparer.Ordinal) ? Align : Center,
        Monitor = string.IsNullOrWhiteSpace(Monitor) ? null : Monitor,
    };
}
