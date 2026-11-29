using Peninsula.Core.Input;

namespace Peninsula.Core.Tests;

public sealed class HotkeyBindingTests
{
    [Fact]
    public void Default_is_win_alt_p()
    {
        Assert.Equal("Win+Alt+P", HotkeyBinding.Default.ToString());
    }

    [Theory]
    [InlineData("Win+Alt+P", HotkeyModifiers.Windows | HotkeyModifiers.Alt, "P")]
    [InlineData("alt+win+p", HotkeyModifiers.Windows | HotkeyModifiers.Alt, "P")]
    [InlineData(" Ctrl + Shift + space ", HotkeyModifiers.Control | HotkeyModifiers.Shift, "Space")]
    [InlineData("Control+F12", HotkeyModifiers.Control, "F12")]
    [InlineData("Ctrl+Alt+7", HotkeyModifiers.Control | HotkeyModifiers.Alt, "7")]
    public void Valid_text_parses(string text, HotkeyModifiers modifiers, string key)
    {
        Assert.True(HotkeyBinding.TryParse(text, out var binding));

        Assert.Equal(modifiers, binding.Modifiers);
        Assert.Equal(key, binding.Key);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("P")]
    [InlineData("Win+Alt")]
    [InlineData("Win+Alt+P+Q")]
    [InlineData("Win+Alt+F25")]
    [InlineData("Win+Alt+Enter")]
    [InlineData("Win++P")]
    public void Invalid_text_is_rejected(string? text)
    {
        Assert.False(HotkeyBinding.TryParse(text, out _));
    }

    [Fact]
    public void ToString_round_trips()
    {
        Assert.True(HotkeyBinding.TryParse("shift+alt+ctrl+win+f5", out var binding));

        var text = binding.ToString();

        Assert.Equal("Win+Ctrl+Alt+Shift+F5", text);
        Assert.True(HotkeyBinding.TryParse(text, out var again));
        Assert.Equal(binding, again);
    }
}
