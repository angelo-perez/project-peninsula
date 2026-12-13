using NAudio.CoreAudioApi;
using NAudio.Wave;
using Peninsula.Core.Platform;

namespace Peninsula.Platform.Windows;

/// <summary>
/// The Pomodoro chime, synthesised on the fly (a few soft bell notes), so there are no sound files to ship or
/// license. It plays through the default output device in shared mode, so it sits alongside whatever else is
/// playing, and never throws: if the device is missing the visual alert is all you get.
/// </summary>
public sealed class WindowsAlertSound : IAlertSound
{
    /// <summary>A note: pitch in Hz and when it starts, in seconds.</summary>
    private readonly record struct Note(double Frequency, double Start);

    // E major arpeggio going up: "time for a break". The same notes coming down: "back to focus".
    private static readonly Note[] FocusEnded = [new(659.25, 0.0), new(830.61, 0.2), new(987.77, 0.4)];
    private static readonly Note[] BreakEnded = [new(987.77, 0.0), new(659.25, 0.28)];

    private const double Gain = 0.22;

    public void Play(AlertKind kind)
    {
        var notes = kind == AlertKind.FocusEnded ? FocusEnded : BreakEnded;
        // Opening the audio device can take a moment; do it off the caller's thread.
        ThreadPool.QueueUserWorkItem(_ => PlayNotes(notes));
    }

    private static void PlayNotes(Note[] notes)
    {
        MMDeviceEnumerator? enumerator = null;
        MMDevice? device = null;
        WasapiOut? output = null;
        try
        {
            enumerator = new MMDeviceEnumerator();
            device = enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
            var mix = device.AudioClient.MixFormat; // shared mode always mixes at this format, so no conversion is needed
            var chime = new ChimeProvider(mix.SampleRate, mix.Channels, notes);

            output = new WasapiOut(device, AudioClientShareMode.Shared, useEventSync: false, latency: 100);
            output.Init(chime.ToWaveProvider());

            var finishedOutput = output;
            var finishedDevice = device;
            var finishedEnumerator = enumerator;
            output.PlaybackStopped += (_, _) =>
            {
                finishedOutput.Dispose();
                finishedDevice.Dispose();
                finishedEnumerator.Dispose();
            };
            output.Play();
        }
#pragma warning disable CA1031 // A chime must never take the island down.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            System.Diagnostics.Debug.WriteLine($"Alert sound unavailable: {ex.Message}");
            output?.Dispose();
            device?.Dispose();
            enumerator?.Dispose();
        }
    }

    /// <summary>
    /// Bell-like notes: a sine with a quiet second and third harmonic, a 6 ms fade-in and an exponential decay.
    /// Ends (returns no samples) once the last note has died away.
    /// </summary>
    private sealed class ChimeProvider : ISampleProvider
    {
        private const double NoteSeconds = 0.9;
        private const double Decay = 5.5;

        private readonly Note[] _notes;
        private readonly int _sampleRate;
        private readonly int _channels;
        private readonly long _totalFrames;
        private long _frame;

        public ChimeProvider(int sampleRate, int channels, Note[] notes)
        {
            _notes = notes;
            _sampleRate = sampleRate;
            _channels = channels;
            WaveFormat = WaveFormat.CreateIeeeFloatWaveFormat(sampleRate, channels);
            _totalFrames = (long)((notes.Max(n => n.Start) + NoteSeconds) * sampleRate);
        }

        public WaveFormat WaveFormat { get; }

        public int Read(float[] buffer, int offset, int count)
        {
            var frames = Math.Min(count / _channels, _totalFrames - _frame);
            for (var i = 0; i < frames; i++)
            {
                var seconds = (double)(_frame + i) / _sampleRate;
                var sample = (float)(Mix(seconds) * Gain);
                for (var channel = 0; channel < _channels; channel++)
                {
                    buffer[offset + (i * _channels) + channel] = sample;
                }
            }

            _frame += frames;
            return (int)frames * _channels;
        }

        private double Mix(double seconds)
        {
            var sum = 0.0;
            foreach (var note in _notes)
            {
                var t = seconds - note.Start;
                if (t < 0 || t > NoteSeconds)
                {
                    continue;
                }

                var envelope = Math.Min(1.0, t / 0.006) * Math.Exp(-Decay * t);
                var phase = 2 * Math.PI * note.Frequency * t;
                sum += envelope * (Math.Sin(phase) + (0.25 * Math.Sin(2 * phase)) + (0.08 * Math.Sin(3 * phase)));
            }

            return sum;
        }
    }
}
