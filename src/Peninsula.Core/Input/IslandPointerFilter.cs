namespace Peninsula.Core.Input;

public enum PointerButton
{
    Left,
    Right,
    Middle,
    Other,
}

/// <summary>A position in screen pixels.</summary>
public readonly record struct ScreenPoint(int X, int Y);

/// <summary>A rectangle in screen pixels, right and bottom exclusive.</summary>
public readonly record struct ScreenRect(int Left, int Top, int Right, int Bottom)
{
    public bool IsEmpty => Right <= Left || Bottom <= Top;

    public bool Contains(int x, int y) => x >= Left && x < Right && y >= Top && y < Bottom;
}

/// <summary>
/// Decides what the island does with global mouse input. The island window is click-through, so the
/// host feeds every button press here:
/// <list type="bullet">
/// <item>A middle press on the island is swallowed (the app behind never sees it), and so is its release. If the pointer
/// stayed put the release raises <see cref="ToggleRequested"/>; if it moved, it was a drag: <see cref="DragStarted"/>,
/// <see cref="DragMoved"/> and <see cref="DragEnded"/>.</item>
/// <item>While the island is interactive (expanded), a press anywhere else raises
/// <see cref="DismissRequested"/> and still reaches the app it was aimed at.</item>
/// <item>Everything else passes through untouched.</item>
/// </list>
/// Platform-neutral on purpose: the Windows low-level hook and a future macOS event tap both use it.
/// </summary>
public sealed class IslandPointerFilter
{
    private enum Press
    {
        None,
        Held,     // pressed on the island and not moved yet: a click so far
        Dragging,
        Finished, // a drag was ended by a new press; only that press's release is left to swallow
    }

    private Press _press;
    private ScreenPoint _pressedAt;

    /// <summary>True while the island window accepts real clicks (expanded).</summary>
    public bool IsInteractive { get; set; }

    /// <summary>How far the pointer may wander (in each direction) and still count as a click.</summary>
    public int DragWidth { get; set; } = 4;

    /// <summary>The vertical counterpart of <see cref="DragWidth"/>.</summary>
    public int DragHeight { get; set; } = 4;

    /// <summary>True while a press on the island is held, which is the only time pointer moves matter.</summary>
    public bool IsTracking => _press is Press.Held or Press.Dragging;

    public event EventHandler? ToggleRequested;

    public event EventHandler? DismissRequested;

    /// <summary>A held press moved far enough; the value is where the press happened.</summary>
    public event EventHandler<ScreenPoint>? DragStarted;

    public event EventHandler<ScreenPoint>? DragMoved;

    public event EventHandler<ScreenPoint>? DragEnded;

    /// <summary>Returns true when the press must be swallowed.</summary>
    public bool OnButtonDown(PointerButton button, int x, int y, ScreenRect island)
    {
        var inside = !island.IsEmpty && island.Contains(x, y);

        if (button == PointerButton.Middle)
        {
            // Still dragging on a new press means the release never arrived: this press drops the island and does no more.
            if (_press == Press.Dragging)
            {
                _press = Press.Finished;
                DragEnded?.Invoke(this, new ScreenPoint(x, y));
                return true;
            }

            _press = inside ? Press.Held : Press.None;
            if (inside)
            {
                _pressedAt = new ScreenPoint(x, y);
                return true;
            }
        }

        if (IsInteractive && !inside)
        {
            DismissRequested?.Invoke(this, EventArgs.Empty);
        }

        return false;
    }

    /// <summary>The pointer moved. Moves are never swallowed.</summary>
    public void OnMove(int x, int y)
    {
        if (!IsTracking)
        {
            return;
        }

        if (_press == Press.Held)
        {
            if (Math.Abs(x - _pressedAt.X) <= DragWidth && Math.Abs(y - _pressedAt.Y) <= DragHeight)
            {
                return;
            }

            _press = Press.Dragging;
            DragStarted?.Invoke(this, _pressedAt);
        }

        DragMoved?.Invoke(this, new ScreenPoint(x, y));
    }

    /// <summary>Returns true when the release belongs to a swallowed press and must be swallowed too.</summary>
    public bool OnButtonUp(PointerButton button, int x, int y)
    {
        if (button != PointerButton.Middle || _press == Press.None)
        {
            return false;
        }

        var press = _press;
        _press = Press.None;
        if (press == Press.Held)
        {
            ToggleRequested?.Invoke(this, EventArgs.Empty);
        }
        else if (press == Press.Dragging)
        {
            DragEnded?.Invoke(this, new ScreenPoint(x, y));
        }

        return true;
    }
}
