namespace Peninsula.Core.Platform;

/// <summary>
/// Raw access to the system clipboard, text only. It does not keep history; <c>ClipboardService</c> does.
/// Nothing is read while <see cref="StartWatching"/> has not been called, so a switched-off widget costs nothing.
/// </summary>
public interface IClipboardSource : IDisposable
{
    /// <summary>False when this platform cannot watch the clipboard (the widget then says so).</summary>
    bool IsSupported { get; }

    /// <summary>
    /// Text the user copied, after the platform filtered out what must not be recorded (content a password manager
    /// marked as sensitive, and anything this source wrote itself). Raised on a background thread.
    /// </summary>
    event EventHandler<string>? TextCopied;

    /// <summary>Starts watching the clipboard. Calling it again does nothing.</summary>
    void StartWatching();

    /// <summary>Stops watching and lets go of every system resource. Calling it again does nothing.</summary>
    void StopWatching();

    /// <summary>Puts <paramref name="text"/> on the clipboard without it coming back through <see cref="TextCopied"/>.</summary>
    void SetText(string text);

    /// <summary>Sends the system paste shortcut to the app that has the keyboard focus.</summary>
    void SendPaste();
}
