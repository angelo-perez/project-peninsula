using System.Diagnostics;
using System.Runtime.InteropServices;
using Peninsula.Core.Media;
using Peninsula.Core.Platform;
using Windows.Media;
using Windows.Media.Control;
using Windows.Storage.Streams;

namespace Peninsula.Platform.Windows;

/// <summary>
/// Reads what Windows is playing through the System Media Transport Controls
/// (<see cref="GlobalSystemMediaTransportControlsSessionManager"/>): Spotify, browsers, media players.
/// By default it follows the session Windows calls current (the one the user last interacted with); the
/// user can pin another player with <see cref="SelectSessionAsync"/>.
/// <para>Call <see cref="StartAsync"/> once. SMTC raises events on thread-pool threads and often several
/// at once, so they are coalesced into one refresh. Everything stays local.</para>
/// </summary>
public sealed class WindowsMediaSessionService : IMediaSessionService
{
    private const int RefreshDelayMs = 80;
    private const ulong MaxArtworkBytes = 1_500_000;

    private readonly Lock _sync = new();
    private readonly Lock _attachGate = new();
    private readonly SemaphoreSlim _refreshGate = new(1, 1);

    private GlobalSystemMediaTransportControlsSessionManager? _manager;
    private GlobalSystemMediaTransportControlsSession? _session;
    private string? _pinnedId;
    private CancellationTokenSource? _pendingRefresh;
    private MediaState? _current;
    private readonly ArtworkTracker _artwork = new();
    private string? _artworkKey;
    private int _artworkDirty;
    private long _trackChangedAt;
    private CancellationTokenSource? _artworkRetries;
    private bool _disposed;

    public MediaState? Current => Volatile.Read(ref _current);

    public event EventHandler<MediaState?>? Changed;

    /// <summary>Connects to Windows and publishes the first snapshot. Safe to await from the UI thread.</summary>
    public async Task StartAsync()
    {
        _manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
        _manager.CurrentSessionChanged += OnManagerChanged;
        _manager.SessionsChanged += OnManagerChanged;
        Reattach();
        await RefreshAsync().ConfigureAwait(false);
    }

    public Task PlayPauseAsync(CancellationToken cancellationToken = default) =>
        ControlAsync(session => session.TryTogglePlayPauseAsync().AsTask(cancellationToken));

    public Task NextAsync(CancellationToken cancellationToken = default) =>
        ControlAsync(session => session.TrySkipNextAsync().AsTask(cancellationToken));

    public Task PreviousAsync(CancellationToken cancellationToken = default) =>
        ControlAsync(session => session.TrySkipPreviousAsync().AsTask(cancellationToken));

    public Task SeekAsync(TimeSpan position, CancellationToken cancellationToken = default) =>
        ControlAsync(session =>
        {
            // The timeline's own start is the zero point (normally zero); never ask past the end.
            var timeline = session.GetTimelineProperties();
            var target = timeline.StartTime + position;
            if (timeline.EndTime > timeline.StartTime && target > timeline.EndTime)
            {
                target = timeline.EndTime;
            }

            return session.TryChangePlaybackPositionAsync(target.Ticks).AsTask(cancellationToken);
        });

    public Task ToggleShuffleAsync(CancellationToken cancellationToken = default) =>
        ControlAsync(session =>
        {
            var active = session.GetPlaybackInfo().IsShuffleActive ?? false;
            return session.TryChangeShuffleActiveAsync(!active).AsTask(cancellationToken);
        });

    public Task CycleRepeatAsync(CancellationToken cancellationToken = default) =>
        ControlAsync(session =>
        {
            // none -> all -> one -> none, the order most players use.
            var next = (session.GetPlaybackInfo().AutoRepeatMode ?? MediaPlaybackAutoRepeatMode.None) switch
            {
                MediaPlaybackAutoRepeatMode.None => MediaPlaybackAutoRepeatMode.List,
                MediaPlaybackAutoRepeatMode.List => MediaPlaybackAutoRepeatMode.Track,
                _ => MediaPlaybackAutoRepeatMode.None,
            };
            return session.TryChangeAutoRepeatModeAsync(next).AsTask(cancellationToken);
        });

    public async Task SelectSessionAsync(string? sessionId, CancellationToken cancellationToken = default)
    {
        lock (_sync)
        {
            _pinnedId = string.IsNullOrWhiteSpace(sessionId) ? null : sessionId;
        }

        Reattach();
        await RefreshAsync().ConfigureAwait(false);
    }

    public void Dispose()
    {
        lock (_sync)
        {
            _disposed = true;
            _pendingRefresh?.Cancel();
            _pendingRefresh?.Dispose();
            _pendingRefresh = null;
            _artworkRetries?.Cancel();
            _artworkRetries?.Dispose();
            _artworkRetries = null;
        }

        if (_manager is not null)
        {
            _manager.CurrentSessionChanged -= OnManagerChanged;
            _manager.SessionsChanged -= OnManagerChanged;
        }

        lock (_attachGate)
        {
            Detach();
        }

        _refreshGate.Dispose();
    }

    private async Task ControlAsync(Func<GlobalSystemMediaTransportControlsSession, Task<bool>> command)
    {
        GlobalSystemMediaTransportControlsSession? session;
        lock (_sync)
        {
            session = _session;
        }

        if (session is null)
        {
            return;
        }

        try
        {
            await command(session).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is InvalidOperationException or COMException)
        {
            // The app closed between the click and the command; the next refresh drops the session.
            System.Diagnostics.Debug.WriteLine($"Media command failed: {ex.Message}");
        }
    }

    private void OnManagerChanged(GlobalSystemMediaTransportControlsSessionManager sender, object args)
    {
        Reattach();
        ScheduleRefresh();
    }

    /// <summary>
    /// Makes sure we follow the right session: the pinned one while it is open, otherwise the one Windows
    /// calls current. A pinned player that closed releases the pin.
    /// </summary>
    private void Reattach()
    {
        var manager = _manager;
        if (manager is null)
        {
            return;
        }

        lock (_attachGate)
        {
            string? pinned;
            lock (_sync)
            {
                pinned = _pinnedId;
            }

            GlobalSystemMediaTransportControlsSession? chosen = null;
            if (pinned is not null)
            {
                chosen = manager.GetSessions().FirstOrDefault(s => s.SourceAppUserModelId == pinned);
                if (chosen is null)
                {
                    lock (_sync)
                    {
                        _pinnedId = null;
                    }
                }
            }

            chosen ??= manager.GetCurrentSession();

            GlobalSystemMediaTransportControlsSession? existing;
            lock (_sync)
            {
                existing = _session;
            }

            if (existing?.SourceAppUserModelId == chosen?.SourceAppUserModelId)
            {
                return;
            }

            Detach();
            lock (_sync)
            {
                _session = chosen;
            }

            if (chosen is not null)
            {
                chosen.MediaPropertiesChanged += OnMediaPropertiesChanged;
                chosen.PlaybackInfoChanged += OnSessionChanged;
                chosen.TimelinePropertiesChanged += OnSessionChanged;
            }
        }
    }

    private void Detach()
    {
        GlobalSystemMediaTransportControlsSession? old;
        lock (_sync)
        {
            old = _session;
            _session = null;
        }

        if (old is not null)
        {
            old.MediaPropertiesChanged -= OnMediaPropertiesChanged;
            old.PlaybackInfoChanged -= OnSessionChanged;
            old.TimelinePropertiesChanged -= OnSessionChanged;
        }
    }

    private void OnSessionChanged(GlobalSystemMediaTransportControlsSession sender, object args) => ScheduleRefresh();

    /// <summary>
    /// The title, artist or cover changed. The cover often arrives after the title (or replaces a placeholder), so
    /// this is the one kind of event that makes the next refresh read the thumbnail again. Playback and timeline
    /// events, which come several times a second, do not.
    /// </summary>
    private void OnMediaPropertiesChanged(GlobalSystemMediaTransportControlsSession sender, object args)
    {
        Volatile.Write(ref _artworkDirty, 1);
        ScheduleRefresh();
    }

    /// <summary>
    /// After a track change, look at the cover again a few times: players usually publish the real image within
    /// a couple of seconds, sometimes without raising another event. A newer track cancels these.
    /// </summary>
    private void StartArtworkRetries()
    {
        CancellationToken token;
        lock (_sync)
        {
            if (_disposed)
            {
                return;
            }

            _artworkRetries?.Cancel();
            _artworkRetries?.Dispose();
            _artworkRetries = new CancellationTokenSource();
            token = _artworkRetries.Token;
        }

        _ = Task.Run(async () =>
        {
            try
            {
                var waited = TimeSpan.Zero;
                foreach (var delay in ArtworkTracker.RetryDelays)
                {
                    await Task.Delay(delay - waited, token).ConfigureAwait(false);
                    waited = delay;
                    Volatile.Write(ref _artworkDirty, 1);
                    ScheduleRefresh();
                }
            }
            catch (OperationCanceledException)
            {
                // The track changed again, or we are shutting down.
            }
            catch (ObjectDisposedException)
            {
                // Disposed while waiting.
            }
        });
    }

    /// <summary>Several events usually arrive together (track change, status, timeline): refresh once.</summary>
    private void ScheduleRefresh()
    {
        CancellationToken token;
        lock (_sync)
        {
            if (_disposed)
            {
                return;
            }

            _pendingRefresh?.Cancel();
            _pendingRefresh?.Dispose();
            _pendingRefresh = new CancellationTokenSource();
            token = _pendingRefresh.Token;
        }

        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(RefreshDelayMs, token).ConfigureAwait(false);
                await RefreshAsync().ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                // A newer refresh superseded this one.
            }
        });
    }

    private async Task RefreshAsync()
    {
        MediaState? next;
        await _refreshGate.WaitAsync().ConfigureAwait(false);
        try
        {
            next = await ReadStateAsync().ConfigureAwait(false);
            Volatile.Write(ref _current, next);
        }
        finally
        {
            _refreshGate.Release();
        }

        Changed?.Invoke(this, next);
    }

    private async Task<MediaState?> ReadStateAsync()
    {
        GlobalSystemMediaTransportControlsSession? session;
        lock (_sync)
        {
            session = _session;
        }

        if (session is null)
        {
            return null;
        }

        try
        {
            var properties = await session.TryGetMediaPropertiesAsync();
            var playback = session.GetPlaybackInfo();
            var timeline = session.GetTimelineProperties();

            if (string.IsNullOrWhiteSpace(properties.Title) && string.IsNullOrWhiteSpace(properties.Artist))
            {
                return null;
            }

            var isPlaying = playback.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
            var duration = timeline.EndTime - timeline.StartTime;
            if (duration < TimeSpan.Zero)
            {
                duration = TimeSpan.Zero;
            }

            // The timeline is a snapshot taken at LastUpdatedTime: advance it to now while playing.
            var position = timeline.Position - timeline.StartTime;
            if (isPlaying)
            {
                position += (DateTimeOffset.Now - timeline.LastUpdatedTime) * (playback.PlaybackRate ?? 1.0);
            }

            position = TimeSpan.FromTicks(Math.Clamp(position.Ticks, 0, duration > TimeSpan.Zero ? duration.Ticks : long.MaxValue));

            var id = session.SourceAppUserModelId;
            var app = SourceAppName.Friendly(id);
            var key = $"{app}|{properties.Artist}|{properties.Title}";
            // Read the cover when the track changes, and again whenever the player says its properties changed or a
            // retry is due: the real cover often arrives after the title (see ArtworkTracker).
            var newTrack = key != _artworkKey;
            if (newTrack || Interlocked.Exchange(ref _artworkDirty, 0) == 1)
            {
                var image = await ReadArtworkAsync(properties.Thumbnail).ConfigureAwait(false);
                var changed = _artwork.Apply(key, image);
                if (newTrack)
                {
                    _artworkKey = key;
                    _trackChangedAt = Stopwatch.GetTimestamp();
                    StartArtworkRetries();
                }

                LogArtwork(app, key, image, changed, newTrack);
            }

            var controls = playback.Controls;
            return new MediaState(
                NullIfEmpty(properties.Title),
                NullIfEmpty(properties.Artist),
                app,
                isPlaying,
                position,
                duration,
                _artwork.Url,
                controls.IsNextEnabled,
                controls.IsPreviousEnabled,
                CanSeek: controls.IsPlaybackPositionEnabled && duration > TimeSpan.Zero,
                Shuffle: controls.IsShuffleEnabled ? playback.IsShuffleActive ?? false : null,
                Repeat: controls.IsRepeatEnabled ? ToRepeatMode(playback.AutoRepeatMode) : null,
                SessionId: id,
                Sessions: await ReadSessionsAsync().ConfigureAwait(false));
        }
        catch (Exception ex) when (ex is InvalidOperationException or COMException)
        {
            // The session ended mid-read. A CurrentSessionChanged event follows; show nothing until then.
            System.Diagnostics.Debug.WriteLine($"Media refresh failed: {ex.Message}");
            return null;
        }
    }

    /// <summary>Every player with a media session, once per app, for the switcher.</summary>
    private async Task<List<MediaSessionInfo>> ReadSessionsAsync()
    {
        var sessions = new List<MediaSessionInfo>();
        var manager = _manager;
        if (manager is null)
        {
            return sessions;
        }

        foreach (var session in manager.GetSessions())
        {
            try
            {
                var id = session.SourceAppUserModelId;
                if (sessions.Exists(existing => existing.Id == id))
                {
                    continue;
                }

                var properties = await session.TryGetMediaPropertiesAsync();
                var playing = session.GetPlaybackInfo().PlaybackStatus
                    == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
                sessions.Add(new MediaSessionInfo(id, SourceAppName.Friendly(id) ?? id, playing, NullIfEmpty(properties.Title)));
            }
            catch (Exception ex) when (ex is InvalidOperationException or COMException)
            {
                // That player closed while we were reading; leave it out.
                System.Diagnostics.Debug.WriteLine($"Skipping a closed media session: {ex.Message}");
            }
        }

        return sessions;
    }

    private static RepeatMode ToRepeatMode(MediaPlaybackAutoRepeatMode? mode) => mode switch
    {
        MediaPlaybackAutoRepeatMode.Track => RepeatMode.Track,
        MediaPlaybackAutoRepeatMode.List => RepeatMode.List,
        _ => RepeatMode.None,
    };

    private static readonly bool LogToFile = Environment.GetEnvironmentVariable("PENINSULA_DEBUG_MEDIA") == "1";

    /// <summary>
    /// One line per cover read: which player and track, what came back and how long after the track changed.
    /// Never the image. Goes to the debugger output, and, only when PENINSULA_DEBUG_MEDIA=1 is set, to
    /// %TEMP%\peninsula-media.log (local only), to see how a player publishes its covers.
    /// </summary>
    private void LogArtwork(string? app, string key, ArtworkImage? image, bool changed, bool newTrack)
    {
        var sinceChange = Stopwatch.GetElapsedTime(_trackChangedAt).TotalMilliseconds;
        var what = image is null ? "none" : $"{image.Bytes.Length} bytes {image.ContentType ?? "?"} #{image.Fingerprint()[..8]}";
        var line = $"{DateTime.Now:HH:mm:ss.fff} {app} | {key} | {(newTrack ? "new track" : $"+{sinceChange:0} ms")} | {what} | {(changed ? "SHOWN" : "same")}";
        Debug.WriteLine($"Cover: {line}");
        if (!LogToFile)
        {
            return;
        }

        try
        {
            File.AppendAllText(Path.Combine(Path.GetTempPath(), "peninsula-media.log"), line + Environment.NewLine);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Debug.WriteLine($"Could not write the media log: {ex.Message}");
        }
    }

    private static async Task<ArtworkImage?> ReadArtworkAsync(IRandomAccessStreamReference? thumbnail)
    {
        if (thumbnail is null)
        {
            return null;
        }

        try
        {
            using var stream = await thumbnail.OpenReadAsync();
            if (stream.Size is 0 or > MaxArtworkBytes)
            {
                return null;
            }

            using var reader = new DataReader(stream);
            await reader.LoadAsync((uint)stream.Size);
            var bytes = new byte[stream.Size];
            reader.ReadBytes(bytes);

            return new ArtworkImage(bytes, stream.ContentType);
        }
        catch (Exception ex) when (ex is InvalidOperationException or COMException
                                       or IOException or UnauthorizedAccessException)
        {
            return null; // No artwork is fine: the widget shows a placeholder.
        }
    }

    private static string? NullIfEmpty(string? value) => string.IsNullOrWhiteSpace(value) ? null : value;
}
