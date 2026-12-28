namespace Peninsula.Core.Appearance;

/// <summary>
/// How the island looks and how big it is. The values are strings so that a hand-edited or newer settings file with an unknown value is
/// repaired instead of failing to load. The page draws the looks (the <c>data-look</c> rules in <c>styles.css</c>); the host
/// needs them for where the window goes, how big it is and for the drag outlines.
/// </summary>
public sealed record IslandAppearance
{
    public const string Capsule = "capsule";
    public const string Notch = "notch";
    public const string Rounded = "rounded";

    public const string Small = "small";
    public const string Normal = "normal";
    public const string Large = "large";

    public const string Full = "full";
    public const string Mini = "mini";
    public const string Circle = "circle";
    public const string Disc = "disc";
    public const string Wave = "wave";

    public static IReadOnlyList<string> Looks { get; } = [Capsule, Notch, Rounded];

    public static IReadOnlyList<string> Sizes { get; } = [Small, Normal, Large];

    public static IReadOnlyList<string> Pills { get; } = [Full, Mini, Circle, Disc, Wave];

    public string Look { get; init; } = Capsule;

    public string Size { get; init; } = Normal;

    /// <summary>
    /// The closed pill's layout: the full one, or one that shows less. Only the page needs it (it reports the pill's size to the host); it is here so that it
    /// is saved with the rest.
    /// </summary>
    public string Pill { get; init; } = Full;

    public IslandAppearance Normalized() => this with
    {
        Look = Looks.Contains(Look, StringComparer.Ordinal) ? Look : Capsule,
        Size = Sizes.Contains(Size, StringComparer.Ordinal) ? Size : Normal,
        Pill = Pills.Contains(Pill, StringComparer.Ordinal) ? Pill : Full,
    };

    /// <summary>A notch is joined to the top or bottom edge of the screen; the other looks float a little way off it.</summary>
    public bool JoinsEdge() => Look == Notch;

    /// <summary>How much the whole island is enlarged or shrunk; the host zooms the page by this much.</summary>
    public double Scale() => Size switch
    {
        Small => 0.85,
        Large => 1.2,
        _ => 1,
    };

    /// <summary>The roundest a corner of the closed island gets, in DIPs at normal size. Keep in step with <c>styles.css</c>.</summary>
    public double CornerRadius() => Look switch
    {
        Rounded => 10,
        Notch => 16,
        _ => 24,
    };
}
