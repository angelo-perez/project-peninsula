namespace Peninsula.Core.Clipboard;

/// <summary>One remembered piece of copied text.</summary>
public sealed record ClipboardItem(string Id, string Text, bool Pinned, DateTimeOffset CapturedAt);

/// <summary>
/// The recent clipboard text, newest first. Pinned items are listed first and do not count toward the size cap.
/// Copying text that is already in the list moves it to the top instead of adding a second copy. It lives in
/// memory only: nothing here is ever written to disk. Thread-safe.
/// </summary>
public sealed class ClipboardHistory
{
    /// <summary>How many unpinned items are kept; older ones are dropped.</summary>
    public const int MaxUnpinned = 25;

    /// <summary>How many items can be pinned at once.</summary>
    public const int MaxPinned = 10;

    /// <summary>Longer text is not recorded (it is probably a file's contents, not something to paste again).</summary>
    public const int MaxLength = 20_000;

    private readonly Lock _gate = new();
    private readonly TimeProvider _time;
    private readonly List<ClipboardItem> _recent = []; // newest first, pinned or not
    private long _lastId;

    public ClipboardHistory(TimeProvider? timeProvider = null) => _time = timeProvider ?? TimeProvider.System;

    /// <summary>Raised after the list changed. Runs on the thread that made the change, outside the lock.</summary>
    public event EventHandler? Changed;

    /// <summary>The items to show: pinned first, then the rest, each group newest first.</summary>
    public IReadOnlyList<ClipboardItem> Items
    {
        get
        {
            lock (_gate)
            {
                return [.. _recent.Where(item => item.Pinned), .. _recent.Where(item => !item.Pinned)];
            }
        }
    }

    /// <summary>Records <paramref name="text"/>. Returns false for empty, whitespace-only and over-long text.</summary>
    public bool Add(string? text)
    {
        if (string.IsNullOrWhiteSpace(text) || text.Length > MaxLength)
        {
            return false;
        }

        lock (_gate)
        {
            var existing = _recent.FindIndex(item => string.Equals(item.Text, text, StringComparison.Ordinal));
            var pinned = false;
            var id = string.Empty;
            if (existing >= 0)
            {
                pinned = _recent[existing].Pinned;
                id = _recent[existing].Id;
                _recent.RemoveAt(existing);
            }
            else
            {
                id = (++_lastId).ToString(System.Globalization.CultureInfo.InvariantCulture);
            }

            _recent.Insert(0, new ClipboardItem(id, text, pinned, _time.GetUtcNow()));
            TrimUnpinned();
        }

        RaiseChanged();
        return true;
    }

    public bool TryGetText(string id, out string text)
    {
        lock (_gate)
        {
            var item = _recent.Find(candidate => candidate.Id == id);
            text = item?.Text ?? string.Empty;
            return item is not null;
        }
    }

    /// <summary>Marks an item as just used: it moves to the top of its group. False when the id is unknown.</summary>
    public bool Touch(string id)
    {
        lock (_gate)
        {
            var index = _recent.FindIndex(item => item.Id == id);
            if (index < 0)
            {
                return false;
            }

            var item = _recent[index] with { CapturedAt = _time.GetUtcNow() };
            _recent.RemoveAt(index);
            _recent.Insert(0, item);
        }

        RaiseChanged();
        return true;
    }

    /// <summary>Pins or unpins. False when the id is unknown or <see cref="MaxPinned"/> items are already pinned.</summary>
    public bool SetPinned(string id, bool pinned)
    {
        lock (_gate)
        {
            var index = _recent.FindIndex(item => item.Id == id);
            if (index < 0)
            {
                return false;
            }

            var item = _recent[index];
            if (item.Pinned != pinned)
            {
                if (pinned && _recent.Count(candidate => candidate.Pinned) >= MaxPinned)
                {
                    return false;
                }

                _recent[index] = item with { Pinned = pinned };
                TrimUnpinned();
            }
        }

        RaiseChanged();
        return true;
    }

    public bool Remove(string id)
    {
        lock (_gate)
        {
            if (_recent.RemoveAll(item => item.Id == id) == 0)
            {
                return false;
            }
        }

        RaiseChanged();
        return true;
    }

    /// <summary>Removes everything that is not pinned.</summary>
    public void Clear()
    {
        lock (_gate)
        {
            _recent.RemoveAll(item => !item.Pinned);
        }

        RaiseChanged();
    }

    /// <summary>Forgets everything, pins included (the widget was turned off).</summary>
    public void Reset()
    {
        lock (_gate)
        {
            _recent.Clear();
        }

        RaiseChanged();
    }

    private void TrimUnpinned()
    {
        var kept = 0;
        for (var i = 0; i < _recent.Count; i++)
        {
            if (_recent[i].Pinned)
            {
                continue;
            }

            if (++kept > MaxUnpinned)
            {
                _recent.RemoveAt(i--);
            }
        }
    }

    private void RaiseChanged() => Changed?.Invoke(this, EventArgs.Empty);
}
