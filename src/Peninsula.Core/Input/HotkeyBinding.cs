namespace Peninsula.Core.Input;

/// <summary>Modifier keys of a global shortcut. The values match the Win32 <c>MOD_*</c> flags on purpose.</summary>
[Flags]
public enum HotkeyModifiers
{
    None = 0,
    Alt = 1,
    Control = 2,
    Shift = 4,
    Windows = 8,
}

/// <summary>
/// A global shortcut such as <c>Win+Alt+P</c>. Keys are limited to letters, digits, F1-F24 and Space,
/// and at least one modifier is required so a stray key press can never trigger it.
/// </summary>
public readonly record struct HotkeyBinding(HotkeyModifiers Modifiers, string Key)
{
    public static HotkeyBinding Default { get; } = new(HotkeyModifiers.Windows | HotkeyModifiers.Alt, "P");

    /// <summary>Parses text like <c>"Win+Alt+P"</c> (case-insensitive, any modifier order).</summary>
    public static bool TryParse(string? text, out HotkeyBinding binding)
    {
        binding = default;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var modifiers = HotkeyModifiers.None;
        string? key = null;

        foreach (var raw in text.Split('+', StringSplitOptions.TrimEntries))
        {
            var part = raw.ToUpperInvariant();
            switch (part)
            {
                case "CTRL" or "CONTROL":
                    modifiers |= HotkeyModifiers.Control;
                    break;
                case "ALT":
                    modifiers |= HotkeyModifiers.Alt;
                    break;
                case "SHIFT":
                    modifiers |= HotkeyModifiers.Shift;
                    break;
                case "WIN" or "WINDOWS" or "META" or "SUPER":
                    modifiers |= HotkeyModifiers.Windows;
                    break;
                default:
                    if (key is not null || !TryNormalizeKey(part, out key))
                    {
                        return false;
                    }

                    break;
            }
        }

        if (key is null || modifiers == HotkeyModifiers.None)
        {
            return false;
        }

        binding = new HotkeyBinding(modifiers, key);
        return true;
    }

    /// <summary>Canonical text, for example <c>Win+Alt+P</c>. Round-trips through <see cref="TryParse"/>.</summary>
    public override string ToString()
    {
        var parts = new List<string>(5);
        if (Modifiers.HasFlag(HotkeyModifiers.Windows))
        {
            parts.Add("Win");
        }

        if (Modifiers.HasFlag(HotkeyModifiers.Control))
        {
            parts.Add("Ctrl");
        }

        if (Modifiers.HasFlag(HotkeyModifiers.Alt))
        {
            parts.Add("Alt");
        }

        if (Modifiers.HasFlag(HotkeyModifiers.Shift))
        {
            parts.Add("Shift");
        }

        parts.Add(Key);
        return string.Join('+', parts);
    }

    private static bool TryNormalizeKey(string upper, out string? key)
    {
        key = null;
        if (upper.Length == 1 && (upper[0] is >= 'A' and <= 'Z' or >= '0' and <= '9'))
        {
            key = upper;
        }
        else if (upper == "SPACE")
        {
            key = "Space";
        }
        else if (upper.Length is 2 or 3 && upper[0] == 'F'
                 && int.TryParse(upper.AsSpan(1), out var number) && number is >= 1 and <= 24)
        {
            key = "F" + number;
        }

        return key is not null;
    }
}
