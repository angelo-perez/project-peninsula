namespace Peninsula.Core.Appearance;

/// <summary>
/// Holds how the island looks. The page picks it and draws it itself; the host listens to <see cref="Changed"/> to move its
/// window. May be raised on any thread.
/// </summary>
public sealed class AppearanceService
{
    private volatile IslandAppearance _current = new();

    public event EventHandler? Changed;

    public IslandAppearance Current => _current;

    public void Apply(IslandAppearance? appearance)
    {
        var next = (appearance ?? new IslandAppearance()).Normalized();
        if (next == _current)
        {
            return;
        }

        _current = next;
        Changed?.Invoke(this, EventArgs.Empty);
    }
}
