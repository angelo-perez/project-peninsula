using System.Text.Json;
using Peninsula.Core.Bridge;
using Peninsula.Core.Platform;

namespace Peninsula.Core.Media;

/// <summary>One player in the switcher.</summary>
public sealed record MediaSessionDto(string Id, string AppName, bool IsPlaying, string? Title);

/// <summary>What the UI receives for "now playing". Positions are seconds, which is what the UI animates with.</summary>
/// <param name="Repeat">"none", "track" or "list"; absent when the source has no repeat control.</param>
public sealed record MediaStateDto(
    string? Title,
    string? Artist,
    string? SourceApp,
    bool IsPlaying,
    double PositionSeconds,
    double DurationSeconds,
    string? ArtworkDataUrl,
    bool CanGoNext,
    bool CanGoPrevious,
    bool CanSeek,
    bool? Shuffle,
    string? Repeat,
    string? SessionId,
    IReadOnlyList<MediaSessionDto> Sessions);

/// <summary>
/// Connects <see cref="IMediaSessionService"/> to the bridge: request channels for state and the
/// transport controls, and the <c>media.changed</c> event the host posts when playback changes.
/// </summary>
public static class MediaBridge
{
    public const string GetStateChannel = "media.getState";
    public const string PlayPauseChannel = "media.playPause";
    public const string NextChannel = "media.next";
    public const string PreviousChannel = "media.previous";
    public const string SeekChannel = "media.seek";
    public const string ToggleShuffleChannel = "media.toggleShuffle";
    public const string CycleRepeatChannel = "media.cycleRepeat";
    public const string SelectSessionChannel = "media.selectSession";
    public const string ChangedChannel = "media.changed";

    public static void Register(BridgeRouter router, IMediaSessionService media)
    {
        ArgumentNullException.ThrowIfNull(router);
        ArgumentNullException.ThrowIfNull(media);

        router.Register(GetStateChannel, _ => ToDto(media.Current));
        router.Register(PlayPauseChannel, async (_, ct) =>
        {
            await media.PlayPauseAsync(ct).ConfigureAwait(false);
            return null;
        });
        router.Register(NextChannel, async (_, ct) =>
        {
            await media.NextAsync(ct).ConfigureAwait(false);
            return null;
        });
        router.Register(PreviousChannel, async (_, ct) =>
        {
            await media.PreviousAsync(ct).ConfigureAwait(false);
            return null;
        });
        router.Register(SeekChannel, async (payload, ct) =>
        {
            await media.SeekAsync(ParseSeekPosition(payload), ct).ConfigureAwait(false);
            return null;
        });
        router.Register(ToggleShuffleChannel, async (_, ct) =>
        {
            await media.ToggleShuffleAsync(ct).ConfigureAwait(false);
            return null;
        });
        router.Register(CycleRepeatChannel, async (_, ct) =>
        {
            await media.CycleRepeatAsync(ct).ConfigureAwait(false);
            return null;
        });
        router.Register(SelectSessionChannel, async (payload, ct) =>
        {
            await media.SelectSessionAsync(ParseSessionId(payload), ct).ConfigureAwait(false);
            return null;
        });
    }

    /// <summary>Reads <c>{ positionSeconds }</c>; rejects anything that is not a finite, non-negative number.</summary>
    internal static TimeSpan ParseSeekPosition(JsonElement? payload)
    {
        if (payload is not { ValueKind: JsonValueKind.Object } json
            || !json.TryGetProperty("positionSeconds", out var value)
            || value.ValueKind != JsonValueKind.Number
            || !value.TryGetDouble(out var seconds)
            || !double.IsFinite(seconds)
            || seconds < 0)
        {
            throw new ArgumentException("media.seek requires { positionSeconds: a number of seconds, 0 or more }.");
        }

        // Far beyond any track; keeps TimeSpan.FromSeconds from overflowing on absurd input.
        return TimeSpan.FromSeconds(Math.Min(seconds, 7 * 24 * 3600));
    }

    /// <summary>Reads <c>{ sessionId }</c>; a missing or null id means "follow Windows again".</summary>
    internal static string? ParseSessionId(JsonElement? payload)
    {
        if (payload is not { ValueKind: JsonValueKind.Object } json
            || !json.TryGetProperty("sessionId", out var value)
            || value.ValueKind == JsonValueKind.Null)
        {
            return null;
        }

        return value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : throw new ArgumentException("media.selectSession requires { sessionId: string | null }.");
    }

    /// <summary>Null means "nothing playing"; it is sent as an event or response without a payload.</summary>
    public static MediaStateDto? ToDto(MediaState? state) => state is null
        ? null
        : new MediaStateDto(
            state.Title,
            state.Artist,
            state.SourceApp,
            state.IsPlaying,
            Math.Max(0, state.Position.TotalSeconds),
            Math.Max(0, state.Duration.TotalSeconds),
            state.ArtworkDataUrl,
            state.CanGoNext,
            state.CanGoPrevious,
            state.CanSeek,
            state.Shuffle,
            state.Repeat switch
            {
                RepeatMode.None => "none",
                RepeatMode.Track => "track",
                RepeatMode.List => "list",
                _ => null,
            },
            state.SessionId,
            [.. (state.Sessions ?? []).Select(s => new MediaSessionDto(s.Id, s.AppName, s.IsPlaying, s.Title))]);

    public static string CreateChangedEvent(MediaState? state) => BridgeRouter.CreateEvent(ChangedChannel, ToDto(state));
}
