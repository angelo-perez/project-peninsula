using Peninsula.Core.Platform;
using Peninsula.Core.Settings;

namespace Peninsula.Core.Audio;

/// <summary>
/// Decides when the spectrum source may listen. It runs only while all of these hold: the UI is showing bars
/// that need it, the island window is visible, and the user has not turned the visualizer off. Anything else
/// stops capture, so the idle cost is zero and the audio is not touched while nobody can see the result.
/// Thread-safe: the bridge, the window and the source's own thread all call into it.
/// </summary>
public sealed class SpectrumController : IDisposable
{
    private readonly ISpectrumSource _source;
    private readonly Lock _gate = new();
    private readonly Lock _control = new();
    private bool _wanted;
    private bool _visible = true;
    private bool _enabled = true;
    private bool _failed;
    private bool _running;
    private bool _lastAvailable;

    public SpectrumController(ISpectrumSource source)
    {
        ArgumentNullException.ThrowIfNull(source);
        _source = source;
        _lastAvailable = Available;
        _source.Frame += OnFrame;
        _source.Failed += OnFailed;
    }

    /// <summary>Forwarded from the source while running.</summary>
    public event EventHandler<float[]>? Frame;

    /// <summary>Raised when <see cref="Available"/> changes (capture failed, or the setting changed).</summary>
    public event EventHandler<bool>? AvailabilityChanged;

    /// <summary>
    /// Whether real bars can be shown: supported, switched on, and not failed. When false the UI animates
    /// the bars without audio instead.
    /// </summary>
    public bool Available
    {
        get
        {
            lock (_gate)
            {
                return _source.IsSupported && _enabled && !_failed;
            }
        }
    }

    public bool IsRunning
    {
        get
        {
            lock (_gate)
            {
                return _running;
            }
        }
    }

    /// <summary>The UI starts or stops needing the spectrum. Asking again after a failure retries.</summary>
    public void SetWanted(bool wanted)
    {
        lock (_gate)
        {
            if (wanted && !_wanted)
            {
                _failed = false;
            }

            _wanted = wanted;
        }

        Reevaluate();
    }

    /// <summary>The island window was hidden or shown.</summary>
    public void SetHostVisible(bool visible)
    {
        lock (_gate)
        {
            _visible = visible;
        }

        Reevaluate();
    }

    /// <summary>The user's <c>audioVisualizer</c> setting.</summary>
    public void SetEnabled(bool enabled)
    {
        lock (_gate)
        {
            _enabled = enabled;
        }

        Reevaluate();
    }

    /// <summary>The user's <c>visualizerSensitivity</c> setting: passed to the source as its contrast.</summary>
    public void SetSensitivity(double sensitivity) => _source.SetContrast(VisualizerSensitivity.ContrastFor(sensitivity));

    public void Dispose()
    {
        _source.Frame -= OnFrame;
        _source.Failed -= OnFailed;
        lock (_gate)
        {
            _wanted = false;
        }

        Reevaluate();
    }

    /// <summary>
    /// Starts or stops the source to match the current conditions. Start and Stop run under <c>_control</c> (so
    /// they never interleave) but outside <c>_gate</c>: the source's own thread takes <c>_gate</c> to deliver
    /// frames, and Stop may wait for that thread.
    /// </summary>
    private void Reevaluate()
    {
        bool available;
        lock (_control)
        {
            var start = false;
            var stop = false;
            lock (_gate)
            {
                var shouldRun = _wanted && _visible && _enabled && !_failed && _source.IsSupported;
                if (shouldRun != _running)
                {
                    _running = shouldRun;
                    start = shouldRun;
                    stop = !shouldRun;
                }

                available = _source.IsSupported && _enabled && !_failed;
            }

            if (start)
            {
                _source.StartCapture();
            }
            else if (stop)
            {
                _source.StopCapture();
            }
        }

        NotifyAvailability(available);
    }

    private void NotifyAvailability(bool available)
    {
        lock (_gate)
        {
            if (available == _lastAvailable)
            {
                return;
            }

            _lastAvailable = available;
        }

        AvailabilityChanged?.Invoke(this, available);
    }

    private void OnFrame(object? sender, float[] bands)
    {
        lock (_gate)
        {
            if (!_running)
            {
                return; // a late frame from a source that was just stopped
            }
        }

        Frame?.Invoke(this, bands);
    }

    private void OnFailed(object? sender, EventArgs e)
    {
        lock (_gate)
        {
            _failed = true;
        }

        Reevaluate();
    }
}
