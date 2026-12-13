namespace Peninsula.Core.Pomodoro;

public enum PomodoroPhase
{
    Focus,
    Break,
}

public enum PomodoroStatus
{
    /// <summary>Waiting for Start, with the whole period still ahead.</summary>
    Idle,
    Running,
    Paused,
}

/// <summary>Where the timer is right now. <see cref="RemainingSeconds"/> is exact at the moment the state was taken.</summary>
/// <param name="DurationSeconds">Length of the current period, fixed when it was prepared.</param>
/// <param name="CompletedFocusSessions">Focus periods finished since the last reset.</param>
/// <param name="Settings">The settings the timer is using (they apply from the next period on while one is running).</param>
public sealed record PomodoroState(
    PomodoroPhase Phase,
    PomodoroStatus Status,
    int DurationSeconds,
    double RemainingSeconds,
    int CompletedFocusSessions,
    PomodoroSettings Settings);

/// <summary>A period ran out. <see cref="AutoStarted"/> says the next one is already running.</summary>
public sealed record PomodoroCompleted(PomodoroPhase Finished, PomodoroPhase Next, bool AutoStarted);

/// <summary>
/// The Pomodoro clock: focus and break periods that run one after the other. It lives in the host rather
/// than the page so it keeps time (and can chime) when the island is hidden. Timekeeping uses the wall clock, so a
/// period that ends while the machine sleeps is finished when it wakes. Safe to use from any thread; events are
/// raised outside the internal lock, on whichever thread caused the change.
/// </summary>
public sealed class PomodoroTimer : IDisposable
{
    private readonly TimeProvider _time;
    private readonly Lock _gate = new();
    private readonly ITimer _timer;

    private PomodoroSettings _settings = new();
    private PomodoroPhase _phase = PomodoroPhase.Focus;
    private PomodoroStatus _status = PomodoroStatus.Idle;
    private TimeSpan _duration;
    private TimeSpan _remaining;
    private DateTimeOffset _endsAt;
    private int _completedFocus;

    public PomodoroTimer(TimeProvider? timeProvider = null)
    {
        _time = timeProvider ?? TimeProvider.System;
        _duration = _remaining = DurationOf(PomodoroPhase.Focus);
        _timer = _time.CreateTimer(_ => OnTimer(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
    }

    /// <summary>Raised after every change, with the new state.</summary>
    public event EventHandler<PomodoroState>? Changed;

    /// <summary>Raised when a period runs out (not when it is skipped or reset), just before <see cref="Changed"/>.</summary>
    public event EventHandler<PomodoroCompleted>? Completed;

    public PomodoroState State
    {
        get
        {
            lock (_gate)
            {
                return Snapshot();
            }
        }
    }

    /// <summary>
    /// Uses new settings. A period that is running or paused keeps its length; an idle one takes the new length
    /// at once. Does nothing (and raises nothing) when the settings have not changed.
    /// </summary>
    public void Configure(PomodoroSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        PomodoroState state;
        lock (_gate)
        {
            var next = settings.Normalized();
            if (next == _settings)
            {
                return;
            }

            _settings = next;
            if (_status == PomodoroStatus.Idle)
            {
                Prepare(_phase);
            }

            state = Snapshot();
        }

        Changed?.Invoke(this, state);
    }

    /// <summary>Starts an idle period or continues a paused one.</summary>
    public void Start() => Change(() =>
    {
        if (_status == PomodoroStatus.Running)
        {
            return false;
        }

        Run();
        return true;
    });

    public void Pause() => Change(() =>
    {
        if (_status != PomodoroStatus.Running)
        {
            return false;
        }

        _remaining = Remaining();
        _status = PomodoroStatus.Paused;
        _timer.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        return true;
    });

    /// <summary>Stops and goes back to a fresh, idle focus period; the session count starts again.</summary>
    public void Reset() => Change(() =>
    {
        _timer.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        _completedFocus = 0;
        Prepare(PomodoroPhase.Focus);
        return true;
    });

    /// <summary>Gives up on the current period and waits, idle, at the start of the other one.</summary>
    public void Skip() => Change(() =>
    {
        _timer.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        Prepare(Other(_phase));
        return true;
    });

    public void Dispose() => _timer.Dispose();

    private static PomodoroPhase Other(PomodoroPhase phase) =>
        phase == PomodoroPhase.Focus ? PomodoroPhase.Break : PomodoroPhase.Focus;

    private TimeSpan DurationOf(PomodoroPhase phase) =>
        TimeSpan.FromMinutes(phase == PomodoroPhase.Focus ? _settings.WorkMinutes : _settings.BreakMinutes);

    /// <summary>Applies a command under the lock and announces the new state if it did anything.</summary>
    private void Change(Func<bool> apply)
    {
        PomodoroState state;
        lock (_gate)
        {
            if (!apply())
            {
                return;
            }

            state = Snapshot();
        }

        Changed?.Invoke(this, state);
    }

    /// <summary>Makes `phase` the current, idle period at its full length. Call with the lock held.</summary>
    private void Prepare(PomodoroPhase phase)
    {
        _phase = phase;
        _status = PomodoroStatus.Idle;
        _duration = _remaining = DurationOf(phase);
    }

    /// <summary>Starts counting down what is left. Call with the lock held.</summary>
    private void Run()
    {
        _status = PomodoroStatus.Running;
        _endsAt = _time.GetUtcNow() + _remaining;
        _timer.Change(_remaining, Timeout.InfiniteTimeSpan);
    }

    private TimeSpan Remaining() =>
        _status == PomodoroStatus.Running ? Max(TimeSpan.Zero, _endsAt - _time.GetUtcNow()) : _remaining;

    private static TimeSpan Max(TimeSpan a, TimeSpan b) => a > b ? a : b;

    private PomodoroState Snapshot() => new(
        _phase,
        _status,
        (int)Math.Round(_duration.TotalSeconds),
        Math.Round(Remaining().TotalSeconds, 1),
        _completedFocus,
        _settings);

    private void OnTimer()
    {
        PomodoroCompleted completed;
        PomodoroState state;
        lock (_gate)
        {
            if (_status != PomodoroStatus.Running)
            {
                return; // paused, reset or skipped just before the timer fired
            }

            var left = _endsAt - _time.GetUtcNow();
            if (left > TimeSpan.Zero)
            {
                _timer.Change(left, Timeout.InfiniteTimeSpan); // fired a hair early: wait out the rest
                return;
            }

            var finished = _phase;
            if (finished == PomodoroPhase.Focus)
            {
                _completedFocus++;
            }

            Prepare(Other(finished));
            var autoStart = _settings.AutoStartNext;
            if (autoStart)
            {
                Run();
            }

            completed = new PomodoroCompleted(finished, _phase, autoStart);
            state = Snapshot();
        }

        Completed?.Invoke(this, completed);
        Changed?.Invoke(this, state);
    }
}
