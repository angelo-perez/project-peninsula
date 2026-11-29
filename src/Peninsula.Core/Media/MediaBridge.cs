using Peninsula.Core.Bridge;
using Peninsula.Core.Platform;

namespace Peninsula.Core.Media;

/// <summary>What the UI receives for "now playing". Positions are seconds, which is what the UI animates with.</summary>
public sealed record MediaStateDto(
    string? Title,
    string? Artist,
    string? SourceApp,
    bool IsPlaying,
    double PositionSeconds,
    double DurationSeconds,
    string? ArtworkDataUrl,
    bool CanGoNext,
    bool CanGoPrevious);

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
            state.CanGoPrevious);

    public static string CreateChangedEvent(MediaState? state) => BridgeRouter.CreateEvent(ChangedChannel, ToDto(state));
}
