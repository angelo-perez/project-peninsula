using System.Text.Json;
using Peninsula.Core.Bridge;
using Peninsula.Core.Media;
using Peninsula.Core.Platform;
using Peninsula.Core.Settings;

namespace Peninsula.Core.Tests;

public class MediaBridgeTests
{
    private sealed class FakeAutostart : IAutostartService
    {
        public bool IsEnabled { get; private set; }

        public void SetEnabled(bool enabled) => IsEnabled = enabled;
    }

    private sealed class MemoryStore : ISettingsStore
    {
        public Task<AppSettings> LoadAsync(CancellationToken cancellationToken = default) => Task.FromResult(new AppSettings());

        public Task SaveAsync(AppSettings settings, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    private sealed class FakeMedia : IMediaSessionService
    {
        public MediaState? Current { get; set; }

        public List<string> Calls { get; } = [];

#pragma warning disable CS0067 // Part of the interface; these tests do not raise it.
        public event EventHandler<MediaState?>? Changed;
#pragma warning restore CS0067

        public Task PlayPauseAsync(CancellationToken cancellationToken = default) => Record("playPause");

        public Task NextAsync(CancellationToken cancellationToken = default) => Record("next");

        public Task PreviousAsync(CancellationToken cancellationToken = default) => Record("previous");

        public void Dispose()
        {
        }

        private Task Record(string call)
        {
            Calls.Add(call);
            return Task.CompletedTask;
        }
    }

    private static readonly MediaState Sample = new(
        "Midnight City", "M83", "Spotify", IsPlaying: true,
        Position: TimeSpan.FromSeconds(62), Duration: TimeSpan.FromSeconds(244),
        ArtworkDataUrl: "data:image/png;base64,AAAA", CanGoNext: true, CanGoPrevious: false);

    private static async Task<BridgeMessage> Call(PeninsulaApp app, string channel)
    {
        var json = await app.Router.HandleAsync($$"""{"id":"1","kind":"request","channel":"{{channel}}"}""");
        return JsonSerializer.Deserialize<BridgeMessage>(json!, BridgeJson.Options)!;
    }

    [Fact]
    public void ToDto_converts_timespans_to_seconds()
    {
        var dto = MediaBridge.ToDto(Sample)!;

        Assert.Equal(62, dto.PositionSeconds);
        Assert.Equal(244, dto.DurationSeconds);
        Assert.Equal("Midnight City", dto.Title);
        Assert.True(dto.CanGoNext);
        Assert.False(dto.CanGoPrevious);
    }

    [Fact]
    public void ToDto_of_nothing_is_null()
    {
        Assert.Null(MediaBridge.ToDto(null));
    }

    [Fact]
    public async Task GetState_returns_the_current_track_in_camel_case()
    {
        var app = new PeninsulaApp(new MemoryStore(), new FakeAutostart(), new FakeMedia { Current = Sample });

        var response = await Call(app, MediaBridge.GetStateChannel);

        var payload = response.Payload!.Value;
        Assert.Equal("Midnight City", payload.GetProperty("title").GetString());
        Assert.True(payload.GetProperty("isPlaying").GetBoolean());
        Assert.Equal(62, payload.GetProperty("positionSeconds").GetDouble());
    }

    [Fact]
    public async Task GetState_without_a_session_has_no_payload()
    {
        var app = new PeninsulaApp(new MemoryStore(), new FakeAutostart(), new FakeMedia());

        var response = await Call(app, MediaBridge.GetStateChannel);

        Assert.Null(response.Error);
        Assert.Null(response.Payload);
    }

    [Fact]
    public async Task Transport_channels_reach_the_service()
    {
        var media = new FakeMedia { Current = Sample };
        var app = new PeninsulaApp(new MemoryStore(), new FakeAutostart(), media);

        await Call(app, MediaBridge.PlayPauseChannel);
        await Call(app, MediaBridge.NextChannel);
        await Call(app, MediaBridge.PreviousChannel);

        Assert.Equal(["playPause", "next", "previous"], media.Calls);
    }

    [Fact]
    public async Task Without_a_platform_service_the_channels_still_answer()
    {
        var app = new PeninsulaApp(new MemoryStore(), new FakeAutostart());

        var state = await Call(app, MediaBridge.GetStateChannel);
        var toggle = await Call(app, MediaBridge.PlayPauseChannel);

        Assert.Null(state.Error);
        Assert.Null(toggle.Error);
    }

    [Fact]
    public void Changed_event_uses_the_media_changed_channel()
    {
        var message = JsonSerializer.Deserialize<BridgeMessage>(MediaBridge.CreateChangedEvent(Sample), BridgeJson.Options)!;

        Assert.Equal(BridgeMessage.KindEvent, message.Kind);
        Assert.Equal("media.changed", message.Channel);
        Assert.Equal("M83", message.Payload!.Value.GetProperty("artist").GetString());
    }

    [Fact]
    public void Changed_event_for_nothing_playing_has_no_payload()
    {
        var message = JsonSerializer.Deserialize<BridgeMessage>(MediaBridge.CreateChangedEvent(null), BridgeJson.Options)!;

        Assert.Null(message.Payload);
    }

    [Fact]
    public void The_catalog_offers_now_playing()
    {
        Assert.True(Widgets.WidgetCatalog.IsKnown("nowplaying"));
    }

    [Theory]
    [InlineData("Spotify.exe", "Spotify")]
    [InlineData("Spotify", "Spotify")]
    [InlineData("chrome.exe", "Chrome")]
    [InlineData("Microsoft.ZuneMusic_8wekyb3d8bbwe!Microsoft.ZuneMusic", "ZuneMusic")]
    [InlineData("  ", null)]
    [InlineData(null, null)]
    public void SourceAppName_makes_ids_readable(string? id, string? expected)
    {
        Assert.Equal(expected, SourceAppName.Friendly(id));
    }
}
