namespace Peninsula.Core.Audio;

/// <summary>
/// Scales each band against its own recent peak, so quiet music and loud music both use the full height of the
/// bars. With a fixed loudness range a quiet track barely moves the bars and a loud, heavily compressed one
/// pins them near the top. Each band adapts separately, so a strong bass band does not flatten the treble.
/// <para>The reference peak rises instantly with the music and falls slowly (a few seconds), so a loud passage
/// does not make the bars collapse the moment it ends. A minimum reference stops silence and hiss from being
/// blown up into movement.</para>
/// </summary>
public sealed class BandAutoGain
{
    private readonly double[] _peaks;
    private readonly double _decaySeconds;
    private readonly double _minimumReference;

    /// <param name="bands">Number of bands.</param>
    /// <param name="decaySeconds">Time constant for the reference peak to fall (larger adapts more slowly).</param>
    /// <param name="minimumReference">
    /// The smallest peak ever used as the reference, on the 0..1 scale of the input. A band that never gets above
    /// it is lifted by at most <c>1 / minimumReference</c>.
    /// </param>
    public BandAutoGain(int bands, double decaySeconds = 6, double minimumReference = 0.3)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(bands, 1);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(decaySeconds);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(minimumReference);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(minimumReference, 1);
        _peaks = new double[bands];
        _decaySeconds = decaySeconds;
        _minimumReference = minimumReference;
    }

    /// <summary>Rescales <paramref name="levels"/> (each 0..1) in place. <paramref name="elapsedSeconds"/> is the time since the last call.</summary>
    public void Apply(Span<float> levels, double elapsedSeconds)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(levels.Length, _peaks.Length);

        var decay = Math.Exp(-Math.Max(0, elapsedSeconds) / _decaySeconds);
        for (var i = 0; i < _peaks.Length; i++)
        {
            var level = Math.Clamp(levels[i], 0f, 1f);
            _peaks[i] = Math.Max(level, _peaks[i] * decay);
            levels[i] = (float)Math.Clamp(level / Math.Max(_peaks[i], _minimumReference), 0, 1);
        }
    }

    public void Reset() => Array.Clear(_peaks);
}
