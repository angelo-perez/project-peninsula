using System.Diagnostics;
using System.Runtime.InteropServices;
using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;
using NAudio.Wave;
using Peninsula.Core.Audio;
using Peninsula.Core.Platform;

namespace Peninsula.Platform.Windows;

/// <summary>
/// A live spectrum of what the machine is playing, from WASAPI loopback on the default output device (the same
/// mechanism audio visualizers and recorders use; it needs no microphone permission). Samples go into a short
/// ring buffer, a timer analyses the latest window about 30 times a second, and the samples are never kept or
/// written anywhere. Capture only runs between <see cref="StartCapture"/> and <see cref="StopCapture"/>.
/// <para>WASAPI sends no packets while nothing plays, so the timer, not the packets, drives the output: bars
/// fall to zero in silence. Plugging in headphones (a default-device change) restarts capture on the new device.</para>
/// </summary>
public sealed class WindowsSpectrumSource : ISpectrumSource, IMMNotificationClient
{
    private const int Bands = 5;
    private const int FrameIntervalMs = 33;
    private const int WindowSamples = 2048;
    private const int RingSamples = 8192;
    private const int MaxRestarts = 3;

    /// <summary>No audio packet for this long means silence: feed zeros so the bars fall.</summary>
    private const long SilenceAfterMs = 120;

    private readonly Lock _sync = new();
    private readonly Lock _ringLock = new();
    private readonly float[] _ring = new float[RingSamples];
    private readonly float[] _window = new float[WindowSamples];
    private readonly float[] _target = new float[Bands];
    private readonly float[] _levels = new float[Bands];

    private WasapiLoopbackCapture? _capture;
    private MMDeviceEnumerator? _enumerator;
    private Timer? _timer;
    private SpectrumAnalyzer? _analyzer;
    private BandSmoother? _smoother;
    private BandAutoGain? _gain;
    private double _contrast = 2;
    private int _channels = 1;
    private bool _isFloat = true;
    private int _writeIndex;
    private int _filled;
    private long _lastDataMs;
    private long _lastTickTimestamp;
    private int _quietTicks;
    private int _restarts;
    private bool _running;
    private bool _disposed;

    public bool IsSupported => true;

    public int BandCount => Bands;

    public event EventHandler<float[]>? Frame;

    public event EventHandler? Failed;

    public void StartCapture()
    {
        lock (_sync)
        {
            if (_running || _disposed)
            {
                return;
            }

            _running = true;
            _restarts = 0;
            if (!OpenCapture())
            {
                return;
            }

            _enumerator ??= CreateEnumerator();
            _lastTickTimestamp = Stopwatch.GetTimestamp();
            _quietTicks = 0;
            _timer = new Timer(_ => Tick(), null, FrameIntervalMs, FrameIntervalMs);
        }
    }

    /// <summary>Applies at once when running, and to the next capture otherwise.</summary>
    public void SetContrast(double contrast)
    {
        contrast = Math.Max(1, contrast);
        Volatile.Write(ref _contrast, contrast);
        var gain = _gain;
        if (gain is not null)
        {
            gain.Contrast = contrast;
        }
    }

    public void StopCapture()
    {
        lock (_sync)
        {
            _running = false;
            DisposeTimer();
            CloseCapture();
            _smoother?.Reset();
            _gain?.Reset();
        }
    }

    public void Dispose()
    {
        lock (_sync)
        {
            _disposed = true;
            _running = false;
            DisposeTimer();
            CloseCapture();
        }

        if (_enumerator is not null)
        {
            try
            {
                _enumerator.UnregisterEndpointNotificationCallback(this);
            }
            catch (Exception ex) when (ex is COMException or InvalidOperationException)
            {
                Debug.WriteLine($"Could not unregister the audio device watcher: {ex.Message}");
            }

            _enumerator.Dispose();
            _enumerator = null;
        }
    }

    /// <summary>Opens loopback capture on the default output device. Call with <c>_sync</c> held.</summary>
    private bool OpenCapture()
    {
        try
        {
            var capture = new WasapiLoopbackCapture();
            var format = capture.WaveFormat;
            _isFloat = format.Encoding == WaveFormatEncoding.IeeeFloat
                       || (format.Encoding == WaveFormatEncoding.Extensible && format.BitsPerSample == 32);
            if (!_isFloat && format.BitsPerSample != 16)
            {
                capture.Dispose();
                throw new NotSupportedException($"Unsupported loopback format: {format}.");
            }

            _channels = Math.Max(1, format.Channels);
            _analyzer = new SpectrumAnalyzer(format.SampleRate, Bands, WindowSamples);
            _smoother = new BandSmoother(Bands);
            _gain = new BandAutoGain(Bands, contrast: Volatile.Read(ref _contrast));
            lock (_ringLock)
            {
                Array.Clear(_ring);
                _writeIndex = 0;
                _filled = 0;
            }

            _lastDataMs = Environment.TickCount64;
            capture.DataAvailable += OnData;
            capture.RecordingStopped += OnRecordingStopped;
            capture.StartRecording();
            _capture = capture;
            return true;
        }
        catch (Exception ex) when (ex is COMException or InvalidOperationException or NotSupportedException
                                       or ArgumentException or UnauthorizedAccessException)
        {
            Debug.WriteLine($"Could not start audio loopback: {ex.Message}");
            Fail();
            return false;
        }
    }

    private void CloseCapture()
    {
        var capture = _capture;
        _capture = null;
        if (capture is null)
        {
            return;
        }

        capture.DataAvailable -= OnData;
        capture.RecordingStopped -= OnRecordingStopped;
        try
        {
            capture.StopRecording();
        }
        catch (Exception ex) when (ex is COMException or InvalidOperationException)
        {
            Debug.WriteLine($"Stopping audio loopback failed: {ex.Message}");
        }

        capture.Dispose();
    }

    private void DisposeTimer()
    {
        _timer?.Dispose();
        _timer = null;
    }

    private MMDeviceEnumerator? CreateEnumerator()
    {
        try
        {
            var enumerator = new MMDeviceEnumerator();
            enumerator.RegisterEndpointNotificationCallback(this);
            return enumerator;
        }
        catch (Exception ex) when (ex is COMException or InvalidOperationException)
        {
            // Without it we only miss automatic switching when headphones are plugged in.
            Debug.WriteLine($"Could not watch audio devices: {ex.Message}");
            return null;
        }
    }

    /// <summary>Capture thread: fold the packet to mono and append it to the ring. Nothing else.</summary>
    private void OnData(object? sender, WaveInEventArgs e)
    {
        var channels = _channels;
        var bytesPerSample = _isFloat ? 4 : 2;
        var frames = e.BytesRecorded / (bytesPerSample * channels);
        if (frames <= 0)
        {
            return;
        }

        lock (_ringLock)
        {
            for (var frame = 0; frame < frames; frame++)
            {
                var sum = 0f;
                var baseOffset = frame * channels * bytesPerSample;
                for (var channel = 0; channel < channels; channel++)
                {
                    var offset = baseOffset + channel * bytesPerSample;
                    sum += _isFloat
                        ? BitConverter.ToSingle(e.Buffer, offset)
                        : BitConverter.ToInt16(e.Buffer, offset) / 32768f;
                }

                _ring[_writeIndex] = sum / channels;
                _writeIndex = (_writeIndex + 1) % RingSamples;
            }

            _filled = Math.Min(RingSamples, _filled + frames);
        }

        _lastDataMs = Environment.TickCount64;
    }

    /// <summary>Timer thread, about 30 times a second: analyse the latest window and publish a frame.</summary>
    private void Tick()
    {
        var analyzer = _analyzer;
        var smoother = _smoother;
        var gain = _gain;
        if (analyzer is null || smoother is null || gain is null || !_running)
        {
            return;
        }

        var now = Stopwatch.GetTimestamp();
        var elapsed = Stopwatch.GetElapsedTime(_lastTickTimestamp, now).TotalSeconds;
        _lastTickTimestamp = now;

        var silent = Environment.TickCount64 - _lastDataMs > SilenceAfterMs;
        if (silent)
        {
            Array.Clear(_target);
        }
        else
        {
            CopyLatestWindow();
            analyzer.Analyze(_window, _target);
        }

        // Scale each band against its own recent peak, then smooth: quiet and loud music both fill the bars.
        gain.Apply(_target, elapsed);
        smoother.Update(_target, elapsed, _levels);

        // Once everything has settled at zero there is nothing to draw: send an occasional frame, not 30 a second.
        var flat = true;
        foreach (var level in _levels)
        {
            if (level > 0.004f)
            {
                flat = false;
                break;
            }
        }

        if (flat)
        {
            _quietTicks++;
            if (_quietTicks % 8 != 1)
            {
                return;
            }
        }
        else
        {
            _quietTicks = 0;
        }

        Frame?.Invoke(this, (float[])_levels.Clone());
    }

    /// <summary>The newest <c>WindowSamples</c> samples in order; zeros before the buffer has filled.</summary>
    private void CopyLatestWindow()
    {
        lock (_ringLock)
        {
            var available = Math.Min(_filled, WindowSamples);
            var missing = WindowSamples - available;
            Array.Clear(_window, 0, missing);
            var start = (_writeIndex - available + RingSamples) % RingSamples;
            for (var i = 0; i < available; i++)
            {
                _window[missing + i] = _ring[(start + i) % RingSamples];
            }
        }
    }

    private void OnRecordingStopped(object? sender, StoppedEventArgs e)
    {
        // A stop we asked for removes this handler first, so reaching here means the device went away.
        if (e.Exception is null)
        {
            return;
        }

        _ = Task.Run(RestartAfterError);
    }

    private async Task RestartAfterError()
    {
        int attempt;
        lock (_sync)
        {
            if (!_running)
            {
                return;
            }

            attempt = ++_restarts;
            CloseCapture();
        }

        if (attempt > MaxRestarts)
        {
            Fail();
            return;
        }

        await Task.Delay(400 * attempt).ConfigureAwait(false);
        lock (_sync)
        {
            if (_running && _capture is null)
            {
                OpenCapture();
            }
        }
    }

    /// <summary>Gives up: stop capturing and tell the controller, which falls back to the plain animation.</summary>
    private void Fail()
    {
        lock (_sync)
        {
            _running = false;
            DisposeTimer();
            CloseCapture();
        }

        // Raised from the thread pool so a handler can never block a capture or timer thread.
        _ = Task.Run(() => Failed?.Invoke(this, EventArgs.Empty));
    }

    // IMMNotificationClient: only a change of the default output device matters.
    void IMMNotificationClient.OnDefaultDeviceChanged(DataFlow flow, Role role, string defaultDeviceId)
    {
        if (flow != DataFlow.Render || role != Role.Multimedia)
        {
            return;
        }

        _ = Task.Run(() =>
        {
            lock (_sync)
            {
                if (!_running)
                {
                    return;
                }

                CloseCapture();
                _restarts = 0;
                OpenCapture();
            }
        });
    }

    void IMMNotificationClient.OnDeviceStateChanged(string deviceId, DeviceState newState)
    {
    }

    void IMMNotificationClient.OnDeviceAdded(string pwstrDeviceId)
    {
    }

    void IMMNotificationClient.OnDeviceRemoved(string deviceId)
    {
    }

    void IMMNotificationClient.OnPropertyValueChanged(string pwstrDeviceId, PropertyKey key)
    {
    }
}
