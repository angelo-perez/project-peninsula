namespace Peninsula.Core.Input;

/// <summary>What the recorder should do with one key event.</summary>
public enum KeyDisposition
{
    /// <summary>Let the key through to the app that would normally get it.</summary>
    PassThrough,

    /// <summary>Keep the key from reaching other apps (the recording is using it).</summary>
    Swallow,

    /// <summary>Escape was pressed: stop without a result. The key is swallowed.</summary>
    Cancelled,

    /// <summary>A combination is complete (see <c>result</c>). The key is swallowed.</summary>
    Completed,
}

/// <summary>
/// The key logic of recording a shortcut, free of any hook so it can be tested: it follows the modifiers, finishes on the
/// first supported key pressed with at least one modifier, and reports Escape as a cancel. While recording every key it has
/// seen go down is swallowed (so the combination does not type into an app or open the Start menu) and so is that key's
/// release; a release of a key that went down before the recording began passes through, so no app is left with a stuck key.
/// </summary>
public sealed class ShortcutKeyTracker
{
    private const uint VkEscape = 0x1B;
    private const uint VkSpace = 0x20;

    private readonly HashSet<uint> _swallowedDown = [];
    private readonly HashSet<uint> _modifiersDown = [];

    /// <summary>How many swallowed keys have not been released yet; the recorder waits for zero before it lets go of the keyboard.</summary>
    public int HeldCount => _swallowedDown.Count;

    public KeyDisposition OnKey(uint virtualKey, bool down, out HotkeyBinding? result)
    {
        result = null;
        var modifier = ModifierOf(virtualKey);

        if (!down)
        {
            if (modifier is not null)
            {
                _modifiersDown.Remove(virtualKey);
            }

            return _swallowedDown.Remove(virtualKey) ? KeyDisposition.Swallow : KeyDisposition.PassThrough;
        }

        _swallowedDown.Add(virtualKey);

        if (modifier is not null)
        {
            _modifiersDown.Add(virtualKey);
            return KeyDisposition.Swallow;
        }

        if (virtualKey == VkEscape)
        {
            return KeyDisposition.Cancelled;
        }

        var modifiers = CurrentModifiers();
        if (modifiers != HotkeyModifiers.None && NameOf(virtualKey) is { } key)
        {
            result = new HotkeyBinding(modifiers, key);
            return KeyDisposition.Completed;
        }

        return KeyDisposition.Swallow; // a key without a modifier, or one shortcuts cannot use: keep waiting
    }

    private HotkeyModifiers CurrentModifiers()
    {
        var modifiers = HotkeyModifiers.None;
        foreach (var key in _modifiersDown)
        {
            modifiers |= ModifierOf(key) ?? HotkeyModifiers.None;
        }

        return modifiers;
    }

    private static HotkeyModifiers? ModifierOf(uint virtualKey) => virtualKey switch
    {
        0x10 or 0xA0 or 0xA1 => HotkeyModifiers.Shift,
        0x11 or 0xA2 or 0xA3 => HotkeyModifiers.Control,
        0x12 or 0xA4 or 0xA5 => HotkeyModifiers.Alt,
        0x5B or 0x5C => HotkeyModifiers.Windows,
        _ => null,
    };

    /// <summary>The <see cref="HotkeyBinding"/> key name for a virtual-key code, or null when shortcuts cannot use the key.</summary>
    internal static string? NameOf(uint virtualKey) => virtualKey switch
    {
        >= 0x41 and <= 0x5A or >= 0x30 and <= 0x39 => ((char)virtualKey).ToString(),
        VkSpace => "Space",
        >= 0x70 and <= 0x87 => "F" + (virtualKey - 0x70 + 1),
        _ => null,
    };
}
