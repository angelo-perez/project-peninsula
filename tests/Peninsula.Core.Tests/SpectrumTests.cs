using System.Text.Json;
using Peninsula.Core.Audio;
using Peninsula.Core.Bridge;
using Peninsula.Core.Media;
using Peninsula.Core.Platform;
using Peninsula.Core.Settings;

namespace Peninsula.Core.Tests;

public class SpectrumAnalyzerTests
{
    private const int SampleRate = 48_000;

    private static float[] Sine(double hz, double amplitude, int count = 2048) =>
        [.. Enumerable.Range(0, count).Select(i => (float)(amplitude * Math.Sin(2 * Math.PI * hz * i / SampleRate)))];

    private static float[] Analyze(SpectrumAnalyzer analyzer, float[] samples)
    {
        var levels = new float[analyzer.BandCount];
        analyzer.Analyze(samples, levels);
        return levels;
    }

    [Fact]
    public void Silence_gives_all_zeros()
    {
        var analyzer = new SpectrumAnalyzer(SampleRate);

        Assert.All(Analyze(analyzer, new float[2048]), level => Assert.Equal(0, level));
    }

    [Theory]
    [InlineData(100)]
    [InlineData(440)]
    [InlineData(2000)]
    [InlineData(9000)]
    public void A_tone_lights_the_band_that_contains_it_more_than_any_other(double hz)
    {
        var analyzer = new SpectrumAnalyzer(SampleRate);
        var expected = analyzer.BandOf(hz, SampleRate);

        var levels = Analyze(analyzer, Sine(hz, 0.5));

        Assert.True(expected >= 0, "the tone must fall inside the analysed range");
        Assert.True(levels[expected] > 0.5f, $"band {expected} was {levels[expected]}");
        for (var band = 0; band < levels.Length; band++)
        {
            if (band != expected)
            {
                Assert.True(levels[band] < levels[expected], $"band {band} ({levels[band]}) should be below band {expected}");
            }
        }
    }

    [Fact]
    public void Low_tones_land_left_and_high_tones_land_right()
    {
        var analyzer = new SpectrumAnalyzer(SampleRate);

        Assert.True(analyzer.BandOf(100, SampleRate) < analyzer.BandOf(1000, SampleRate));
        Assert.True(analyzer.BandOf(1000, SampleRate) < analyzer.BandOf(10_000, SampleRate));
    }

    [Fact]
    public void A_louder_tone_gives_a_higher_level()
    {
        var analyzer = new SpectrumAnalyzer(SampleRate);
        var band = analyzer.BandOf(440, SampleRate);

        var quiet = Analyze(analyzer, Sine(440, 0.01))[band];
        var loud = Analyze(analyzer, Sine(440, 0.5))[band];

        Assert.True(loud > quiet);
    }

    [Fact]
    public void Levels_stay_between_zero_and_one_even_for_clipped_noise()
    {
        var analyzer = new SpectrumAnalyzer(SampleRate);
        var random = new Random(1);
        var noise = Enumerable.Range(0, 2048).Select(_ => random.NextSingle() > 0.5f ? 1f : -1f).ToArray();

        Assert.All(Analyze(analyzer, noise), level => Assert.InRange(level, 0f, 1f));
    }

    [Fact]
    public void A_short_run_of_samples_is_treated_as_preceded_by_silence()
    {
        var analyzer = new SpectrumAnalyzer(SampleRate);

        var levels = Analyze(analyzer, Sine(440, 0.5, count: 300));

        Assert.All(levels, level => Assert.InRange(level, 0f, 1f));
        Assert.Contains(levels, level => level > 0);
    }

    [Fact]
    public void Only_the_latest_window_counts()
    {
        var analyzer = new SpectrumAnalyzer(SampleRate);
        var samples = Sine(100, 0.5, 2048).Concat(Sine(9000, 0.5, 2048)).ToArray();

        var levels = Analyze(analyzer, samples);

        Assert.True(levels[analyzer.BandOf(9000, SampleRate)] > levels[analyzer.BandOf(100, SampleRate)]);
    }

    [Theory]
    [InlineData(44_100)]
    [InlineData(48_000)]
    [InlineData(96_000)]
    public void Every_band_owns_at_least_one_bin_at_common_sample_rates(int sampleRate)
    {
        var analyzer = new SpectrumAnalyzer(sampleRate);
        var levels = new float[analyzer.BandCount];

        var exception = Record.Exception(() => analyzer.Analyze(new float[2048], levels));

        Assert.Null(exception);
        Assert.Equal(5, analyzer.BandCount);
    }

    [Theory]
    [InlineData(1000)]
    [InlineData(1000.5)]
    public void Rejects_a_window_size_that_is_not_a_power_of_two(double size)
    {
        Assert.Throws<ArgumentException>(() => new SpectrumAnalyzer(SampleRate, fftSize: (int)size));
    }
}

public class BandSmootherTests
{
    private static float[] Step(BandSmoother smoother, float target, double seconds)
    {
        var output = new float[2];
        smoother.Update([target, target], seconds, output);
        return output;
    }

    [Fact]
    public void Rises_faster_than_it_falls()
    {
        var rising = new BandSmoother(2);
        var up = Step(rising, 1f, 0.03)[0];

        var falling = new BandSmoother(2);
        Step(falling, 1f, 5); // settle at the top
        var down = 1f - Step(falling, 0f, 0.03)[0];

        Assert.True(up > down, $"rose {up}, fell {down} in the same time");
    }

    [Fact]
    public void Converges_to_a_steady_target()
    {
        var smoother = new BandSmoother(2);

        Assert.Equal(0.6f, Step(smoother, 0.6f, 5)[0], precision: 3);
    }

    [Fact]
    public void No_elapsed_time_means_no_change()
    {
        var smoother = new BandSmoother(2);

        Assert.Equal(0f, Step(smoother, 1f, 0)[0]);
        Assert.Equal(0f, Step(smoother, 1f, -1)[0]);
    }

    [Fact]
    public void Reset_drops_the_bars_to_zero()
    {
        var smoother = new BandSmoother(2);
        Step(smoother, 1f, 5);

        smoother.Reset();

        Assert.Equal(0f, Step(smoother, 0f, 0.01)[0]);
    }

    [Fact]
    public void Targets_outside_zero_to_one_are_clamped()
    {
        var smoother = new BandSmoother(2);

        Assert.InRange(Step(smoother, 7f, 5)[0], 0f, 1f);
    }
}

public class SpectrumControllerTests
{
    private sealed class FakeSource : ISpectrumSource
    {
        public bool IsSupported { get; set; } = true;

        public int BandCount => 5;

        public int Starts { get; private set; }

        public int Stops { get; private set; }

        public event EventHandler<float[]>? Frame;

        public event EventHandler? Failed;

        public double? Contrast { get; private set; }

        public void StartCapture() => Starts++;

        public void StopCapture() => Stops++;

        public void SetContrast(double contrast) => Contrast = contrast;

        public void Dispose()
        {
        }

        public void RaiseFrame(float[] bands) => Frame?.Invoke(this, bands);

        public void RaiseFailed() => Failed?.Invoke(this, EventArgs.Empty);
    }

    [Theory]
    [InlineData(1.0, 2.0)]
    [InlineData(0.5, 1.0)]
    [InlineData(2.0, 4.0)]
    [InlineData(50.0, 4.0)]
    public void Sensitivity_reaches_the_source_as_a_contrast(double sensitivity, double expected)
    {
        var source = new FakeSource();
        using var controller = new SpectrumController(source);

        controller.SetSensitivity(sensitivity);

        Assert.Equal(expected, source.Contrast);
    }

    [Fact]
    public void Does_not_listen_until_the_ui_asks()
    {
        var source = new FakeSource();
        using var controller = new SpectrumController(source);

        Assert.False(controller.IsRunning);
        Assert.Equal(0, source.Starts);
    }

    [Fact]
    public void Listens_while_wanted_visible_and_enabled_and_stops_when_the_ui_stops_asking()
    {
        var source = new FakeSource();
        using var controller = new SpectrumController(source);

        controller.SetWanted(true);
        Assert.True(controller.IsRunning);
        Assert.Equal(1, source.Starts);

        controller.SetWanted(false);
        Assert.False(controller.IsRunning);
        Assert.Equal(1, source.Stops);
    }

    [Fact]
    public void Stops_while_the_window_is_hidden_and_resumes_when_it_is_shown()
    {
        var source = new FakeSource();
        using var controller = new SpectrumController(source);
        controller.SetWanted(true);

        controller.SetHostVisible(false);
        Assert.False(controller.IsRunning);

        controller.SetHostVisible(true);
        Assert.True(controller.IsRunning);
        Assert.Equal(2, source.Starts);
    }

    [Fact]
    public void Never_listens_while_the_setting_is_off()
    {
        var source = new FakeSource();
        using var controller = new SpectrumController(source);
        controller.SetEnabled(false);

        controller.SetWanted(true);

        Assert.False(controller.IsRunning);
        Assert.False(controller.Available);
        Assert.Equal(0, source.Starts);
    }

    [Fact]
    public void Asking_twice_starts_only_once()
    {
        var source = new FakeSource();
        using var controller = new SpectrumController(source);

        controller.SetWanted(true);
        controller.SetWanted(true);
        controller.SetHostVisible(true);

        Assert.Equal(1, source.Starts);
    }

    [Fact]
    public void A_platform_without_a_source_is_never_available_or_running()
    {
        var source = new FakeSource { IsSupported = false };
        using var controller = new SpectrumController(source);

        controller.SetWanted(true);

        Assert.False(controller.Available);
        Assert.False(controller.IsRunning);
    }

    [Fact]
    public void A_failure_stops_listening_and_reports_unavailable_until_the_ui_asks_again()
    {
        var source = new FakeSource();
        using var controller = new SpectrumController(source);
        var changes = new List<bool>();
        controller.AvailabilityChanged += (_, available) => changes.Add(available);
        controller.SetWanted(true);

        source.RaiseFailed();

        Assert.False(controller.IsRunning);
        Assert.False(controller.Available);
        Assert.Equal([false], changes);

        controller.SetWanted(false);
        controller.SetWanted(true); // a fresh request retries
        Assert.True(controller.IsRunning);
        Assert.True(controller.Available);
        Assert.Equal([false, true], changes);
    }

    [Fact]
    public void Frames_pass_through_only_while_running()
    {
        var source = new FakeSource();
        using var controller = new SpectrumController(source);
        var frames = new List<float[]>();
        controller.Frame += (_, bands) => frames.Add(bands);

        source.RaiseFrame([0.1f]); // not running yet
        controller.SetWanted(true);
        source.RaiseFrame([0.2f]);
        controller.SetWanted(false);
        source.RaiseFrame([0.3f]); // a late frame from the stopped source

        Assert.Equal([0.2f], frames.Select(f => f[0]));
    }

    [Fact]
    public void Disposing_stops_the_source()
    {
        var source = new FakeSource();
        var controller = new SpectrumController(source);
        controller.SetWanted(true);

        controller.Dispose();

        Assert.Equal(1, source.Stops);
    }
}

public class SpectrumBridgeTests
{
    private sealed class FakeAutostart : IAutostartService
    {
        public bool IsEnabled { get; private set; }

        public void SetEnabled(bool enabled) => IsEnabled = enabled;
    }

    private sealed class MemoryStore(AppSettings settings) : ISettingsStore
    {
        public Task<AppSettings> LoadAsync(CancellationToken cancellationToken = default) => Task.FromResult(settings);

        public Task SaveAsync(AppSettings next, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    private sealed class FakeSource : ISpectrumSource
    {
        public bool IsSupported => true;

        public int BandCount => 5;

        public bool Running { get; private set; }

        public double? Contrast { get; private set; }

#pragma warning disable CS0067 // Part of the interface; these tests do not raise them.
        public event EventHandler<float[]>? Frame;

        public event EventHandler? Failed;
#pragma warning restore CS0067

        public void StartCapture() => Running = true;

        public void StopCapture() => Running = false;

        public void SetContrast(double contrast) => Contrast = contrast;

        public void Dispose()
        {
        }
    }

    private static async Task<BridgeMessage> Call(PeninsulaApp app, string? payloadJson)
    {
        var request = payloadJson is null
            ? $$"""{"id":"1","kind":"request","channel":"{{SpectrumBridge.SetSpectrumChannel}}"}"""
            : $$"""{"id":"1","kind":"request","channel":"{{SpectrumBridge.SetSpectrumChannel}}","payload":{{payloadJson}}}""";
        var json = await app.Router.HandleAsync(request);
        return JsonSerializer.Deserialize<BridgeMessage>(json!, BridgeJson.Options)!;
    }

    [Fact]
    public async Task Asking_for_the_spectrum_starts_capture_and_reports_it_available()
    {
        var source = new FakeSource();
        var app = new PeninsulaApp(new MemoryStore(new AppSettings()), new FakeAutostart(), spectrum: source);

        var response = await Call(app, """{"active":true}""");

        Assert.Null(response.Error);
        Assert.True(response.Payload!.Value.GetProperty("available").GetBoolean());
        Assert.True(source.Running);
    }

    [Fact]
    public async Task Stopping_releases_the_source()
    {
        var source = new FakeSource();
        var app = new PeninsulaApp(new MemoryStore(new AppSettings()), new FakeAutostart(), spectrum: source);
        await Call(app, """{"active":true}""");

        await Call(app, """{"active":false}""");

        Assert.False(source.Running);
    }

    [Fact]
    public async Task The_setting_can_turn_it_off()
    {
        var source = new FakeSource();
        var app = new PeninsulaApp(new MemoryStore(new AppSettings { AudioVisualizer = false }), new FakeAutostart(), spectrum: source);

        var response = await Call(app, """{"active":true}""");

        Assert.False(response.Payload!.Value.GetProperty("available").GetBoolean());
        Assert.False(source.Running);
    }

    [Fact]
    public async Task The_saved_sensitivity_is_applied_when_the_ui_starts_asking()
    {
        var source = new FakeSource();
        var app = new PeninsulaApp(new MemoryStore(new AppSettings { VisualizerSensitivity = 1.5 }), new FakeAutostart(), spectrum: source);

        await Call(app, """{"active":true}""");

        Assert.Equal(3.0, source.Contrast);
    }

    [Fact]
    public async Task Without_a_platform_source_the_answer_is_unavailable()
    {
        var app = new PeninsulaApp(new MemoryStore(new AppSettings()), new FakeAutostart());

        var response = await Call(app, """{"active":true}""");

        Assert.Null(response.Error);
        Assert.False(response.Payload!.Value.GetProperty("available").GetBoolean());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("{}")]
    [InlineData("""{"active":"yes"}""")]
    [InlineData("[true]")]
    public async Task A_missing_or_bad_request_is_rejected(string? payload)
    {
        var source = new FakeSource();
        var app = new PeninsulaApp(new MemoryStore(new AppSettings()), new FakeAutostart(), spectrum: source);

        var response = await Call(app, payload);

        Assert.NotNull(response.Error);
        Assert.False(source.Running);
    }

    [Fact]
    public void Frame_events_carry_two_decimal_band_levels()
    {
        var message = JsonSerializer.Deserialize<BridgeMessage>(SpectrumBridge.CreateFrameEvent([0.123456f, 1f, 0f]), BridgeJson.Options)!;

        Assert.Equal(BridgeMessage.KindEvent, message.Kind);
        Assert.Equal("media.spectrum", message.Channel);
        Assert.Equal([0.12, 1.0, 0.0], message.Payload!.Value.GetProperty("bands").EnumerateArray().Select(e => e.GetDouble()));
    }

    [Fact]
    public void Status_events_say_whether_real_bars_are_possible()
    {
        var message = JsonSerializer.Deserialize<BridgeMessage>(SpectrumBridge.CreateStatusEvent(false), BridgeJson.Options)!;

        Assert.Equal("media.spectrumStatus", message.Channel);
        Assert.False(message.Payload!.Value.GetProperty("available").GetBoolean());
    }

    [Fact]
    public void The_visualizer_defaults_on_and_survives_normalising()
    {
        Assert.True(new AppSettings().AudioVisualizer);
        Assert.False((new AppSettings { AudioVisualizer = false }).Normalized().AudioVisualizer);
    }
}

public class BandAutoGainTests
{
    private static float Apply(BandAutoGain gain, float level, double seconds)
    {
        Span<float> levels = [level, level];
        gain.Apply(levels, seconds);
        return levels[0];
    }

    [Fact]
    public void A_steady_quiet_signal_is_lifted_to_fill_the_bar()
    {
        var gain = new BandAutoGain(2);

        Assert.Equal(1f, Apply(gain, 0.4f, 0.03), precision: 3);
    }

    [Fact]
    public void A_steady_loud_signal_stays_at_the_top()
    {
        var gain = new BandAutoGain(2);

        Assert.Equal(1f, Apply(gain, 0.95f, 0.03), precision: 3);
    }

    [Fact]
    public void Quiet_moments_after_a_loud_one_read_lower_than_the_peak()
    {
        var gain = new BandAutoGain(2);
        Apply(gain, 0.9f, 0.03);

        var quiet = Apply(gain, 0.45f, 0.03);

        Assert.Equal(0.25f, quiet, precision: 2); // half of the peak, squared by the contrast curve
    }

    [Fact]
    public void Contrast_lets_the_beat_stand_out_from_the_body_of_the_music()
    {
        var flat = new BandAutoGain(2, contrast: 1);
        var punchy = new BandAutoGain(2);
        Apply(flat, 0.9f, 0.03);
        Apply(punchy, 0.9f, 0.03);

        var swingFlat = 1f - Apply(flat, 0.6f, 0.03);
        var swingPunchy = 1f - Apply(punchy, 0.6f, 0.03);

        Assert.True(swingPunchy > swingFlat + 0.2f, $"flat {swingFlat}, punchy {swingPunchy}");
        Assert.Equal(1f, Apply(punchy, 0.9f, 0.03), precision: 3); // the peaks themselves still reach the top
    }

    [Fact]
    public void Rejects_a_contrast_below_one()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new BandAutoGain(2, contrast: 0.5));
        Assert.Throws<ArgumentOutOfRangeException>(() => new BandAutoGain(2) { Contrast = 0.5 });
    }

    [Fact]
    public void The_contrast_can_change_while_running()
    {
        var gain = new BandAutoGain(2);
        Apply(gain, 0.9f, 0.03);
        var before = Apply(gain, 0.45f, 0.03);

        gain.Contrast = 4;
        var after = Apply(gain, 0.45f, 0.03);

        Assert.True(after < before, $"before {before}, after {after}");
        Assert.Equal(4, gain.Contrast);
    }

    [Fact]
    public void The_reference_adapts_downwards_when_the_music_stays_quieter()
    {
        var gain = new BandAutoGain(2, decaySeconds: 2);
        Apply(gain, 0.9f, 0.03);

        var afterAWhile = Apply(gain, 0.45f, 20);

        Assert.True(afterAWhile > 0.9f, $"was {afterAWhile}");
    }

    [Fact]
    public void Silence_stays_silent_and_hiss_is_not_blown_up()
    {
        var gain = new BandAutoGain(2);

        Assert.Equal(0f, Apply(gain, 0f, 0.03));
        Assert.True(Apply(gain, 0.05f, 0.03) < 0.05f / 0.3f); // lifted by at most 1 / minimumReference, and then the contrast curve pulls it down
    }

    [Fact]
    public void Bands_adapt_independently()
    {
        var gain = new BandAutoGain(2);
        Span<float> levels = [0.9f, 0.3f];

        gain.Apply(levels, 0.03);

        Assert.Equal(1f, levels[0], precision: 3);
        Assert.Equal(1f, levels[1], precision: 3); // the quiet band is judged against itself, not the loud one
    }

    [Fact]
    public void Output_never_leaves_zero_to_one()
    {
        var gain = new BandAutoGain(2);

        Assert.InRange(Apply(gain, 7f, 0.03), 0f, 1f);
        Assert.InRange(Apply(gain, -3f, 0.03), 0f, 1f);
    }

    [Fact]
    public void Reset_forgets_the_loud_passage()
    {
        var gain = new BandAutoGain(2);
        Apply(gain, 0.9f, 0.03);

        gain.Reset();

        Assert.Equal(1f, Apply(gain, 0.4f, 0.03), precision: 3);
    }

    [Fact]
    public void Rejects_a_minimum_reference_outside_zero_to_one()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new BandAutoGain(2, minimumReference: 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new BandAutoGain(2, minimumReference: 1.5));
    }
}
