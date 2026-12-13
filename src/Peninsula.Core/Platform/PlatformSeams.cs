namespace Peninsula.Core.Platform;

// These interfaces are the porting seam: Core and the UI talk to them, and each OS supplies an
// implementation (Peninsula.Platform.Windows today, a macOS project later). They are declared now
// so widgets can be built against them; the Windows implementations are tracked in docs/ROADMAP.md.

/// <summary>A snapshot of what the system is currently playing.</summary>
/// <param name="SourceApp">Friendly name of the app playing it, for example "Spotify".</param>
/// <param name="Position">Where playback is right now (already advanced to the moment of the snapshot).</param>
/// <param name="Duration">Zero when the source does not report a length (live streams).</param>
/// <param name="ArtworkDataUrl">Cover art as a <c>data:</c> URL, or null. Never leaves the machine.</param>
/// <param name="CanSeek">The source lets us jump to a position (false for most live streams).</param>
/// <param name="Shuffle">Whether shuffle is on, or null when the source has no shuffle control.</param>
/// <param name="Repeat">The repeat mode, or null when the source has no repeat control.</param>
/// <param name="SessionId">Identifies the session shown, for <see cref="IMediaSessionService.SelectSessionAsync"/>.</param>
/// <param name="Sessions">Every player Windows knows about, so the user can switch between them.</param>
public sealed record MediaState(
    string? Title,
    string? Artist,
    string? SourceApp,
    bool IsPlaying,
    TimeSpan Position,
    TimeSpan Duration,
    string? ArtworkDataUrl = null,
    bool CanGoNext = false,
    bool CanGoPrevious = false,
    bool CanSeek = false,
    bool? Shuffle = null,
    RepeatMode? Repeat = null,
    string? SessionId = null,
    IReadOnlyList<MediaSessionInfo>? Sessions = null);

public enum RepeatMode
{
    None,
    Track,
    List,
}

/// <summary>One player that has a media session: Spotify, a browser tab, a media player.</summary>
public sealed record MediaSessionInfo(string Id, string AppName, bool IsPlaying, string? Title);

public interface IMediaSessionService : IDisposable
{
    /// <summary>The active session, or null when nothing is playing or paused.</summary>
    MediaState? Current { get; }

    event EventHandler<MediaState?>? Changed;

    Task PlayPauseAsync(CancellationToken cancellationToken = default);

    Task NextAsync(CancellationToken cancellationToken = default);

    Task PreviousAsync(CancellationToken cancellationToken = default);

    /// <summary>Jumps to <paramref name="position"/> in the current track. Ignored when the source cannot seek.</summary>
    Task SeekAsync(TimeSpan position, CancellationToken cancellationToken = default);

    /// <summary>Flips shuffle. Ignored when the source has no shuffle control.</summary>
    Task ToggleShuffleAsync(CancellationToken cancellationToken = default);

    /// <summary>Moves to the next repeat mode (none, all, one). Ignored when the source has no repeat control.</summary>
    Task CycleRepeatAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Follows the given session instead of the one Windows calls current. Null goes back to following
    /// Windows. A pinned session that closes releases itself.
    /// </summary>
    Task SelectSessionAsync(string? sessionId, CancellationToken cancellationToken = default);
}

/// <summary>One notification captured from the OS notification center.</summary>
public sealed record NotificationItem(string Id, string AppName, string? Title, string? Body, DateTimeOffset Arrived);

public interface INotificationFeed : IDisposable
{
    event EventHandler<NotificationItem>? Received;

    Task DismissAsync(string id, CancellationToken cancellationToken = default);
}

public sealed record ClipboardEntry(string Id, string Text, DateTimeOffset CapturedAt);

public interface IClipboardHistoryService : IDisposable
{
    IReadOnlyList<ClipboardEntry> Entries { get; }

    event EventHandler<ClipboardEntry>? Added;

    void Copy(string id);
}

public sealed record AudioSession(string Id, string AppName, float Volume, bool IsMuted);

public interface IAudioMixerService
{
    IReadOnlyList<AudioSession> GetSessions();

    void SetVolume(string sessionId, float volume);

    void SetMuted(string sessionId, bool muted);
}
