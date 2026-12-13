namespace Peninsula.Core.Audio;

/// <summary>
/// Scales each band against its own recent peak, so quiet music and loud music both use the full height of the
/// bars. With a fixed loudness range a quiet track barely moves the bars and a loud, heavily compressed one
/// pins them near the top. Each band adapts separately, so a strong bass band does not flatten the treble.
/// <para>The reference peak rises instantly with the music and falls slowly (a few seconds), so a loud passage
/// does not make the bars collapse the moment it ends. A minimum reference stops silence and hiss from being
/// blown up into movement.</para>
/// <para>Scaling against the peak alone leaves most of the music at 70 to 90 percent of the bar, so the bars
/// barely move. A contrast curve (the scaled level raised to a power above 1) keeps a steady signal at full height
/// and the peaks at full height, but lets everything between them fall away, so beats and dynamics show.</para>
/// </summary>
public sealed class BandAutoGain
{
    private readonly double[] _peaks;
    private readonly double _decaySeconds;
    private readonly double _minimumReference;
    private double _contrast;

    /// <param name="bands">Number of bands.</param>
    /// <param name="decaySeconds">Time constant for the reference peak to fall (larger adapts more slowly).</param>
    /// <param name="minimumReference">
    /// The smallest peak ever used as the reference, on the 0..1 scale of the input. A band that never gets above
    /// it is lifted by at most <c>1 / minimumReference</c>.
    /// </param>
    /// <param name="contrast">
    /// Exponent applied to the scaled level: 1 is linear, 2 makes half of the peak read as a quarter. Larger values
    /// make the bars livelier and more dependent on the beat.
    /// </param>
    public BandAutoGain(int bands, double decaySeconds = 4, double minimumReference = 0.3, double contrast = 2)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(bands, 1);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(decaySeconds);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(minimumReference);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(minimumReference, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(contrast, 1);
        _peaks = new double[bands];
        _decaySeconds = decaySeconds;
        _minimumReference = minimumReference;
        _contrast = contrast;
    }

    /// <summary>The contrast exponent (at least 1). Can be changed while running, from another thread.</summary>
    public double Contrast
    {
        get => Volatile.Read(ref _contrast);
        set
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1);
            Volatile.Write(ref _contrast, value);
        }
    }

    /// <summary>Rescales <paramref name="levels"/> (each 0..1) in place. <paramref name="elapsedSeconds"/> is the time since the last call.</summary>
    public void Apply(Span<float> levels, double elapsedSeconds)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(levels.Length, _peaks.Length);

        var contrast = Contrast;
        var decay = Math.Exp(-Math.Max(0, elapsedSeconds) / _decaySeconds);
        for (var i = 0; i < _peaks.Length; i++)
        {
            var level = Math.Clamp(levels[i], 0f, 1f);
            _peaks[i] = Math.Max(level, _peaks[i] * decay);
            var scaled = Math.Clamp(level / Math.Max(_peaks[i], _minimumReference), 0, 1);
            levels[i] = (float)Math.Pow(scaled, contrast);
        }
    }

    public void Reset() => Array.Clear(_peaks);
}
