namespace Peninsula.Core.Platform;

/// <summary>
/// Supplies a live spectrum of what the machine is playing, as a few 0..1 band levels (bass first), for the
/// island's equalizer. The Windows implementation listens to the default output device (loopback). Nothing is
/// recorded or stored: levels are computed from short windows of samples and the samples are dropped.
/// </summary>
public interface ISpectrumSource : IDisposable
{
    /// <summary>False when this platform has no implementation; the UI then uses a plain animation.</summary>
    bool IsSupported { get; }

    /// <summary>Number of bands in each <see cref="Frame"/>.</summary>
    int BandCount { get; }

    /// <summary>About 30 frames per second while running, on a background thread.</summary>
    event EventHandler<float[]>? Frame;

    /// <summary>Capture could not be kept alive (for example the audio device is unavailable). It has stopped.</summary>
    event EventHandler? Failed;

    /// <summary>Begins capturing. Safe to call when already running.</summary>
    void StartCapture();

    /// <summary>Stops capturing and releases the device. Safe to call when already stopped.</summary>
    void StopCapture();

    /// <summary>
    /// The contrast of the levels (see <c>BandAutoGain</c>): higher makes the bars react harder to beats. May be
    /// called at any time, also while running. Sources that do not shape their levels can ignore it.
    /// </summary>
    void SetContrast(double contrast)
    {
    }
}
