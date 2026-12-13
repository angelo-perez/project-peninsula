using System.Text.Json;
using Peninsula.Core.Bridge;
using Peninsula.Core.Settings;

namespace Peninsula.Core.Pomodoro;

/// <summary>What the UI receives for the timer. Phase and status are lower-case words; times are seconds.</summary>
/// <param name="Phase">"focus" or "break".</param>
/// <param name="Status">"idle", "running" or "paused".</param>
public sealed record PomodoroDto(
    string Phase,
    string Status,
    int DurationSeconds,
    double RemainingSeconds,
    int CompletedFocusSessions,
    PomodoroSettings Settings);

/// <summary>
/// Connects <see cref="PomodoroTimer"/> to the bridge: commands from the UI and the <c>pomodoro.changed</c> and
/// <c>pomodoro.completed</c> events the host posts. Every request first applies the saved settings to the
/// timer, so edits to <c>settings.json</c> take effect the next time the UI talks to it.
/// </summary>
public static class PomodoroBridge
{
    public const string GetStateChannel = "pomodoro.getState";
    public const string StartChannel = "pomodoro.start";
    public const string PauseChannel = "pomodoro.pause";
    public const string ResetChannel = "pomodoro.reset";
    public const string SkipChannel = "pomodoro.skip";
    public const string ConfigureChannel = "pomodoro.configure";
    public const string ChangedChannel = "pomodoro.changed";
    public const string CompletedChannel = "pomodoro.completed";

    public static void Register(BridgeRouter router, PomodoroTimer timer, ISettingsStore settings)
    {
        ArgumentNullException.ThrowIfNull(router);
        ArgumentNullException.ThrowIfNull(timer);
        ArgumentNullException.ThrowIfNull(settings);

        router.Register(GetStateChannel, async (_, ct) =>
        {
            await ApplySavedSettingsAsync(timer, settings, ct).ConfigureAwait(false);
            return ToDto(timer.State);
        });
        router.Register(StartChannel, Command(timer, settings, t => t.Start()));
        router.Register(PauseChannel, Command(timer, settings, t => t.Pause()));
        router.Register(ResetChannel, Command(timer, settings, t => t.Reset()));
        router.Register(SkipChannel, Command(timer, settings, t => t.Skip()));

        router.Register(ConfigureChannel, async (payload, ct) =>
        {
            var current = await settings.LoadAsync(ct).ConfigureAwait(false);
            var updated = ApplyChanges(current.Pomodoro, payload).Normalized();
            await settings.SaveAsync(current with { Pomodoro = updated }, ct).ConfigureAwait(false);
            timer.Configure(updated);
            return ToDto(timer.State);
        });
    }

    private static Func<JsonElement?, CancellationToken, Task<object?>> Command(
        PomodoroTimer timer, ISettingsStore settings, Action<PomodoroTimer> action) =>
        async (_, ct) =>
        {
            await ApplySavedSettingsAsync(timer, settings, ct).ConfigureAwait(false);
            action(timer);
            return ToDto(timer.State);
        };

    private static async Task ApplySavedSettingsAsync(PomodoroTimer timer, ISettingsStore settings, CancellationToken ct)
    {
        var saved = await settings.LoadAsync(ct).ConfigureAwait(false);
        timer.Configure(saved.Pomodoro);
    }

    /// <summary>The current settings with whichever of <c>workMinutes</c>, <c>breakMinutes</c>, <c>autoStartNext</c> and <c>sound</c> the payload carries.</summary>
    internal static PomodoroSettings ApplyChanges(PomodoroSettings current, JsonElement? payload)
    {
        if (payload is not { ValueKind: JsonValueKind.Object } json)
        {
            throw new ArgumentException("pomodoro.configure requires an object payload.");
        }

        return current with
        {
            WorkMinutes = ReadInt(json, "workMinutes") ?? current.WorkMinutes,
            BreakMinutes = ReadInt(json, "breakMinutes") ?? current.BreakMinutes,
            AutoStartNext = ReadBool(json, "autoStartNext") ?? current.AutoStartNext,
            Sound = ReadBool(json, "sound") ?? current.Sound,
        };
    }

    private static int? ReadInt(JsonElement json, string name)
    {
        if (!json.TryGetProperty(name, out var value))
        {
            return null;
        }

        return value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number)
            ? number
            : throw new ArgumentException($"pomodoro.configure: '{name}' must be a whole number.");
    }

    private static bool? ReadBool(JsonElement json, string name)
    {
        if (!json.TryGetProperty(name, out var value))
        {
            return null;
        }

        return value.ValueKind is JsonValueKind.True or JsonValueKind.False
            ? value.GetBoolean()
            : throw new ArgumentException($"pomodoro.configure: '{name}' must be true or false.");
    }

    public static PomodoroDto ToDto(PomodoroState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return new PomodoroDto(
            state.Phase == PomodoroPhase.Focus ? "focus" : "break",
            state.Status switch
            {
                PomodoroStatus.Running => "running",
                PomodoroStatus.Paused => "paused",
                _ => "idle",
            },
            state.DurationSeconds,
            state.RemainingSeconds,
            state.CompletedFocusSessions,
            state.Settings);
    }

    public static string CreateChangedEvent(PomodoroState state) => BridgeRouter.CreateEvent(ChangedChannel, ToDto(state));

    public static string CreateCompletedEvent(PomodoroCompleted completed)
    {
        ArgumentNullException.ThrowIfNull(completed);
        return BridgeRouter.CreateEvent(CompletedChannel, new
        {
            finished = completed.Finished == PomodoroPhase.Focus ? "focus" : "break",
            next = completed.Next == PomodoroPhase.Focus ? "focus" : "break",
            autoStarted = completed.AutoStarted,
        });
    }
}
