using Peninsula.Core.Platform;

namespace Peninsula.Core.Media;

/// <summary>
/// A media service that never has anything playing. Used when the platform has no implementation
/// (or in tests), so the rest of the app never has to null-check.
/// </summary>
public sealed class NullMediaSessionService : IMediaSessionService
{
    public MediaState? Current => null;

#pragma warning disable CS0067 // Never raised: nothing ever changes.
    public event EventHandler<MediaState?>? Changed;
#pragma warning restore CS0067

    public Task PlayPauseAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task NextAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task PreviousAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task SeekAsync(TimeSpan position, CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task ToggleShuffleAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task CycleRepeatAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task SelectSessionAsync(string? sessionId, CancellationToken cancellationToken = default) => Task.CompletedTask;

    public void Dispose()
    {
    }
}
