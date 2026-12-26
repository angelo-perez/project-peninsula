using Peninsula.Core.Platform;

namespace Peninsula.Core.Clipboard;

/// <summary>
/// A clipboard source that never sees anything. Used when the platform has no implementation (or in tests), so the
/// rest of the app never has to null-check.
/// </summary>
public sealed class NullClipboardSource : IClipboardSource
{
    public bool IsSupported => false;

#pragma warning disable CS0067 // Never raised: nothing is ever copied.
    public event EventHandler<string>? TextCopied;
#pragma warning restore CS0067

    public void StartWatching()
    {
    }

    public void StopWatching()
    {
    }

    public void SetText(string text)
    {
    }

    public void SendPaste()
    {
    }

    public void Dispose()
    {
    }
}
