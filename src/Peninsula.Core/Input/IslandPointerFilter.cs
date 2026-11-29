namespace Peninsula.Core.Input;

public enum PointerButton
{
    Left,
    Right,
    Middle,
    Other,
}

/// <summary>A rectangle in screen pixels, right and bottom exclusive.</summary>
public readonly record struct ScreenRect(int Left, int Top, int Right, int Bottom)
{
    public bool IsEmpty => Right <= Left || Bottom <= Top;

    public bool Contains(int x, int y) => x >= Left && x < Right && y >= Top && y < Bottom;
}

/// <summary>
/// Decides what the island does with global mouse clicks. The island window is click-through, so the
/// host feeds every button press here:
/// <list type="bullet">
/// <item>A middle click on the island is swallowed (the app behind never sees it) and raises
/// <see cref="ToggleRequested"/>. Its matching button-up is swallowed too.</item>
/// <item>While the island is interactive (expanded), a press anywhere else raises
/// <see cref="DismissRequested"/> and still reaches the app it was aimed at.</item>
/// <item>Everything else passes through untouched.</item>
/// </list>
/// Platform-neutral on purpose: the Windows low-level hook and a future macOS event tap both use it.
/// </summary>
public sealed class IslandPointerFilter
{
    private bool _swallowingMiddle;

    /// <summary>True while the island window accepts real clicks (expanded).</summary>
    public bool IsInteractive { get; set; }

    public event EventHandler? ToggleRequested;

    public event EventHandler? DismissRequested;

    /// <summary>Returns true when the press must be swallowed.</summary>
    public bool OnButtonDown(PointerButton button, int x, int y, ScreenRect island)
    {
        var inside = !island.IsEmpty && island.Contains(x, y);

        if (button == PointerButton.Middle && inside)
        {
            _swallowingMiddle = true;
            ToggleRequested?.Invoke(this, EventArgs.Empty);
            return true;
        }

        if (IsInteractive && !inside)
        {
            DismissRequested?.Invoke(this, EventArgs.Empty);
        }

        return false;
    }

    /// <summary>Returns true when the release belongs to a swallowed press and must be swallowed too.</summary>
    public bool OnButtonUp(PointerButton button)
    {
        if (button == PointerButton.Middle && _swallowingMiddle)
        {
            _swallowingMiddle = false;
            return true;
        }

        return false;
    }
}
