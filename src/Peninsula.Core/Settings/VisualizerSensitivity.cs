namespace Peninsula.Core.Settings;

/// <summary>
/// How lively the audio visualizer is, as one number the user can set (<c>visualizerSensitivity</c>). 1 is the
/// default; higher makes the bars react harder to beats (and sit lower between them), lower makes them calmer and
/// fuller. It is the exponent of the contrast curve in <see cref="Audio.BandAutoGain"/>, doubled.
/// </summary>
public static class VisualizerSensitivity
{
    public const double Default = 1;
    public const double Min = 0.5;
    public const double Max = 2;

    /// <summary>The value itself, limited to <see cref="Min"/> to <see cref="Max"/>; anything that is not a finite number gives the default.</summary>
    public static double Clamp(double value) => double.IsFinite(value) ? Math.Clamp(value, Min, Max) : Default;

    /// <summary>The auto-gain contrast exponent for a sensitivity: 1 (linear, calm) at the lowest, 4 (very punchy) at the highest.</summary>
    public static double ContrastFor(double sensitivity) => Clamp(sensitivity) * 2;
}
