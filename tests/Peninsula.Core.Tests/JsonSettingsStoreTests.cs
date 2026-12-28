using Peninsula.Core.Settings;

namespace Peninsula.Core.Tests;

public sealed class JsonSettingsStoreTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "peninsula-tests-" + Guid.NewGuid().ToString("N"));

    private string FilePath => Path.Combine(_directory, "settings.json");

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Fact]
    public async Task Missing_file_returns_defaults()
    {
        using var store = new JsonSettingsStore(FilePath);

        var settings = await store.LoadAsync();

        Assert.Equal(new AppSettings().EnabledWidgets, settings.EnabledWidgets);
        Assert.True(settings.HideOnFullscreen);
    }

    [Fact]
    public async Task Saved_settings_round_trip()
    {
        using var store = new JsonSettingsStore(FilePath);

        await store.SaveAsync(new AppSettings { EnabledWidgets = ["pomodoro", "clock"], HideOnFullscreen = false });
        var loaded = await store.LoadAsync();

        Assert.Equal(["pomodoro", "clock"], loaded.EnabledWidgets);
        Assert.False(loaded.HideOnFullscreen);
    }

    [Fact]
    public async Task Corrupt_file_falls_back_to_defaults()
    {
        Directory.CreateDirectory(_directory);
        await File.WriteAllTextAsync(FilePath, "{ definitely not json");
        using var store = new JsonSettingsStore(FilePath);

        var settings = await store.LoadAsync();

        Assert.True(settings.HideOnFullscreen);
    }

    [Fact]
    public async Task Unknown_and_duplicate_widgets_are_dropped_on_load()
    {
        Directory.CreateDirectory(_directory);
        await File.WriteAllTextAsync(FilePath, """{"enabledWidgets":["clock","ghost","clock"]}""");
        using var store = new JsonSettingsStore(FilePath);

        var settings = await store.LoadAsync();

        Assert.Equal(["pomodoro", "clock"], settings.EnabledWidgets); // a file with no version also gets the newer widgets, in the old stacking order
    }

    [Fact]
    public async Task Unknown_and_duplicate_widgets_are_dropped_from_a_current_file()
    {
        Directory.CreateDirectory(_directory);
        await File.WriteAllTextAsync(FilePath, $$"""{"settingsVersion":{{AppSettings.CurrentVersion}},"enabledWidgets":["clock","ghost","clock"]}""");
        using var store = new JsonSettingsStore(FilePath);

        var settings = await store.LoadAsync();

        Assert.Equal(["clock"], settings.EnabledWidgets);
    }

    [Fact]
    public async Task An_old_file_gets_new_widgets_added_once_and_then_respects_removals()
    {
        Directory.CreateDirectory(_directory);
        await File.WriteAllTextAsync(FilePath, """{"enabledWidgets":["clock","nowplaying"]}""");
        using var store = new JsonSettingsStore(FilePath);

        var migrated = await store.LoadAsync();
        Assert.Equal(["nowplaying", "pomodoro", "clock"], migrated.EnabledWidgets);
        Assert.Equal(AppSettings.CurrentVersion, migrated.SettingsVersion);

        // The user removes the timer; saved settings carry the current version, so it is not added back.
        await store.SaveAsync(migrated with { EnabledWidgets = ["nowplaying", "clock"] });
        var reloaded = await store.LoadAsync();
        Assert.Equal(["nowplaying", "clock"], reloaded.EnabledWidgets);
    }

    [Fact]
    public async Task A_version_2_file_keeps_the_stacking_order_it_always_had()
    {
        // Before version 3 the expanded island stacked player, timer, clock whatever the list said.
        Directory.CreateDirectory(_directory);
        await File.WriteAllTextAsync(FilePath, """{"settingsVersion":2,"enabledWidgets":["clock","nowplaying","pomodoro"]}""");
        using var store = new JsonSettingsStore(FilePath);

        var migrated = await store.LoadAsync();

        Assert.Equal(["nowplaying", "pomodoro", "clock"], migrated.EnabledWidgets);
        Assert.Equal(AppSettings.CurrentVersion, migrated.SettingsVersion);
    }

    [Fact]
    public async Task A_current_file_keeps_the_order_the_user_chose()
    {
        Directory.CreateDirectory(_directory);
        await File.WriteAllTextAsync(
            FilePath,
            $$"""{"settingsVersion":{{AppSettings.CurrentVersion}},"enabledWidgets":["clock","pomodoro","nowplaying"]}""");
        using var store = new JsonSettingsStore(FilePath);

        var loaded = await store.LoadAsync();

        Assert.Equal(["clock", "pomodoro", "nowplaying"], loaded.EnabledWidgets);
    }

    [Fact]
    public async Task The_clock_cannot_be_turned_off_and_comes_back_at_the_end()
    {
        Directory.CreateDirectory(_directory);
        await File.WriteAllTextAsync(
            FilePath,
            $$"""{"settingsVersion":{{AppSettings.CurrentVersion}},"enabledWidgets":["pomodoro"]}""");
        using var store = new JsonSettingsStore(FilePath);

        var loaded = await store.LoadAsync();

        Assert.Equal(["pomodoro", "clock"], loaded.EnabledWidgets);
        Assert.Equal(["nowplaying", "pomodoro", "clock"], new AppSettings().EnabledWidgets);
    }

    [Fact]
    public async Task Pomodoro_and_compact_widget_settings_round_trip_and_are_repaired()
    {
        using var store = new JsonSettingsStore(FilePath);
        var defaults = await store.LoadAsync();
        Assert.Equal(25, defaults.Pomodoro.WorkMinutes);
        Assert.Equal(5, defaults.Pomodoro.BreakMinutes);
        Assert.False(defaults.Pomodoro.AutoStartNext);
        Assert.True(defaults.Pomodoro.Sound);
        Assert.Equal(["nowplaying", "pomodoro"], defaults.CompactWidgets);

        await store.SaveAsync(new AppSettings
        {
            Pomodoro = new Peninsula.Core.Pomodoro.PomodoroSettings { WorkMinutes = 50, BreakMinutes = 10, AutoStartNext = true, Sound = false },
            CompactWidgets = ["pomodoro"],
        });
        var loaded = await store.LoadAsync();
        Assert.Equal(50, loaded.Pomodoro.WorkMinutes);
        Assert.Equal(10, loaded.Pomodoro.BreakMinutes);
        Assert.True(loaded.Pomodoro.AutoStartNext);
        Assert.False(loaded.Pomodoro.Sound);
        Assert.Equal(["pomodoro"], loaded.CompactWidgets);

        await File.WriteAllTextAsync(
            FilePath,
            $$"""{"settingsVersion":{{AppSettings.CurrentVersion}},"pomodoro":{"workMinutes":9999,"breakMinutes":-3},"compactWidgets":["ghost","pomodoro","pomodoro"]}""");
        var repaired = await store.LoadAsync();
        Assert.Equal(180, repaired.Pomodoro.WorkMinutes);
        Assert.Equal(1, repaired.Pomodoro.BreakMinutes);
        Assert.Equal(["pomodoro"], repaired.CompactWidgets);
    }

    [Fact]
    public async Task Visualizer_style_defaults_to_framed_round_trips_and_repairs_unknown_values()
    {
        using var store = new JsonSettingsStore(FilePath);
        Assert.Equal("framed", (await store.LoadAsync()).VisualizerStyle);

        foreach (var style in VisualizerStyles.All)
        {
            await store.SaveAsync(new AppSettings { VisualizerStyle = style });
            Assert.Equal(style, (await store.LoadAsync()).VisualizerStyle);
        }

        await File.WriteAllTextAsync(FilePath, """{"visualizerStyle":"disco"}""");
        Assert.Equal("framed", (await store.LoadAsync()).VisualizerStyle);

        await File.WriteAllTextAsync(FilePath, """{"visualizerStyle":null}""");
        Assert.Equal("framed", (await store.LoadAsync()).VisualizerStyle);
    }

    [Fact]
    public async Task Visualizer_sensitivity_defaults_to_one_round_trips_and_is_limited()
    {
        using var store = new JsonSettingsStore(FilePath);
        Assert.Equal(1.0, (await store.LoadAsync()).VisualizerSensitivity);

        await store.SaveAsync(new AppSettings { VisualizerSensitivity = 1.4 });
        Assert.Equal(1.4, (await store.LoadAsync()).VisualizerSensitivity);

        await File.WriteAllTextAsync(FilePath, """{"visualizerSensitivity":99}""");
        Assert.Equal(2.0, (await store.LoadAsync()).VisualizerSensitivity);

        await File.WriteAllTextAsync(FilePath, """{"visualizerSensitivity":-3}""");
        Assert.Equal(0.5, (await store.LoadAsync()).VisualizerSensitivity);
    }

    [Fact]
    public void Sensitivity_maps_to_a_contrast_and_ignores_non_numbers()
    {
        Assert.Equal(2.0, VisualizerSensitivity.ContrastFor(1));
        Assert.Equal(1.0, VisualizerSensitivity.ContrastFor(0.5));
        Assert.Equal(4.0, VisualizerSensitivity.ContrastFor(2));
        Assert.Equal(VisualizerSensitivity.Default, VisualizerSensitivity.Clamp(double.NaN));
        Assert.Equal(VisualizerSensitivity.Default, VisualizerSensitivity.Clamp(double.PositiveInfinity));
    }

    [Fact]
    public async Task Shortcuts_default_to_nothing_saved_and_round_trip_in_canonical_form()
    {
        using var store = new JsonSettingsStore(FilePath);
        Assert.Empty((await store.LoadAsync()).Shortcuts);

        await store.SaveAsync(new AppSettings { Shortcuts = new Dictionary<string, string> { ["nextPage"] = "alt+win+j", ["toggleExpanded"] = "" } });

        var loaded = await store.LoadAsync();
        Assert.Equal("Win+Alt+J", loaded.Shortcuts["nextPage"]);
        Assert.Equal(string.Empty, loaded.Shortcuts["toggleExpanded"]);
    }

    [Fact]
    public async Task Shortcuts_drop_unknown_actions_garbage_and_entries_equal_to_the_default()
    {
        using var store = new JsonSettingsStore(FilePath);
        Directory.CreateDirectory(_directory);
        await File.WriteAllTextAsync(FilePath, """
            {"shortcuts":{"ghost":"Win+Alt+J","nextPage":"banana","toggleVisibility":"win+alt+p","previousPage":""}}
            """);

        var loaded = await store.LoadAsync();

        Assert.Empty(loaded.Shortcuts); // unknown, unparseable, same as the default, and unbound-by-default are all dropped
    }

    [Fact]
    public async Task The_old_toggle_hotkey_moves_into_shortcuts_and_disappears_from_the_file()
    {
        using var store = new JsonSettingsStore(FilePath);
        Directory.CreateDirectory(_directory);
        await File.WriteAllTextAsync(FilePath, """{"settingsVersion":3,"toggleHotkey":"ctrl+alt+shift+f5"}""");

        var loaded = await store.LoadAsync();
        Assert.Null(loaded.ToggleHotkey);
        Assert.Equal("Ctrl+Alt+Shift+F5", loaded.Shortcuts[Input.ShortcutCatalog.ToggleVisibility]);

        await store.SaveAsync(loaded);
        Assert.DoesNotContain("toggleHotkey", await File.ReadAllTextAsync(FilePath));

        await File.WriteAllTextAsync(FilePath, """{"toggleHotkey":"banana"}""");
        Assert.Empty((await store.LoadAsync()).Shortcuts); // garbage means the default again
    }

    [Fact]
    public async Task The_tour_is_unseen_until_saved_as_seen_even_in_an_older_file()
    {
        Directory.CreateDirectory(_directory);
        await File.WriteAllTextAsync(FilePath, """{"settingsVersion":3}""");
        using var store = new JsonSettingsStore(FilePath);
        var older = await store.LoadAsync();
        Assert.False(older.TourSeen);

        await store.SaveAsync(older with { TourSeen = true });
        Assert.True((await store.LoadAsync()).TourSeen);
    }

    [Fact]
    public async Task Save_leaves_no_temp_file_behind()
    {
        using var store = new JsonSettingsStore(FilePath);

        await store.SaveAsync(new AppSettings());

        Assert.False(File.Exists(FilePath + ".tmp"));
    }
}
