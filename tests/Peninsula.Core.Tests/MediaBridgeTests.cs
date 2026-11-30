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

        public Task SeekAsync(TimeSpan position, CancellationToken cancellationToken = default) =>
            Record($"seek:{position.TotalSeconds}");

        public Task ToggleShuffleAsync(CancellationToken cancellationToken = default) => Record("shuffle");

        public Task CycleRepeatAsync(CancellationToken cancellationToken = default) => Record("repeat");

        public Task SelectSessionAsync(string? sessionId, CancellationToken cancellationToken = default) =>
            Record($"select:{sessionId ?? "auto"}");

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

    private static async Task<BridgeMessage> Call(PeninsulaApp app, string channel, string? payloadJson = null)
    {
        var request = payloadJson is null
            ? $$"""{"id":"1","kind":"request","channel":"{{channel}}"}"""
            : $$"""{"id":"1","kind":"request","channel":"{{channel}}","payload":{{payloadJson}}}""";
        var json = await app.Router.HandleAsync(request);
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
    public void ToDto_carries_seek_shuffle_repeat_and_sessions()
    {
        var state = Sample with
        {
            CanSeek = true,
            Shuffle = true,
            Repeat = RepeatMode.List,
            SessionId = "spotify",
            Sessions = [new MediaSessionInfo("spotify", "Spotify", true, "Midnight City"), new MediaSessionInfo("brave", "Brave", false, null)],
        };

        var dto = MediaBridge.ToDto(state)!;

        Assert.True(dto.CanSeek);
        Assert.True(dto.Shuffle);
        Assert.Equal("list", dto.Repeat);
        Assert.Equal("spotify", dto.SessionId);
        Assert.Equal(["spotify", "brave"], dto.Sessions.Select(s => s.Id));
    }

    [Fact]
    public void ToDto_leaves_unsupported_controls_absent()
    {
        var dto = MediaBridge.ToDto(Sample)!;

        Assert.False(dto.CanSeek);
        Assert.Null(dto.Shuffle);
        Assert.Null(dto.Repeat);
        Assert.Empty(dto.Sessions);
    }

    [Theory]
    [InlineData(RepeatMode.None, "none")]
    [InlineData(RepeatMode.Track, "track")]
    [InlineData(RepeatMode.List, "list")]
    public void ToDto_names_every_repeat_mode(RepeatMode mode, string expected)
    {
        Assert.Equal(expected, MediaBridge.ToDto(Sample with { Repeat = mode })!.Repeat);
    }

    [Fact]
    public async Task Seek_passes_the_position_to_the_service()
    {
        var media = new FakeMedia();
        var app = new PeninsulaApp(new MemoryStore(), new FakeAutostart(), media);

        var response = await Call(app, MediaBridge.SeekChannel, """{"positionSeconds":90.5}""");

        Assert.Null(response.Error);
        Assert.Equal(["seek:90.5"], media.Calls);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("""{}""")]
    [InlineData("""{"positionSeconds":"soon"}""")]
    [InlineData("""{"positionSeconds":-1}""")]
    [InlineData("""{"positionSeconds":1e999}""")]
    [InlineData("""[1]""")]
    public async Task Seek_rejects_a_missing_or_bad_position(string? payload)
    {
        var media = new FakeMedia();
        var app = new PeninsulaApp(new MemoryStore(), new FakeAutostart(), media);

        var response = await Call(app, MediaBridge.SeekChannel, payload);

        Assert.NotNull(response.Error);
        Assert.Empty(media.Calls);
    }

    [Fact]
    public async Task Shuffle_and_repeat_reach_the_service()
    {
        var media = new FakeMedia();
        var app = new PeninsulaApp(new MemoryStore(), new FakeAutostart(), media);

        await Call(app, MediaBridge.ToggleShuffleChannel);
        await Call(app, MediaBridge.CycleRepeatChannel);

        Assert.Equal(["shuffle", "repeat"], media.Calls);
    }

    [Theory]
    [InlineData("""{"sessionId":"brave"}""", "select:brave")]
    [InlineData("""{"sessionId":null}""", "select:auto")]
    [InlineData("""{}""", "select:auto")]
    public async Task SelectSession_pins_a_player_or_returns_to_automatic(string payload, string expected)
    {
        var media = new FakeMedia();
        var app = new PeninsulaApp(new MemoryStore(), new FakeAutostart(), media);

        var response = await Call(app, MediaBridge.SelectSessionChannel, payload);

        Assert.Null(response.Error);
        Assert.Equal([expected], media.Calls);
    }

    [Fact]
    public async Task SelectSession_rejects_a_non_string_id()
    {
        var media = new FakeMedia();
        var app = new PeninsulaApp(new MemoryStore(), new FakeAutostart(), media);

        var response = await Call(app, MediaBridge.SelectSessionChannel, """{"sessionId":5}""");

        Assert.NotNull(response.Error);
        Assert.Empty(media.Calls);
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
