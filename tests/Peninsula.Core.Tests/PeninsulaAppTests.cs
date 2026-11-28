using System.Text.Json;
using Peninsula.Core.Bridge;
using Peninsula.Core.Platform;
using Peninsula.Core.Settings;

namespace Peninsula.Core.Tests;

public class PeninsulaAppTests
{
    private sealed class FakeAutostart : IAutostartService
    {
        public bool IsEnabled { get; private set; }

        public void SetEnabled(bool enabled) => IsEnabled = enabled;
    }

    private sealed class MemoryStore : ISettingsStore
    {
        public AppSettings Current { get; private set; } = new();

        public Task<AppSettings> LoadAsync(CancellationToken cancellationToken = default) => Task.FromResult(Current);

        public Task SaveAsync(AppSettings settings, CancellationToken cancellationToken = default)
        {
            Current = settings;
            return Task.CompletedTask;
        }
    }

    private static async Task<BridgeMessage> Call(PeninsulaApp app, string channel, string? payloadJson = null)
    {
        var request = payloadJson is null
            ? $$"""{"id":"1","kind":"request","channel":"{{channel}}"}"""
            : $$"""{"id":"1","kind":"request","channel":"{{channel}}","payload":{{payloadJson}}}""";
        var json = await app.Router.HandleAsync(request);
        return JsonSerializer.Deserialize<BridgeMessage>(json!, BridgeJson.Options)!;
    }

    [Fact]
    public async Task Widgets_list_includes_the_clock()
    {
        var app = new PeninsulaApp(new MemoryStore(), new FakeAutostart());

        var response = await Call(app, "widgets.list");

        Assert.Equal("clock", response.Payload!.Value[0].GetProperty("id").GetString());
    }

    [Fact]
    public async Task Settings_get_reports_the_real_autostart_state()
    {
        var autostart = new FakeAutostart();
        autostart.SetEnabled(true);
        var app = new PeninsulaApp(new MemoryStore(), autostart);

        var response = await Call(app, "settings.get");

        Assert.True(response.Payload!.Value.GetProperty("startWithWindows").GetBoolean());
    }

    [Fact]
    public async Task Settings_update_saves_and_applies_autostart()
    {
        var store = new MemoryStore();
        var autostart = new FakeAutostart();
        var app = new PeninsulaApp(store, autostart);

        var response = await Call(app, "settings.update", """{"enabledWidgets":["clock","ghost"],"startWithWindows":true,"hideOnFullscreen":false}""");

        Assert.Null(response.Error);
        Assert.True(autostart.IsEnabled);
        Assert.Equal(["clock"], store.Current.EnabledWidgets);
        Assert.False(store.Current.HideOnFullscreen);
    }

    [Fact]
    public async Task Settings_update_without_payload_is_an_error()
    {
        var app = new PeninsulaApp(new MemoryStore(), new FakeAutostart());

        var response = await Call(app, "settings.update");

        Assert.NotNull(response.Error);
    }
}
