namespace Peninsula.Core.Audio;

/// <summary>
/// Turns a short run of mono audio samples into a handful of 0..1 band levels for the island's equalizer
/// bars: Hann window, FFT, log-spaced bands (bass on the left, treble on the right), decibels mapped to a
/// range that looks right for music. Pure and platform-neutral; the OS-specific source only supplies samples.
/// </summary>
public sealed class SpectrumAnalyzer
{
    /// <summary>Quietest level that still shows a bar (dBFS). Anything below is zero.</summary>
    private const double FloorDb = -72;

    /// <summary>Level that fills a bar completely (dBFS).</summary>
    private const double CeilingDb = -22;

    private readonly int _fftSize;
    private readonly double _tiltDbPerBand;
    private readonly double[] _window;
    private readonly double[] _real;
    private readonly double[] _imaginary;
    private readonly (int Start, int End)[] _bands;

    /// <param name="sampleRate">Sample rate of the audio, in Hz.</param>
    /// <param name="bands">How many bars.</param>
    /// <param name="fftSize">Window length in samples; a power of two (2048 is about 43 ms at 48 kHz, fine enough to separate bass tones).</param>
    /// <param name="minHz">Lower edge of the first band.</param>
    /// <param name="maxHz">Upper edge of the last band (capped just under the Nyquist frequency).</param>
    /// <param name="tiltDbPerBand">
    /// Boost per band, because music carries far less energy at high frequencies and the treble bars would
    /// otherwise sit near zero.
    /// </param>
    public SpectrumAnalyzer(int sampleRate, int bands = 5, int fftSize = 2048, double minHz = 60, double maxHz = 14000, double tiltDbPerBand = 3)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(sampleRate, 8000);
        ArgumentOutOfRangeException.ThrowIfLessThan(bands, 1);
        if (fftSize < 64 || (fftSize & (fftSize - 1)) != 0)
        {
            throw new ArgumentException("fftSize must be a power of two, at least 64.", nameof(fftSize));
        }

        maxHz = Math.Min(maxHz, sampleRate / 2.0 * 0.98);
        if (minHz <= 0 || minHz >= maxHz)
        {
            throw new ArgumentException("minHz must be positive and below maxHz.", nameof(minHz));
        }

        BandCount = bands;
        _fftSize = fftSize;
        _tiltDbPerBand = tiltDbPerBand;
        _real = new double[fftSize];
        _imaginary = new double[fftSize];
        _window = new double[fftSize];
        for (var i = 0; i < fftSize; i++)
        {
            _window[i] = 0.5 - 0.5 * Math.Cos(2 * Math.PI * i / (fftSize - 1));
        }

        _bands = BuildBands(sampleRate, fftSize, bands, minHz, maxHz);
    }

    public int BandCount { get; }

    /// <summary>
    /// Analyses the most recent <c>fftSize</c> samples (older ones are ignored; a shorter run is treated as
    /// preceded by silence) and writes <see cref="BandCount"/> levels in 0..1 to <paramref name="levels"/>.
    /// Not thread-safe: call from one thread.
    /// </summary>
    public void Analyze(ReadOnlySpan<float> samples, Span<float> levels)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(levels.Length, BandCount);

        var used = Math.Min(samples.Length, _fftSize);
        var source = samples[^used..];
        var offset = _fftSize - used;
        for (var i = 0; i < _fftSize; i++)
        {
            var sample = i < offset ? 0.0 : source[i - offset];
            _real[i] = sample * _window[i];
            _imaginary[i] = 0;
        }

        Fft(_real, _imaginary);

        // A full-scale sine under a Hann window peaks at N/4 in the raw FFT; scale so it reads 0.5.
        var scale = 2.0 / _fftSize;
        for (var band = 0; band < BandCount; band++)
        {
            var (start, end) = _bands[band];
            var peak = 0.0;
            for (var bin = start; bin < end; bin++)
            {
                var magnitude = Math.Sqrt(_real[bin] * _real[bin] + _imaginary[bin] * _imaginary[bin]) * scale;
                if (magnitude > peak)
                {
                    peak = magnitude;
                }
            }

            var db = peak <= 1e-9 ? double.NegativeInfinity : 20 * Math.Log10(peak) + _tiltDbPerBand * band;
            levels[band] = (float)Math.Clamp((db - FloorDb) / (CeilingDb - FloorDb), 0, 1);
        }
    }

    /// <summary>Which band a frequency falls in, or -1 outside the analysed range. Useful for tests and tuning.</summary>
    public int BandOf(double hz, int sampleRate)
    {
        var bin = (int)Math.Round(hz * _fftSize / sampleRate);
        for (var band = 0; band < _bands.Length; band++)
        {
            if (bin >= _bands[band].Start && bin < _bands[band].End)
            {
                return band;
            }
        }

        return -1;
    }

    /// <summary>Log-spaced bands as FFT bin ranges; every band owns at least one bin and bands never overlap.</summary>
    private static (int Start, int End)[] BuildBands(int sampleRate, int fftSize, int bands, double minHz, double maxHz)
    {
        var resolution = (double)sampleRate / fftSize;
        var ratio = maxHz / minHz;
        var result = new (int, int)[bands];
        var previousEnd = 1; // bin 0 is DC
        var lastBin = fftSize / 2;

        for (var band = 0; band < bands; band++)
        {
            var upperHz = minHz * Math.Pow(ratio, (band + 1.0) / bands);
            var start = Math.Min(previousEnd, lastBin - 1);
            var end = Math.Min(lastBin, Math.Max(start + 1, (int)Math.Ceiling(upperHz / resolution)));
            result[band] = (start, end);
            previousEnd = end;
        }

        return result;
    }

    /// <summary>In-place iterative radix-2 FFT. The length must be a power of two.</summary>
    private static void Fft(double[] real, double[] imaginary)
    {
        var n = real.Length;

        for (int i = 1, j = 0; i < n; i++)
        {
            var bit = n >> 1;
            for (; (j & bit) != 0; bit >>= 1)
            {
                j ^= bit;
            }

            j ^= bit;
            if (i < j)
            {
                (real[i], real[j]) = (real[j], real[i]);
                (imaginary[i], imaginary[j]) = (imaginary[j], imaginary[i]);
            }
        }

        for (var length = 2; length <= n; length <<= 1)
        {
            var angle = -2 * Math.PI / length;
            var wReal = Math.Cos(angle);
            var wImaginary = Math.Sin(angle);
            for (var start = 0; start < n; start += length)
            {
                double uReal = 1, uImaginary = 0;
                for (var k = 0; k < length / 2; k++)
                {
                    var even = start + k;
                    var odd = even + length / 2;
                    var tReal = real[odd] * uReal - imaginary[odd] * uImaginary;
                    var tImaginary = real[odd] * uImaginary + imaginary[odd] * uReal;
                    real[odd] = real[even] - tReal;
                    imaginary[odd] = imaginary[even] - tImaginary;
                    real[even] += tReal;
                    imaginary[even] += tImaginary;
                    (uReal, uImaginary) = (uReal * wReal - uImaginary * wImaginary, uReal * wImaginary + uImaginary * wReal);
                }
            }
        }
    }
}
