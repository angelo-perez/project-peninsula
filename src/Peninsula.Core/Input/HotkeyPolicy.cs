namespace Peninsula.Core.Input;

/// <summary>The answer of <see cref="HotkeyPolicy.Check"/>: fine, or refused with a sentence the user can read.</summary>
public readonly record struct HotkeyVerdict(bool Allowed, string? Reason)
{
    public static HotkeyVerdict Allow { get; } = new(true, null);

    public static HotkeyVerdict Refuse(string reason) => new(false, reason);
}

/// <summary>
/// Decides whether a global shortcut may be registered. A global hotkey takes its key combination away from every other
/// app, so the rules keep Peninsula away from the combinations people and Windows rely on:
/// <list type="bullet">
/// <item>It must use the Windows key, or all of Ctrl+Alt+Shift. Plain Ctrl+x, Alt+x or Ctrl+Shift+x belong to apps
/// (Ctrl+C, Alt+F4, Ctrl+Shift+T ...), and registering them would break those everywhere.</item>
/// <item>Win plus a single key is Windows' own namespace and is always refused.</item>
/// <item>Win with Ctrl, Shift or Alt: the combinations Windows (and Game Bar, Narrator, Office) documents are refused; the rest
/// is free. The lists below follow Microsoft's "Keyboard shortcuts in Windows" and "Windows logo key keyboard shortcuts"
/// pages and are the one place to extend when Windows adds more.</item>
/// <item>Ctrl+Alt+Shift without the Windows key only with a digit or F-key, because Ctrl+Alt is AltGr on many keyboard
/// layouts and AltGr+Shift+letter types characters.</item>
/// </list>
/// Another app that already owns a combination is not known here: that only shows when Windows refuses the registration.
/// </summary>
public static class HotkeyPolicy
{
    private const HotkeyModifiers CtrlAltShift = HotkeyModifiers.Control | HotkeyModifiers.Alt | HotkeyModifiers.Shift;

    // Win+Ctrl+<key>: colour filters, new desktop, find PC, close desktop, narrator, on-screen keyboard, Quick Assist, speech.
    private static readonly HashSet<string> WinCtrlReserved = ["C", "D", "F", "F4", "N", "O", "Q", "S"];

    // Win+Shift+<key>: snip, restore minimised windows, cycle taskbar buttons backwards, notifications, Cortana/search.
    private static readonly HashSet<string> WinShiftReserved = ["S", "M", "C", "T", "V"];

    // Win+Alt+<key>: Game Bar (record, last 30 s, mic, timer, screenshot ...), HDR, the clock and calendar flyout.
    private static readonly HashSet<string> WinAltReserved = ["G", "R", "B", "D", "M", "K", "T"];

    // The Office key is Win+Ctrl+Alt+Shift+<key>: Office apps, Teams, Viva and the Microsoft 365 hub.
    private static readonly HashSet<string> OfficeKeys = ["W", "T", "Y", "O", "P", "D", "L", "X", "N", "SPACE"];

    public static HotkeyVerdict Check(HotkeyBinding binding)
    {
        var modifiers = binding.Modifiers;
        var key = binding.Key.ToUpperInvariant();
        var hasWin = modifiers.HasFlag(HotkeyModifiers.Windows);
        var others = modifiers & ~HotkeyModifiers.Windows;

        if (!hasWin)
        {
            if (modifiers != CtrlAltShift)
            {
                return HotkeyVerdict.Refuse(
                    "Use the Windows key in a shortcut (for example Win+Alt+letter). Shortcuts without it, like Ctrl+C or Alt+F4, belong to your apps.");
            }

            return IsLetter(key)
                ? HotkeyVerdict.Refuse("Ctrl+Alt+Shift with a letter types characters on keyboards that use AltGr. Use a digit or an F-key, or add the Windows key.")
                : HotkeyVerdict.Allow;
        }

        if (others == HotkeyModifiers.None)
        {
            return HotkeyVerdict.Refuse("Windows uses its Win+key shortcuts itself. Add Alt (Win+Alt+key) or another modifier.");
        }

        if (others == (HotkeyModifiers.Control | HotkeyModifiers.Alt | HotkeyModifiers.Shift) && OfficeKeys.Contains(key))
        {
            return HotkeyVerdict.Refuse("Windows uses this combination for the Office key.");
        }

        if (others == HotkeyModifiers.Alt && (WinAltReserved.Contains(key) || IsDigit(key)))
        {
            return HotkeyVerdict.Refuse(IsDigit(key)
                ? "Win+Alt+number opens a taskbar app's jump list."
                : "Windows and Game Bar use this combination (recording, microphone, HDR, the clock).");
        }

        if (others == HotkeyModifiers.Control && (WinCtrlReserved.Contains(key) || IsDigit(key) || key == "SPACE"))
        {
            return HotkeyVerdict.Refuse("Windows uses this Win+Ctrl combination (virtual desktops, narrator, on-screen keyboard, input language).");
        }

        if (others == HotkeyModifiers.Shift && (WinShiftReserved.Contains(key) || IsDigit(key) || key == "SPACE"))
        {
            return HotkeyVerdict.Refuse("Windows uses this Win+Shift combination (screenshots, restoring windows, input language).");
        }

        if (others == (HotkeyModifiers.Control | HotkeyModifiers.Shift) && key == "B")
        {
            return HotkeyVerdict.Refuse("Win+Ctrl+Shift+B restarts the graphics driver.");
        }

        return HotkeyVerdict.Allow;
    }

    private static bool IsLetter(string key) => key.Length == 1 && key[0] is >= 'A' and <= 'Z';

    private static bool IsDigit(string key) => key.Length == 1 && key[0] is >= '0' and <= '9';
}
