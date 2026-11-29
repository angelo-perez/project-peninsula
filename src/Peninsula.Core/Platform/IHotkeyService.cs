using Peninsula.Core.Input;

namespace Peninsula.Core.Platform;

/// <summary>Registers one system-wide shortcut.</summary>
public interface IHotkeyService : IDisposable
{
    /// <summary>Raised when the shortcut is pressed. May be raised on a background thread.</summary>
    event EventHandler? Pressed;

    /// <summary>Registers (or re-registers) the shortcut. Returns false when another app already owns it.</summary>
    bool TryRegister(HotkeyBinding binding);
}
