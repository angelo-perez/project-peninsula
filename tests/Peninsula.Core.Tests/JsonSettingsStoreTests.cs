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

        await store.SaveAsync(new AppSettings { EnabledWidgets = [], HideOnFullscreen = false });
        var loaded = await store.LoadAsync();

        Assert.Empty(loaded.EnabledWidgets);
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

        Assert.Equal(["clock"], settings.EnabledWidgets);
    }

    [Fact]
    public async Task Toggle_hotkey_defaults_round_trips_and_repairs_garbage()
    {
        using var store = new JsonSettingsStore(FilePath);
        Assert.Equal("Win+Alt+P", (await store.LoadAsync()).ToggleHotkey);

        await store.SaveAsync(new AppSettings { ToggleHotkey = "ctrl+shift+space" });
        Assert.Equal("Ctrl+Shift+Space", (await store.LoadAsync()).ToggleHotkey);

        await File.WriteAllTextAsync(FilePath, """{"toggleHotkey":"banana"}""");
        Assert.Equal("Win+Alt+P", (await store.LoadAsync()).ToggleHotkey);
    }

    [Fact]
    public async Task Save_leaves_no_temp_file_behind()
    {
        using var store = new JsonSettingsStore(FilePath);

        await store.SaveAsync(new AppSettings());

        Assert.False(File.Exists(FilePath + ".tmp"));
    }
}
