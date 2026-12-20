using Peninsula.Core.Platform;

namespace Peninsula.Core.Input;

/// <summary>A recorder for platforms without one: recording is never offered.</summary>
public sealed class NullShortcutRecorder : IShortcutRecorder
{
    public bool IsSupported => false;

    public Task<HotkeyBinding?> RecordAsync(CancellationToken cancellationToken = default) => Task.FromResult<HotkeyBinding?>(null);

    public void Cancel()
    {
    }
}
