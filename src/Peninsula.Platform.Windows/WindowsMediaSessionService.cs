using Peninsula.Core.Media;
using Peninsula.Core.Platform;
using Windows.Media.Control;
using Windows.Storage.Streams;

namespace Peninsula.Platform.Windows;

/// <summary>
/// Reads what Windows is playing through the System Media Transport Controls
/// (<see cref="GlobalSystemMediaTransportControlsSessionManager"/>): Spotify, browsers, media players.
/// Windows picks the "current" session (the one the user last interacted with); this follows it.
/// <para>Call <see cref="StartAsync"/> once. SMTC raises events on thread-pool threads and often several
/// at once, so they are coalesced into one refresh. Everything stays local.</para>
/// </summary>
public sealed class WindowsMediaSessionService : IMediaSessionService
{
    private const int RefreshDelayMs = 80;
    private const ulong MaxArtworkBytes = 1_500_000;

    private readonly Lock _sync = new();
    private readonly SemaphoreSlim _refreshGate = new(1, 1);

    private GlobalSystemMediaTransportControlsSessionManager? _manager;
    private GlobalSystemMediaTransportControlsSession? _session;
    private CancellationTokenSource? _pendingRefresh;
    private MediaState? _current;
    private string? _artworkKey;
    private string? _artworkUrl;
    private bool _disposed;

    public MediaState? Current => Volatile.Read(ref _current);

    public event EventHandler<MediaState?>? Changed;

    /// <summary>Connects to Windows and publishes the first snapshot. Safe to await from the UI thread.</summary>
    public async Task StartAsync()
    {
        _manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
        _manager.CurrentSessionChanged += OnCurrentSessionChanged;
        Attach(_manager.GetCurrentSession());
        await RefreshAsync().ConfigureAwait(false);
    }

    public Task PlayPauseAsync(CancellationToken cancellationToken = default) =>
        ControlAsync(session => session.TryTogglePlayPauseAsync().AsTask(cancellationToken));

    public Task NextAsync(CancellationToken cancellationToken = default) =>
        ControlAsync(session => session.TrySkipNextAsync().AsTask(cancellationToken));

    public Task PreviousAsync(CancellationToken cancellationToken = default) =>
        ControlAsync(session => session.TrySkipPreviousAsync().AsTask(cancellationToken));

    public void Dispose()
    {
        lock (_sync)
        {
            _disposed = true;
            _pendingRefresh?.Cancel();
            _pendingRefresh?.Dispose();
            _pendingRefresh = null;
        }

        if (_manager is not null)
        {
            _manager.CurrentSessionChanged -= OnCurrentSessionChanged;
        }

        Detach();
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
        catch (Exception ex) when (ex is InvalidOperationException or System.Runtime.InteropServices.COMException)
        {
            // The app closed between the click and the command; the next refresh drops the session.
            System.Diagnostics.Debug.WriteLine($"Media command failed: {ex.Message}");
        }
    }

    private void OnCurrentSessionChanged(GlobalSystemMediaTransportControlsSessionManager sender, object args)
    {
        Attach(sender.GetCurrentSession());
        ScheduleRefresh();
    }

    private void Attach(GlobalSystemMediaTransportControlsSession? session)
    {
        Detach();
        lock (_sync)
        {
            _session = session;
        }

        if (session is not null)
        {
            session.MediaPropertiesChanged += OnSessionChanged;
            session.PlaybackInfoChanged += OnSessionChanged;
            session.TimelinePropertiesChanged += OnSessionChanged;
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
            old.MediaPropertiesChanged -= OnSessionChanged;
            old.PlaybackInfoChanged -= OnSessionChanged;
            old.TimelinePropertiesChanged -= OnSessionChanged;
        }
    }

    private void OnSessionChanged(GlobalSystemMediaTransportControlsSession sender, object args) => ScheduleRefresh();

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

            var app = SourceAppName.Friendly(session.SourceAppUserModelId);
            var key = $"{app}|{properties.Artist}|{properties.Title}";
            if (key != _artworkKey)
            {
                _artworkUrl = await ReadArtworkAsync(properties.Thumbnail).ConfigureAwait(false);
                _artworkKey = key;
            }

            return new MediaState(
                NullIfEmpty(properties.Title),
                NullIfEmpty(properties.Artist),
                app,
                isPlaying,
                position,
                duration,
                _artworkUrl,
                playback.Controls.IsNextEnabled,
                playback.Controls.IsPreviousEnabled);
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.Runtime.InteropServices.COMException)
        {
            // The session ended mid-read. A CurrentSessionChanged event follows; show nothing until then.
            System.Diagnostics.Debug.WriteLine($"Media refresh failed: {ex.Message}");
            return null;
        }
    }

    private static async Task<string?> ReadArtworkAsync(IRandomAccessStreamReference? thumbnail)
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

            var type = string.IsNullOrEmpty(stream.ContentType) ? "image/png" : stream.ContentType;
            return $"data:{type};base64,{Convert.ToBase64String(bytes)}";
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.Runtime.InteropServices.COMException
                                       or IOException or UnauthorizedAccessException)
        {
            return null; // No artwork is fine: the widget shows a placeholder.
        }
    }

    private static string? NullIfEmpty(string? value) => string.IsNullOrWhiteSpace(value) ? null : value;
}
