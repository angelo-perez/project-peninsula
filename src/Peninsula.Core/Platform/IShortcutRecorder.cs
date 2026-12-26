using Peninsula.Core.Input;

namespace Peninsula.Core.Platform;

/// <summary>
/// Listens for one key combination so the user can pick a shortcut by pressing it. It only listens while a recording
/// runs (a few seconds, started by a click) and keeps nothing but the final combination.
/// </summary>
public interface IShortcutRecorder
{
    /// <summary>False when the platform cannot record (the page then asks for the text to be typed into settings.json).</summary>
    bool IsSupported { get; }

    /// <summary>
    /// Waits for the user to press a combination. Returns it, or null when the recording was cancelled (<see cref="Cancel"/>,
    /// Escape, <paramref name="cancellationToken"/>) or timed out. The keys pressed are not passed on to other apps.
    /// </summary>
    Task<HotkeyBinding?> RecordAsync(CancellationToken cancellationToken = default);

    /// <summary>Ends a running recording, which then returns null.</summary>
    void Cancel();
}
