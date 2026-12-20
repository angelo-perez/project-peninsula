using Peninsula.Core.Input;

namespace Peninsula.Core.Platform;

/// <summary>Registers system-wide shortcuts, each under an id the caller chooses.</summary>
public interface IHotkeyService : IDisposable
{
    /// <summary>Raised with the id of the shortcut that was pressed. May be raised on a background thread.</summary>
    event EventHandler<int>? Pressed;

    /// <summary>
    /// Registers the shortcut under <paramref name="id"/>, replacing what that id had before. Returns false when another app
    /// already owns the combination; the id then keeps its previous shortcut, so a failed change never loses a working one.
    /// </summary>
    bool TryRegister(int id, HotkeyBinding binding);

    /// <summary>Releases the shortcut registered under <paramref name="id"/>, if any.</summary>
    void Unregister(int id);
}
