using Peninsula.Core.Platform;

namespace Peninsula.Core.Clipboard;

/// <summary>What the UI needs to draw the Clipboard page.</summary>
public sealed record ClipboardState(bool Supported, bool Capturing, IReadOnlyList<ClipboardItem> Items);

/// <summary>
/// Ties the platform's clipboard to <see cref="ClipboardHistory"/>. It records only while capturing is on, which
/// follows whether the Clipboard widget is enabled; turning it off stops watching and forgets everything.
/// </summary>
public sealed class ClipboardService : IDisposable
{
    /// <summary>How long to wait between writing the clipboard and pressing paste, so the target app sees the new text.</summary>
    public static readonly TimeSpan DefaultPasteDelay = TimeSpan.FromMilliseconds(60);

    private readonly IClipboardSource _source;
    private readonly TimeProvider _time;
    private readonly TimeSpan _pasteDelay;
    private readonly Lock _gate = new();
    private bool _capturing;

    public ClipboardService(IClipboardSource source, TimeProvider? timeProvider = null, TimeSpan? pasteDelay = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        _source = source;
        _time = timeProvider ?? TimeProvider.System;
        _pasteDelay = pasteDelay ?? DefaultPasteDelay;
        History = new ClipboardHistory(_time);
        History.Changed += OnHistoryChanged;
        _source.TextCopied += OnTextCopied;
    }

    public ClipboardHistory History { get; }

    /// <summary>Raised when the list or the capturing state changed (on whichever thread caused it).</summary>
    public event EventHandler? Changed;

    public bool Capturing
    {
        get
        {
            lock (_gate)
            {
                return _capturing;
            }
        }
    }

    public ClipboardState State => new(_source.IsSupported, Capturing, History.Items);

    /// <summary>Starts or stops recording. Stopping also empties the history, pins included.</summary>
    public void SetCapturing(bool capturing)
    {
        lock (_gate)
        {
            if (_capturing == capturing)
            {
                return;
            }

            _capturing = capturing;
            if (capturing)
            {
                if (_source.IsSupported)
                {
                    _source.StartWatching();
                }
            }
            else
            {
                _source.StopWatching();
            }
        }

        if (!capturing)
        {
            History.Reset(); // raises Changed
        }
        else
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Puts the item on the clipboard and moves it to the top. False when the id is unknown.</summary>
    public bool Copy(string id)
    {
        if (!History.TryGetText(id, out var text))
        {
            return false;
        }

        _source.SetText(text);
        History.Touch(id);
        return true;
    }

    /// <summary>Copies the item, then pastes it into the app that has the focus. False when the id is unknown.</summary>
    public async Task<bool> PasteAsync(string id, CancellationToken cancellationToken = default)
    {
        if (!Copy(id))
        {
            return false;
        }

        if (_pasteDelay > TimeSpan.Zero)
        {
            await Task.Delay(_pasteDelay, _time, cancellationToken).ConfigureAwait(false);
        }

        _source.SendPaste();
        return true;
    }

    public void Dispose()
    {
        _source.TextCopied -= OnTextCopied;
        History.Changed -= OnHistoryChanged;
        _source.StopWatching();
    }

    private void OnTextCopied(object? sender, string text)
    {
        if (Capturing)
        {
            History.Add(text);
        }
    }

    private void OnHistoryChanged(object? sender, EventArgs e) => Changed?.Invoke(this, EventArgs.Empty);
}
