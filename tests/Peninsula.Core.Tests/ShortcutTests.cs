using System.Text.Json;
using Peninsula.Core;
using Peninsula.Core.Bridge;
using Peninsula.Core.Input;
using Peninsula.Core.Platform;
using Peninsula.Core.Pomodoro;
using Peninsula.Core.Settings;

namespace Peninsula.Core.Tests;

public class HotkeyPolicyTests
{
    private static HotkeyVerdict Check(string text)
    {
        Assert.True(HotkeyBinding.TryParse(text, out var binding), $"'{text}' should parse");
        return HotkeyPolicy.Check(binding);
    }

    [Theory]
    [InlineData("Win+Alt+P")] // the default hide/show
    [InlineData("Win+Alt+O")] // the default expand/collapse
    [InlineData("Win+Alt+J")]
    [InlineData("Win+Alt+Space")]
    [InlineData("Win+Alt+F9")]
    [InlineData("Win+Ctrl+J")]
    [InlineData("Win+Shift+J")]
    [InlineData("Win+Ctrl+Shift+J")]
    [InlineData("Win+Ctrl+Alt+J")]
    [InlineData("Ctrl+Alt+Shift+5")]
    [InlineData("Ctrl+Alt+Shift+F8")]
    public void Safe_combinations_are_allowed(string text)
    {
        var verdict = Check(text);

        Assert.True(verdict.Allowed, verdict.Reason);
    }

    [Theory]
    [InlineData("Ctrl+C")]
    [InlineData("Ctrl+V")]
    [InlineData("Alt+F4")]
    [InlineData("Ctrl+F5")]
    [InlineData("Ctrl+Shift+T")]
    [InlineData("Ctrl+Alt+K")] // AltGr on many layouts
    [InlineData("Alt+Space")]
    [InlineData("Shift+F10")]
    [InlineData("Ctrl+Shift+Alt")]
    public void Combinations_without_the_windows_key_are_refused(string text)
    {
        if (text == "Ctrl+Shift+Alt")
        {
            Assert.False(HotkeyBinding.TryParse(text, out _)); // no key: never reaches the policy
            return;
        }

        var verdict = Check(text);

        Assert.False(verdict.Allowed);
        Assert.False(string.IsNullOrWhiteSpace(verdict.Reason));
    }

    [Theory]
    [InlineData("Ctrl+Alt+Shift+K")]
    [InlineData("Ctrl+Alt+Shift+Z")]
    public void Ctrl_alt_shift_with_a_letter_is_refused(string text)
    {
        Assert.False(Check(text).Allowed);
    }

    [Theory]
    [InlineData("Win+L")]
    [InlineData("Win+D")]
    [InlineData("Win+E")]
    [InlineData("Win+V")]
    [InlineData("Win+1")]
    [InlineData("Win+Space")]
    [InlineData("Win+F1")]
    [InlineData("Win+P")]
    public void Win_plus_a_single_key_is_always_refused(string text)
    {
        Assert.False(Check(text).Allowed);
    }

    [Theory]
    [InlineData("Win+Alt+G")] // Game Bar
    [InlineData("Win+Alt+R")]
    [InlineData("Win+Alt+B")] // HDR
    [InlineData("Win+Alt+D")] // clock flyout
    [InlineData("Win+Alt+M")]
    [InlineData("Win+Alt+K")]
    [InlineData("Win+Alt+T")]
    [InlineData("Win+Alt+1")] // jump lists
    [InlineData("Win+Alt+0")]
    [InlineData("Win+Ctrl+D")] // virtual desktops
    [InlineData("Win+Ctrl+F4")]
    [InlineData("Win+Ctrl+S")]
    [InlineData("Win+Ctrl+Space")]
    [InlineData("Win+Shift+S")] // snip
    [InlineData("Win+Shift+M")]
    [InlineData("Win+Shift+3")]
    [InlineData("Win+Ctrl+Shift+B")]
    [InlineData("Win+Ctrl+Alt+Shift+W")] // the Office key
    [InlineData("Win+Ctrl+Alt+Shift+Space")]
    public void Combinations_windows_uses_are_refused(string text)
    {
        var verdict = Check(text);

        Assert.False(verdict.Allowed);
        Assert.False(string.IsNullOrWhiteSpace(verdict.Reason));
    }
}

public class ShortcutCatalogTests
{
    [Fact]
    public void Only_hide_show_and_expand_have_defaults_and_every_default_passes_the_policy()
    {
        var withDefaults = ShortcutCatalog.All.Where(action => action.Default is not null).Select(action => action.Id).ToList();

        Assert.Equal([ShortcutCatalog.ToggleVisibility, ShortcutCatalog.ToggleExpanded], withDefaults);
        Assert.All(ShortcutCatalog.All.Where(action => action.Default is not null), action => Assert.True(HotkeyPolicy.Check(action.Default!.Value).Allowed));
        Assert.Equal("Win+Alt+P", ShortcutCatalog.Find(ShortcutCatalog.ToggleVisibility)!.Default.ToString());
    }

    [Fact]
    public void Defaults_do_not_collide_with_each_other()
    {
        var defaults = ShortcutCatalog.All.Where(action => action.Default is not null).Select(action => action.Default).ToList();

        Assert.Equal(defaults.Count, defaults.Distinct().Count());
    }

    [Fact]
    public void There_is_an_open_action_for_every_widget_and_ids_are_unique()
    {
        foreach (var widget in Widgets.WidgetCatalog.All)
        {
            Assert.True(ShortcutCatalog.IsKnown("open:" + widget.Id));
        }

        Assert.Equal("pomodoro", ShortcutCatalog.WidgetOf("open:pomodoro"));
        Assert.Null(ShortcutCatalog.WidgetOf("nextPage"));
        Assert.Equal(ShortcutCatalog.All.Count, ShortcutCatalog.All.Select(action => action.Id).Distinct().Count());
    }
}

public class ShortcutManagerTests
{
    private sealed class FakeHotkeys : IHotkeyService
    {
        public Dictionary<int, HotkeyBinding> Registered { get; } = [];

        public HashSet<HotkeyBinding> OwnedByOthers { get; } = [];

        public event EventHandler<int>? Pressed;

        public bool TryRegister(int id, HotkeyBinding binding)
        {
            if (OwnedByOthers.Contains(binding))
            {
                return false;
            }

            Registered[id] = binding;
            return true;
        }

        public void Unregister(int id) => Registered.Remove(id);

        public void Press(int id) => Pressed?.Invoke(this, id);

        public void Dispose()
        {
        }
    }

    private static HotkeyBinding Binding(string text)
    {
        Assert.True(HotkeyBinding.TryParse(text, out var binding));
        return binding;
    }

    private static ShortcutState State(ShortcutManager manager, string id) => manager.States.Single(state => state.Id == id);

    private static (ShortcutManager Manager, FakeHotkeys Hotkeys) Create(IReadOnlyDictionary<string, string>? overrides = null)
    {
        var hotkeys = new FakeHotkeys();
        var manager = new ShortcutManager(hotkeys);
        manager.Apply(overrides);
        return (manager, hotkeys);
    }

    [Fact]
    public void Apply_registers_only_the_defaults_and_nothing_else()
    {
        var (manager, hotkeys) = Create();

        Assert.Equal(2, hotkeys.Registered.Count);
        Assert.Equal(ShortcutStatus.Active, State(manager, ShortcutCatalog.ToggleVisibility).Status);
        Assert.Equal("Win+Alt+O", State(manager, ShortcutCatalog.ToggleExpanded).Binding);
        Assert.Equal(ShortcutStatus.Unbound, State(manager, ShortcutCatalog.NextPage).Status);
    }

    [Fact]
    public void Apply_uses_saved_choices_and_an_empty_text_unbinds_a_default()
    {
        var (manager, hotkeys) = Create(new Dictionary<string, string>
        {
            [ShortcutCatalog.NextPage] = "Win+Alt+J",
            [ShortcutCatalog.ToggleExpanded] = string.Empty,
        });

        Assert.Equal(ShortcutStatus.Active, State(manager, ShortcutCatalog.NextPage).Status);
        Assert.Equal(ShortcutStatus.Unbound, State(manager, ShortcutCatalog.ToggleExpanded).Status);
        Assert.Equal(2, hotkeys.Registered.Count); // hide/show and next page
    }

    [Fact]
    public void Apply_reports_a_refused_combination_and_does_not_register_it()
    {
        var (manager, hotkeys) = Create(new Dictionary<string, string> { [ShortcutCatalog.NextPage] = "Ctrl+C" });

        var next = State(manager, ShortcutCatalog.NextPage);
        Assert.Equal(ShortcutStatus.Refused, next.Status);
        Assert.Equal("Ctrl+C", next.Binding);
        Assert.False(string.IsNullOrWhiteSpace(next.Message));
        Assert.DoesNotContain(Binding("Ctrl+C"), hotkeys.Registered.Values);
    }

    [Fact]
    public void Apply_reports_a_combination_another_app_owns_as_in_use()
    {
        var hotkeys = new FakeHotkeys();
        hotkeys.OwnedByOthers.Add(Binding("Win+Alt+J"));
        var manager = new ShortcutManager(hotkeys);

        manager.Apply(new Dictionary<string, string> { [ShortcutCatalog.NextPage] = "Win+Alt+J" });

        Assert.Equal(ShortcutStatus.InUse, State(manager, ShortcutCatalog.NextPage).Status);
        Assert.Contains("Win+Alt+J", State(manager, ShortcutCatalog.NextPage).Message);
    }

    [Fact]
    public void Apply_gives_a_duplicate_to_the_first_action_only()
    {
        var (manager, hotkeys) = Create(new Dictionary<string, string>
        {
            [ShortcutCatalog.NextPage] = "Win+Alt+J",
            [ShortcutCatalog.PreviousPage] = "Win+Alt+J",
        });

        Assert.Equal(ShortcutStatus.Active, State(manager, ShortcutCatalog.NextPage).Status);
        Assert.Equal(ShortcutStatus.Refused, State(manager, ShortcutCatalog.PreviousPage).Status);
        Assert.Equal(1, hotkeys.Registered.Values.Count(binding => binding == Binding("Win+Alt+J")));
    }

    [Fact]
    public void Applying_again_with_nothing_new_registers_nothing_twice()
    {
        var registrations = 0;
        var hotkeys = new CountingHotkeys(() => registrations++);
        var manager = new ShortcutManager(hotkeys);

        manager.Apply(null);
        manager.Apply(null);

        Assert.Equal(2, registrations);
    }

    private sealed class CountingHotkeys(Action onRegister) : IHotkeyService
    {
        public event EventHandler<int>? Pressed;

        public bool TryRegister(int id, HotkeyBinding binding)
        {
            onRegister();
            return true;
        }

        public void Unregister(int id)
        {
        }

        public void Raise(int id) => Pressed?.Invoke(this, id);

        public void Dispose()
        {
        }
    }

    [Fact]
    public void Set_binds_a_new_combination_and_frees_the_old_one()
    {
        var (manager, hotkeys) = Create();

        var result = manager.Set(ShortcutCatalog.ToggleExpanded, Binding("Win+Alt+J"));

        Assert.True(result.Ok);
        Assert.Equal("Win+Alt+J", State(manager, ShortcutCatalog.ToggleExpanded).Binding);
        Assert.DoesNotContain(Binding("Win+Alt+O"), hotkeys.Registered.Values);
        Assert.Contains(Binding("Win+Alt+J"), hotkeys.Registered.Values);
    }

    [Fact]
    public void A_refused_set_changes_nothing()
    {
        var (manager, hotkeys) = Create();

        var result = manager.Set(ShortcutCatalog.ToggleExpanded, Binding("Ctrl+C"));

        Assert.False(result.Ok);
        Assert.False(string.IsNullOrWhiteSpace(result.Message));
        Assert.Equal("Win+Alt+O", State(manager, ShortcutCatalog.ToggleExpanded).Binding);
        Assert.Contains(Binding("Win+Alt+O"), hotkeys.Registered.Values);
    }

    [Fact]
    public void A_set_to_a_combination_another_app_owns_keeps_the_working_shortcut()
    {
        var (manager, hotkeys) = Create();
        hotkeys.OwnedByOthers.Add(Binding("Win+Alt+J"));

        var result = manager.Set(ShortcutCatalog.ToggleExpanded, Binding("Win+Alt+J"));

        Assert.False(result.Ok);
        Assert.Equal("Win+Alt+O", State(manager, ShortcutCatalog.ToggleExpanded).Binding);
        Assert.Equal(ShortcutStatus.Active, State(manager, ShortcutCatalog.ToggleExpanded).Status);
        Assert.Contains(Binding("Win+Alt+O"), hotkeys.Registered.Values);
    }

    [Fact]
    public void A_set_to_a_combination_another_action_uses_is_refused()
    {
        var (manager, _) = Create();

        var result = manager.Set(ShortcutCatalog.NextPage, Binding("Win+Alt+P"));

        Assert.False(result.Ok);
        Assert.Contains("Hide or show", result.Message);
        Assert.Equal(ShortcutStatus.Unbound, State(manager, ShortcutCatalog.NextPage).Status);
    }

    [Fact]
    public void Set_null_clears_a_shortcut_and_unknown_ids_are_rejected()
    {
        var (manager, hotkeys) = Create();

        Assert.True(manager.Set(ShortcutCatalog.ToggleExpanded, null).Ok);
        Assert.Equal(ShortcutStatus.Unbound, State(manager, ShortcutCatalog.ToggleExpanded).Status);
        Assert.DoesNotContain(Binding("Win+Alt+O"), hotkeys.Registered.Values);

        Assert.False(manager.Set("ghost", Binding("Win+Alt+J")).Ok);
    }

    [Fact]
    public void Pressing_a_registered_hotkey_raises_its_action()
    {
        var (manager, hotkeys) = Create(new Dictionary<string, string> { [ShortcutCatalog.NextPage] = "Win+Alt+J" });
        var triggered = new List<string>();
        manager.ActionTriggered += (_, action) => triggered.Add(action);

        hotkeys.Press(hotkeys.Registered.Single(pair => pair.Value == Binding("Win+Alt+J")).Key);
        hotkeys.Press(hotkeys.Registered.Single(pair => pair.Value == Binding("Win+Alt+P")).Key);

        Assert.Equal([ShortcutCatalog.NextPage, ShortcutCatalog.ToggleVisibility], triggered);
    }

    [Fact]
    public void Changed_is_raised_by_apply_and_set()
    {
        var (manager, _) = Create();
        var changes = 0;
        manager.Changed += (_, _) => changes++;

        manager.Apply(null);
        manager.Set(ShortcutCatalog.NextPage, Binding("Win+Alt+J"));

        Assert.Equal(2, changes);
    }
}

public class ShortcutBridgeTests
{
    private sealed class FakeAutostart : IAutostartService
    {
        public bool IsEnabled { get; private set; }

        public void SetEnabled(bool enabled) => IsEnabled = enabled;
    }

    private sealed class MemoryStore : ISettingsStore
    {
        public AppSettings Current { get; set; } = new();

        public Task<AppSettings> LoadAsync(CancellationToken cancellationToken = default) => Task.FromResult(Current);

        public Task SaveAsync(AppSettings settings, CancellationToken cancellationToken = default)
        {
            Current = settings.Normalized();
            return Task.CompletedTask;
        }
    }

    private sealed class FakeHotkeys : IHotkeyService
    {
        public Dictionary<int, HotkeyBinding> Registered { get; } = [];

        public event EventHandler<int>? Pressed;

        public bool TryRegister(int id, HotkeyBinding binding)
        {
            Registered[id] = binding;
            return true;
        }

        public void Unregister(int id) => Registered.Remove(id);

        public void Press(int id) => Pressed?.Invoke(this, id);

        public void Dispose()
        {
        }
    }

    private sealed class FakeRecorder : IShortcutRecorder
    {
        public bool IsSupported => true;

        public HotkeyBinding? Result { get; set; }

        public bool Cancelled { get; private set; }

        public Task<HotkeyBinding?> RecordAsync(CancellationToken cancellationToken = default) => Task.FromResult(Result);

        public void Cancel() => Cancelled = true;
    }

    private static (PeninsulaApp App, MemoryStore Store, FakeHotkeys Hotkeys, FakeRecorder Recorder) Create(
        TimeProvider? clock = null)
    {
        var store = new MemoryStore();
        var hotkeys = new FakeHotkeys();
        var recorder = new FakeRecorder();
        var app = new PeninsulaApp(store, new FakeAutostart(), hotkeys: hotkeys, shortcutRecorder: recorder, timeProvider: clock);
        app.ApplyShortcutSettings(store.Current);
        return (app, store, hotkeys, recorder);
    }

    private static async Task<BridgeMessage> Call(PeninsulaApp app, string channel, string? payloadJson = null)
    {
        var request = payloadJson is null
            ? $$"""{"id":"1","kind":"request","channel":"{{channel}}"}"""
            : $$"""{"id":"1","kind":"request","channel":"{{channel}}","payload":{{payloadJson}}}""";
        var json = await app.Router.HandleAsync(request);
        return JsonSerializer.Deserialize<BridgeMessage>(json!, BridgeJson.Options)!;
    }

    private static JsonElement Row(BridgeMessage response, string id) =>
        response.Payload!.Value.GetProperty("items").EnumerateArray().Single(item => item.GetProperty("id").GetString() == id);

    [Fact]
    public async Task State_lists_every_action_with_its_default_and_status()
    {
        var (app, _, _, _) = Create();

        var response = await Call(app, "shortcuts.getState");

        Assert.Null(response.Error);
        Assert.True(response.Payload!.Value.GetProperty("canRecord").GetBoolean());
        var visibility = Row(response, "toggleVisibility");
        Assert.Equal("Win+Alt+P", visibility.GetProperty("binding").GetString());
        Assert.Equal("Win+Alt+P", visibility.GetProperty("defaultBinding").GetString());
        Assert.Equal("active", visibility.GetProperty("status").GetString());
        Assert.Equal("unbound", Row(response, "nextPage").GetProperty("status").GetString());
        Assert.Contains(response.Payload!.Value.GetProperty("items").EnumerateArray(), item => item.GetProperty("id").GetString() == "open:pomodoro");
    }

    [Fact]
    public async Task Set_registers_saves_and_returns_the_new_state()
    {
        var (app, store, hotkeys, _) = Create();

        var response = await Call(app, "shortcuts.set", """{"id":"nextPage","binding":"alt+win+j"}""");

        Assert.Null(response.Error);
        Assert.Equal("Win+Alt+J", Row(response, "nextPage").GetProperty("binding").GetString());
        Assert.Equal("Win+Alt+J", store.Current.Shortcuts["nextPage"]);
        Assert.Contains(hotkeys.Registered.Values, binding => binding.ToString() == "Win+Alt+J");
    }

    [Fact]
    public async Task A_refused_set_is_an_error_and_saves_nothing()
    {
        var (app, store, _, _) = Create();

        var response = await Call(app, "shortcuts.set", """{"id":"nextPage","binding":"Ctrl+C"}""");

        Assert.NotNull(response.Error);
        Assert.Empty(store.Current.Shortcuts);
    }

    [Fact]
    public async Task Clearing_a_default_is_saved_as_unbound_and_reset_goes_back_to_the_default()
    {
        var (app, store, hotkeys, _) = Create();

        await Call(app, "shortcuts.set", """{"id":"toggleExpanded","binding":null}""");
        Assert.Equal(string.Empty, store.Current.Shortcuts["toggleExpanded"]);
        Assert.DoesNotContain(hotkeys.Registered.Values, binding => binding.ToString() == "Win+Alt+O");

        var response = await Call(app, "shortcuts.reset", """{"id":"toggleExpanded"}""");

        Assert.Null(response.Error);
        Assert.Empty(store.Current.Shortcuts);
        Assert.Equal("active", Row(response, "toggleExpanded").GetProperty("status").GetString());
    }

    [Fact]
    public async Task Bad_payloads_are_errors()
    {
        var (app, _, _, _) = Create();

        Assert.NotNull((await Call(app, "shortcuts.set")).Error);
        Assert.NotNull((await Call(app, "shortcuts.set", """{"id":"nextPage","binding":"banana"}""")).Error);
        Assert.NotNull((await Call(app, "shortcuts.set", """{"id":"ghost","binding":"Win+Alt+J"}""")).Error);
        Assert.NotNull((await Call(app, "shortcuts.reset", """{"id":"ghost"}""")).Error);
    }

    [Fact]
    public async Task Record_returns_the_pressed_combination_or_null_and_cancel_reaches_the_recorder()
    {
        var (app, _, _, recorder) = Create();
        recorder.Result = new HotkeyBinding(HotkeyModifiers.Windows | HotkeyModifiers.Alt, "K");

        var pressed = await Call(app, "shortcuts.record");
        Assert.Equal("Win+Alt+K", pressed.Payload!.Value.GetProperty("binding").GetString());

        recorder.Result = null;
        var nothing = await Call(app, "shortcuts.record");
        Assert.False(nothing.Payload!.Value.TryGetProperty("binding", out _)); // null is not written

        await Call(app, "shortcuts.cancelRecord");
        Assert.True(recorder.Cancelled);
    }

    [Fact]
    public async Task Saving_settings_with_new_shortcuts_applies_them()
    {
        var (app, _, hotkeys, _) = Create();

        await Call(app, "settings.update", """{"shortcuts":{"previousPage":"Win+Alt+H"}}""");

        Assert.Contains(hotkeys.Registered.Values, binding => binding.ToString() == "Win+Alt+H");
    }

    [Fact]
    public async Task The_timer_shortcut_starts_and_then_pauses_the_timer()
    {
        var clock = new ManualTimeProvider();
        var (app, store, hotkeys, _) = Create(clock);
        await Call(app, "shortcuts.set", """{"id":"pomodoroToggle","binding":"Win+Alt+J"}""");
        var id = hotkeys.Registered.Single(pair => pair.Value.ToString() == "Win+Alt+J").Key;
        Assert.Equal(PomodoroStatus.Idle, app.Pomodoro.State.Status);

        hotkeys.Press(id);
        await WaitFor(() => app.Pomodoro.State.Status == PomodoroStatus.Running);

        hotkeys.Press(id);
        await WaitFor(() => app.Pomodoro.State.Status == PomodoroStatus.Paused);
        Assert.NotNull(store);
    }

    private static async Task WaitFor(Func<bool> condition)
    {
        for (var i = 0; i < 200 && !condition(); i++)
        {
            await Task.Delay(10);
        }

        Assert.True(condition());
    }
}

public class ShortcutKeyTrackerTests
{
    private const uint Win = 0x5B;
    private const uint Alt = 0xA4;
    private const uint Ctrl = 0xA2;
    private const uint Shift = 0xA0;
    private const uint Escape = 0x1B;

    [Fact]
    public void A_key_pressed_with_modifiers_completes_the_combination()
    {
        var tracker = new ShortcutKeyTracker();

        Assert.Equal(KeyDisposition.Swallow, tracker.OnKey(Win, down: true, out _));
        Assert.Equal(KeyDisposition.Swallow, tracker.OnKey(Alt, down: true, out _));
        var outcome = tracker.OnKey(0x4B, down: true, out var result); // K

        Assert.Equal(KeyDisposition.Completed, outcome);
        Assert.Equal("Win+Alt+K", result.ToString());
    }

    [Theory]
    [InlineData(0x30u, "0")]
    [InlineData(0x39u, "9")]
    [InlineData(0x20u, "Space")]
    [InlineData(0x70u, "F1")]
    [InlineData(0x87u, "F24")]
    public void Digits_space_and_f_keys_are_recognised(uint virtualKey, string expected)
    {
        var tracker = new ShortcutKeyTracker();
        tracker.OnKey(Ctrl, true, out _);
        tracker.OnKey(Alt, true, out _);
        tracker.OnKey(Shift, true, out _);

        tracker.OnKey(virtualKey, true, out var result);

        Assert.Equal($"Ctrl+Alt+Shift+{expected}", result.ToString());
    }

    [Fact]
    public void Left_and_right_modifier_variants_count_the_same()
    {
        var tracker = new ShortcutKeyTracker();
        tracker.OnKey(0x5C, true, out _); // right Win
        tracker.OnKey(0xA5, true, out _); // right Alt

        tracker.OnKey(0x50, true, out var result);

        Assert.Equal("Win+Alt+P", result.ToString());
    }

    [Fact]
    public void A_released_modifier_no_longer_counts()
    {
        var tracker = new ShortcutKeyTracker();
        tracker.OnKey(Ctrl, true, out _);
        tracker.OnKey(Alt, true, out _);
        tracker.OnKey(Ctrl, false, out _);

        tracker.OnKey(0x4A, true, out var result);

        Assert.Equal("Alt+J", result.ToString());
    }

    [Fact]
    public void A_key_without_a_modifier_or_one_shortcuts_cannot_use_keeps_waiting()
    {
        var tracker = new ShortcutKeyTracker();

        Assert.Equal(KeyDisposition.Swallow, tracker.OnKey(0x4A, true, out var plain));
        Assert.Null(plain);

        tracker.OnKey(Win, true, out _);
        Assert.Equal(KeyDisposition.Swallow, tracker.OnKey(0x25, true, out var arrow)); // left arrow
        Assert.Null(arrow);
    }

    [Fact]
    public void Escape_cancels_even_with_modifiers_held()
    {
        var tracker = new ShortcutKeyTracker();
        tracker.OnKey(Win, true, out _);

        Assert.Equal(KeyDisposition.Cancelled, tracker.OnKey(Escape, true, out var result));
        Assert.Null(result);
    }

    [Fact]
    public void Releases_of_swallowed_keys_are_swallowed_and_others_pass_through()
    {
        var tracker = new ShortcutKeyTracker();
        tracker.OnKey(Win, true, out _);
        Assert.Equal(1, tracker.HeldCount);

        Assert.Equal(KeyDisposition.PassThrough, tracker.OnKey(0x41, down: false, out _)); // went down before recording
        Assert.Equal(KeyDisposition.Swallow, tracker.OnKey(Win, down: false, out _));
        Assert.Equal(0, tracker.HeldCount);
    }
}
