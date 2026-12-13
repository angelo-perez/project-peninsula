using System.Text.Json;
using Peninsula.Core;
using Peninsula.Core.Bridge;
using Peninsula.Core.Platform;
using Peninsula.Core.Pomodoro;
using Peninsula.Core.Settings;

namespace Peninsula.Core.Tests;

/// <summary>A clock the test moves by hand; timers fire when it is advanced past their due time.</summary>
internal sealed class ManualTimeProvider : TimeProvider
{
    private readonly List<ManualTimer> _timers = [];
    private DateTimeOffset _now = new(2026, 1, 1, 9, 0, 0, TimeSpan.Zero);

    public override DateTimeOffset GetUtcNow() => _now;

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        var timer = new ManualTimer(this, callback, state);
        timer.Change(dueTime, period);
        _timers.Add(timer);
        return timer;
    }

    public void Advance(TimeSpan by)
    {
        var target = _now + by;
        while (_timers.Where(t => t.Due is not null && t.Due <= target).MinBy(t => t.Due) is { } next)
        {
            _now = next.Due!.Value > _now ? next.Due.Value : _now;
            next.Fire();
        }

        _now = target;
    }

    private sealed class ManualTimer(ManualTimeProvider owner, TimerCallback callback, object? state) : ITimer
    {
        public DateTimeOffset? Due { get; private set; }

        public bool Change(TimeSpan dueTime, TimeSpan period)
        {
            Due = dueTime == Timeout.InfiniteTimeSpan ? null : owner._now + dueTime;
            return true;
        }

        public void Fire()
        {
            Due = null;
            callback(state);
        }

        public void Dispose() => Due = null;

        public ValueTask DisposeAsync()
        {
            Due = null;
            return ValueTask.CompletedTask;
        }
    }
}

public class PomodoroTimerTests
{
    private static readonly PomodoroSettings Short = new() { WorkMinutes = 25, BreakMinutes = 5 };

    private static (PomodoroTimer Timer, ManualTimeProvider Clock, List<PomodoroCompleted> Completed, List<PomodoroState> Changes) Create(
        PomodoroSettings? settings = null)
    {
        var clock = new ManualTimeProvider();
        var timer = new PomodoroTimer(clock);
        timer.Configure(settings ?? Short);
        var completed = new List<PomodoroCompleted>();
        var changes = new List<PomodoroState>();
        timer.Completed += (_, c) => completed.Add(c);
        timer.Changed += (_, s) => changes.Add(s);
        return (timer, clock, completed, changes);
    }

    [Fact]
    public void Starts_idle_at_the_beginning_of_a_focus_period()
    {
        var (timer, _, _, _) = Create();

        Assert.Equal(PomodoroPhase.Focus, timer.State.Phase);
        Assert.Equal(PomodoroStatus.Idle, timer.State.Status);
        Assert.Equal(25 * 60, timer.State.DurationSeconds);
        Assert.Equal(25 * 60, timer.State.RemainingSeconds);
        Assert.Equal(0, timer.State.CompletedFocusSessions);
    }

    [Fact]
    public void Running_counts_down_with_the_clock()
    {
        var (timer, clock, _, _) = Create();

        timer.Start();
        clock.Advance(TimeSpan.FromMinutes(10));

        Assert.Equal(PomodoroStatus.Running, timer.State.Status);
        Assert.Equal(15 * 60, timer.State.RemainingSeconds);
    }

    [Fact]
    public void Pause_freezes_the_countdown_and_start_continues_it()
    {
        var (timer, clock, completed, _) = Create();
        timer.Start();
        clock.Advance(TimeSpan.FromMinutes(10));

        timer.Pause();
        clock.Advance(TimeSpan.FromMinutes(60));
        Assert.Equal(PomodoroStatus.Paused, timer.State.Status);
        Assert.Equal(15 * 60, timer.State.RemainingSeconds);
        Assert.Empty(completed);

        timer.Start();
        clock.Advance(TimeSpan.FromMinutes(5));
        Assert.Equal(10 * 60, timer.State.RemainingSeconds);
    }

    [Fact]
    public void A_finished_focus_period_moves_to_an_idle_break_and_reports_it_once()
    {
        var (timer, clock, completed, _) = Create();
        timer.Start();

        clock.Advance(TimeSpan.FromMinutes(25));
        clock.Advance(TimeSpan.FromMinutes(30)); // nothing more should happen

        var done = Assert.Single(completed);
        Assert.Equal(new PomodoroCompleted(PomodoroPhase.Focus, PomodoroPhase.Break, AutoStarted: false), done);
        Assert.Equal(PomodoroPhase.Break, timer.State.Phase);
        Assert.Equal(PomodoroStatus.Idle, timer.State.Status);
        Assert.Equal(5 * 60, timer.State.RemainingSeconds);
        Assert.Equal(1, timer.State.CompletedFocusSessions);
    }

    [Fact]
    public void Completion_is_announced_before_the_new_state()
    {
        var order = new List<string>();
        var clock = new ManualTimeProvider();
        var timer = new PomodoroTimer(clock);
        timer.Completed += (_, _) => order.Add("completed");
        timer.Changed += (_, s) => order.Add(s.Status.ToString());

        timer.Start();
        clock.Advance(TimeSpan.FromMinutes(25));

        Assert.Equal(["Running", "completed", "Idle"], order);
    }

    [Fact]
    public void Auto_start_runs_straight_into_the_next_period()
    {
        var (timer, clock, completed, _) = Create(new PomodoroSettings { WorkMinutes = 25, BreakMinutes = 5, AutoStartNext = true });
        timer.Start();

        clock.Advance(TimeSpan.FromMinutes(25));

        Assert.True(Assert.Single(completed).AutoStarted);
        Assert.Equal(PomodoroStatus.Running, timer.State.Status);
        Assert.Equal(PomodoroPhase.Break, timer.State.Phase);

        clock.Advance(TimeSpan.FromMinutes(5));
        Assert.Equal(2, completed.Count);
        Assert.Equal(PomodoroPhase.Focus, timer.State.Phase);
        Assert.Equal(PomodoroStatus.Running, timer.State.Status);
    }

    [Fact]
    public void Skip_goes_to_the_other_period_without_a_completion()
    {
        var (timer, clock, completed, _) = Create();
        timer.Start();
        clock.Advance(TimeSpan.FromMinutes(3));

        timer.Skip();
        clock.Advance(TimeSpan.FromMinutes(60));

        Assert.Empty(completed); // the cancelled timer must not fire
        Assert.Equal(PomodoroPhase.Break, timer.State.Phase);
        Assert.Equal(PomodoroStatus.Idle, timer.State.Status);
        Assert.Equal(0, timer.State.CompletedFocusSessions);
    }

    [Fact]
    public void Reset_returns_to_a_fresh_focus_period_and_clears_the_count()
    {
        var (timer, clock, completed, _) = Create();
        timer.Start();
        clock.Advance(TimeSpan.FromMinutes(25));
        Assert.Equal(1, timer.State.CompletedFocusSessions);

        timer.Reset();
        clock.Advance(TimeSpan.FromMinutes(60));

        Assert.Single(completed);
        Assert.Equal(PomodoroPhase.Focus, timer.State.Phase);
        Assert.Equal(PomodoroStatus.Idle, timer.State.Status);
        Assert.Equal(0, timer.State.CompletedFocusSessions);
        Assert.Equal(25 * 60, timer.State.RemainingSeconds);
    }

    [Fact]
    public void Start_while_running_and_pause_while_idle_change_nothing()
    {
        var (timer, _, _, changes) = Create();

        timer.Pause();
        Assert.Empty(changes);

        timer.Start();
        timer.Start();
        Assert.Single(changes);
    }

    [Fact]
    public void New_lengths_apply_at_once_when_idle_and_after_the_current_period_when_running()
    {
        var (timer, clock, _, _) = Create();

        timer.Configure(new PomodoroSettings { WorkMinutes = 50, BreakMinutes = 10 });
        Assert.Equal(50 * 60, timer.State.DurationSeconds);

        timer.Start();
        timer.Configure(new PomodoroSettings { WorkMinutes = 20, BreakMinutes = 15 });
        Assert.Equal(50 * 60, timer.State.DurationSeconds); // this period keeps its length

        clock.Advance(TimeSpan.FromMinutes(50));
        Assert.Equal(15 * 60, timer.State.DurationSeconds); // the next one uses the new break
    }

    [Fact]
    public void Configure_with_unchanged_settings_raises_nothing()
    {
        var (timer, _, _, changes) = Create();

        timer.Configure(Short);

        Assert.Empty(changes);
    }

    [Fact]
    public void Configure_keeps_lengths_inside_their_limits()
    {
        var (timer, _, _, _) = Create();

        timer.Configure(new PomodoroSettings { WorkMinutes = 9999, BreakMinutes = 0 });

        Assert.Equal(PomodoroSettings.MaxWorkMinutes, timer.State.Settings.WorkMinutes);
        Assert.Equal(PomodoroSettings.MinBreakMinutes, timer.State.Settings.BreakMinutes);
    }
}

public class PomodoroBridgeTests
{
    private sealed class MemoryStore : ISettingsStore
    {
        public AppSettings Current { get; set; } = new();

        public Task<AppSettings> LoadAsync(CancellationToken cancellationToken = default) => Task.FromResult(Current);

        public Task SaveAsync(AppSettings settings, CancellationToken cancellationToken = default)
        {
            Current = settings;
            return Task.CompletedTask;
        }
    }

    private sealed class FakeAutostart : IAutostartService
    {
        public bool IsEnabled { get; private set; }

        public void SetEnabled(bool enabled) => IsEnabled = enabled;
    }

    private sealed class RecordingAlert : IAlertSound
    {
        public List<AlertKind> Played { get; } = [];

        public void Play(AlertKind kind) => Played.Add(kind);
    }

    private static async Task<BridgeMessage> Call(PeninsulaApp app, string channel, string? payloadJson = null)
    {
        var request = payloadJson is null
            ? $$"""{"id":"1","kind":"request","channel":"{{channel}}"}"""
            : $$"""{"id":"1","kind":"request","channel":"{{channel}}","payload":{{payloadJson}}}""";
        var json = await app.Router.HandleAsync(request);
        return JsonSerializer.Deserialize<BridgeMessage>(json!, BridgeJson.Options)!;
    }

    private static PeninsulaApp CreateApp(MemoryStore store, ManualTimeProvider clock, IAlertSound? alert = null) =>
        new(store, new FakeAutostart(), alertSound: alert, timeProvider: clock);

    [Fact]
    public void All_channels_are_registered()
    {
        var app = CreateApp(new MemoryStore(), new ManualTimeProvider());

        foreach (var channel in new[]
        {
            PomodoroBridge.GetStateChannel, PomodoroBridge.StartChannel, PomodoroBridge.PauseChannel,
            PomodoroBridge.ResetChannel, PomodoroBridge.SkipChannel, PomodoroBridge.ConfigureChannel,
        })
        {
            Assert.Contains(channel, app.Router.Channels);
        }
    }

    [Fact]
    public async Task Get_state_reports_words_seconds_and_the_saved_settings()
    {
        var store = new MemoryStore { Current = new AppSettings { Pomodoro = new PomodoroSettings { WorkMinutes = 10 } } };
        var app = CreateApp(store, new ManualTimeProvider());

        var response = await Call(app, PomodoroBridge.GetStateChannel);

        var payload = response.Payload!.Value;
        Assert.Equal("focus", payload.GetProperty("phase").GetString());
        Assert.Equal("idle", payload.GetProperty("status").GetString());
        Assert.Equal(600, payload.GetProperty("durationSeconds").GetInt32());
        Assert.Equal(10, payload.GetProperty("settings").GetProperty("workMinutes").GetInt32());
        Assert.True(payload.GetProperty("settings").GetProperty("sound").GetBoolean());
    }

    [Fact]
    public async Task Start_pause_and_reset_drive_the_timer()
    {
        var app = CreateApp(new MemoryStore(), new ManualTimeProvider());

        var started = await Call(app, PomodoroBridge.StartChannel);
        Assert.Equal("running", started.Payload!.Value.GetProperty("status").GetString());

        var paused = await Call(app, PomodoroBridge.PauseChannel);
        Assert.Equal("paused", paused.Payload!.Value.GetProperty("status").GetString());

        var reset = await Call(app, PomodoroBridge.ResetChannel);
        Assert.Equal("idle", reset.Payload!.Value.GetProperty("status").GetString());
    }

    [Fact]
    public async Task Skip_moves_to_the_break()
    {
        var app = CreateApp(new MemoryStore(), new ManualTimeProvider());

        var response = await Call(app, PomodoroBridge.SkipChannel);

        Assert.Equal("break", response.Payload!.Value.GetProperty("phase").GetString());
    }

    [Fact]
    public async Task Configure_saves_clamped_settings_and_applies_them()
    {
        var store = new MemoryStore();
        var app = CreateApp(store, new ManualTimeProvider());

        var response = await Call(app, PomodoroBridge.ConfigureChannel, """{"workMinutes":500,"breakMinutes":10,"autoStartNext":true}""");

        Assert.Null(response.Error);
        Assert.Equal(PomodoroSettings.MaxWorkMinutes, store.Current.Pomodoro.WorkMinutes);
        Assert.Equal(10, store.Current.Pomodoro.BreakMinutes);
        Assert.True(store.Current.Pomodoro.AutoStartNext);
        Assert.True(store.Current.Pomodoro.Sound); // not mentioned, so unchanged
        Assert.Equal(PomodoroSettings.MaxWorkMinutes * 60, response.Payload!.Value.GetProperty("durationSeconds").GetInt32());
    }

    [Fact]
    public async Task Configure_keeps_the_rest_of_the_settings()
    {
        var store = new MemoryStore { Current = new AppSettings { HideOnFullscreen = false } };
        var app = CreateApp(store, new ManualTimeProvider());

        await Call(app, PomodoroBridge.ConfigureChannel, """{"sound":false}""");

        Assert.False(store.Current.HideOnFullscreen);
        Assert.False(store.Current.Pomodoro.Sound);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("""{"workMinutes":"ten"}""")]
    [InlineData("""{"sound":1}""")]
    public async Task Configure_rejects_bad_payloads(string? payload)
    {
        var app = CreateApp(new MemoryStore(), new ManualTimeProvider());

        var response = await Call(app, PomodoroBridge.ConfigureChannel, payload);

        Assert.NotNull(response.Error);
    }

    [Fact]
    public async Task The_chime_plays_when_a_period_ends_and_matches_the_period()
    {
        var clock = new ManualTimeProvider();
        var alert = new RecordingAlert();
        var store = new MemoryStore { Current = new AppSettings { Pomodoro = new PomodoroSettings { WorkMinutes = 1, BreakMinutes = 1, AutoStartNext = true } } };
        var app = CreateApp(store, clock, alert);

        await Call(app, PomodoroBridge.StartChannel);
        clock.Advance(TimeSpan.FromMinutes(1));
        clock.Advance(TimeSpan.FromMinutes(1));

        Assert.Equal([AlertKind.FocusEnded, AlertKind.BreakEnded], alert.Played);
    }

    [Fact]
    public async Task No_chime_when_sound_is_off()
    {
        var clock = new ManualTimeProvider();
        var alert = new RecordingAlert();
        var store = new MemoryStore { Current = new AppSettings { Pomodoro = new PomodoroSettings { WorkMinutes = 1, Sound = false } } };
        var app = CreateApp(store, clock, alert);

        await Call(app, PomodoroBridge.StartChannel);
        clock.Advance(TimeSpan.FromMinutes(1));

        Assert.Empty(alert.Played);
    }

    [Fact]
    public void Events_have_the_shape_the_ui_reads()
    {
        var changed = JsonSerializer.Deserialize<BridgeMessage>(
            PomodoroBridge.CreateChangedEvent(new PomodoroState(PomodoroPhase.Break, PomodoroStatus.Paused, 300, 120.5, 2, new PomodoroSettings())),
            BridgeJson.Options)!;
        Assert.Equal("pomodoro.changed", changed.Channel);
        Assert.Equal(BridgeMessage.KindEvent, changed.Kind);
        Assert.Equal("break", changed.Payload!.Value.GetProperty("phase").GetString());
        Assert.Equal("paused", changed.Payload.Value.GetProperty("status").GetString());
        Assert.Equal(120.5, changed.Payload.Value.GetProperty("remainingSeconds").GetDouble());
        Assert.Equal(2, changed.Payload.Value.GetProperty("completedFocusSessions").GetInt32());

        var completed = JsonSerializer.Deserialize<BridgeMessage>(
            PomodoroBridge.CreateCompletedEvent(new PomodoroCompleted(PomodoroPhase.Focus, PomodoroPhase.Break, AutoStarted: true)),
            BridgeJson.Options)!;
        Assert.Equal("pomodoro.completed", completed.Channel);
        Assert.Equal("focus", completed.Payload!.Value.GetProperty("finished").GetString());
        Assert.Equal("break", completed.Payload.Value.GetProperty("next").GetString());
        Assert.True(completed.Payload.Value.GetProperty("autoStarted").GetBoolean());
    }
}
