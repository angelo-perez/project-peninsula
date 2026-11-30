namespace Peninsula.Core.Audio;

/// <summary>
/// Smooths band levels over time so the bars rise quickly with the music and fall back gently, instead of
/// flickering. Time based, so the look does not depend on how often frames arrive.
/// </summary>
public sealed class BandSmoother
{
    private readonly float[] _values;
    private readonly double _attackSeconds;
    private readonly double _releaseSeconds;

    /// <param name="bands">Number of bands.</param>
    /// <param name="attackSeconds">Time constant when a level rises (small is snappy).</param>
    /// <param name="releaseSeconds">Time constant when a level falls (larger is a softer fall).</param>
    public BandSmoother(int bands, double attackSeconds = 0.025, double releaseSeconds = 0.16)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(bands, 1);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(attackSeconds);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(releaseSeconds);
        _values = new float[bands];
        _attackSeconds = attackSeconds;
        _releaseSeconds = releaseSeconds;
    }

    /// <summary>Moves each stored level toward <paramref name="target"/> for <paramref name="elapsedSeconds"/> and writes the result.</summary>
    public void Update(ReadOnlySpan<float> target, double elapsedSeconds, Span<float> output)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(target.Length, _values.Length);
        ArgumentOutOfRangeException.ThrowIfLessThan(output.Length, _values.Length);

        var elapsed = Math.Max(0, elapsedSeconds);
        for (var i = 0; i < _values.Length; i++)
        {
            var current = _values[i];
            var goal = Math.Clamp(target[i], 0f, 1f);
            var tau = goal > current ? _attackSeconds : _releaseSeconds;
            current += (float)((goal - current) * (1 - Math.Exp(-elapsed / tau)));
            _values[i] = current;
            output[i] = current;
        }
    }

    public void Reset() => Array.Clear(_values);
}
