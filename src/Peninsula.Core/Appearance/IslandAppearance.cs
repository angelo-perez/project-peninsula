namespace Peninsula.Core.Appearance;

/// <summary>
/// How the island looks. The values are strings so that a hand-edited or newer settings file with an unknown value is
/// repaired instead of failing to load. The page draws the looks (the <c>data-look</c> rules in <c>styles.css</c>); the host
/// only needs them for where the window goes and for the drag outlines.
/// </summary>
public sealed record IslandAppearance
{
    public const string Capsule = "capsule";
    public const string Notch = "notch";
    public const string Rounded = "rounded";

    public static IReadOnlyList<string> Looks { get; } = [Capsule, Notch, Rounded];

    public string Look { get; init; } = Capsule;

    public IslandAppearance Normalized() => this with
    {
        Look = Looks.Contains(Look, StringComparer.Ordinal) ? Look : Capsule,
    };

    /// <summary>A notch is joined to the top or bottom edge of the screen; the other looks float a little way off it.</summary>
    public bool JoinsEdge() => Look == Notch;

    /// <summary>The roundest a corner of the closed island gets, in DIPs. Keep in step with <c>styles.css</c>.</summary>
    public double CornerRadius() => Look switch
    {
        Rounded => 10,
        Notch => 16,
        _ => 24,
    };
}
