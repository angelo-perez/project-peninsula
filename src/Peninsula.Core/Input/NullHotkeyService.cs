using Peninsula.Core.Platform;

namespace Peninsula.Core.Input;

/// <summary>A hotkey service for platforms without one (and tests): registrations succeed and nothing is ever pressed.</summary>
public sealed class NullHotkeyService : IHotkeyService
{
#pragma warning disable CS0067 // Never raised: no key is ever pressed.
    public event EventHandler<int>? Pressed;
#pragma warning restore CS0067

    public bool TryRegister(int id, HotkeyBinding binding) => true;

    public void Unregister(int id)
    {
    }

    public void Dispose()
    {
    }
}
