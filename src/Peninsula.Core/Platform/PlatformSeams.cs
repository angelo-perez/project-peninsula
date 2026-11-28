namespace Peninsula.Core.Platform;

// These interfaces are the porting seam: Core and the UI talk to them, and each OS supplies an
// implementation (Peninsula.Platform.Windows today, a macOS project later). They are declared now
// so widgets can be built against them; the Windows implementations are tracked in docs/ROADMAP.md.

/// <summary>A snapshot of what the system is currently playing.</summary>
public sealed record MediaState(string? Title, string? Artist, string? SourceApp, bool IsPlaying, TimeSpan Position, TimeSpan Duration);

public interface IMediaSessionService : IDisposable
{
    MediaState? Current { get; }

    event EventHandler<MediaState?>? Changed;

    Task PlayPauseAsync(CancellationToken cancellationToken = default);

    Task NextAsync(CancellationToken cancellationToken = default);

    Task PreviousAsync(CancellationToken cancellationToken = default);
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
