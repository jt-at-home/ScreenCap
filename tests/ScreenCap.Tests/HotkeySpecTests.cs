using ScreenCap.Core;

namespace ScreenCap.Tests;

public sealed class HotkeySpecTests
{
    [Fact]
    public void Parses_default_hotkey()
    {
        var spec = HotkeySpec.Parse("Ctrl+Shift+S");

        Assert.Equal(HotkeyModifiers.Control | HotkeyModifiers.Shift, spec.Modifiers);
        Assert.Equal("S", spec.Key);
        Assert.Equal("s", spec.KeysymName);
        Assert.Equal("Ctrl+Shift+S", spec.ToString());
    }

    [Fact]
    public void Accepts_a_key_without_modifiers()
    {
        var spec = HotkeySpec.Parse("Print");

        Assert.Equal(HotkeyModifiers.None, spec.Modifiers);
        Assert.Equal("Print", spec.Key);
        Assert.Equal("Print", spec.KeysymName);
    }

    [Theory]
    [InlineData("PrintScreen", "Print")]
    [InlineData("Esc", "Escape")]
    [InlineData("PageUp", "PageUp")]
    [InlineData("PageDown", "PageDown")]
    [InlineData("F5", "F5")]
    public void Normalizes_aliases(string input, string expectedKey)
    {
        var spec = HotkeySpec.Parse("Alt+" + input);
        Assert.Equal(expectedKey, spec.Key);
    }

    [Theory]
    [InlineData("")]
    [InlineData("Ctrl+")]
    [InlineData("Ctrl+Shift")]
    [InlineData("Ctrl+Ctrl+S")]
    [InlineData("Hyper+S")]
    [InlineData("Ctrl+NotAKey")]
    public void Rejects_invalid_hotkeys(string input)
    {
        Assert.False(HotkeySpec.TryParse(input, out _, out _));
    }

    [Fact]
    public void Maps_super_to_x11_mod4()
    {
        var spec = HotkeySpec.Parse("Super+Print");
        Assert.Equal(64u, spec.X11Modifiers);
    }

    [Theory]
    [InlineData("Ctrl+Shift+S", "CTRL+SHIFT+s")]
    [InlineData("Super+Print", "LOGO+Print")]
    [InlineData("Alt+F5", "ALT+F5")]
    [InlineData("Ctrl+Alt+Shift+Super+PageUp", "CTRL+ALT+SHIFT+LOGO+Prior")]
    public void Formats_the_xdg_shortcut_trigger(string input, string expected)
    {
        Assert.Equal(expected, HotkeySpec.Parse(input).ToXdgTrigger());
    }

    [Theory]
    [InlineData("Ctrl+Shift+S", "<Primary><Shift>s")]
    [InlineData("Super+Print", "<Super>Print")]
    [InlineData("Alt+F5", "<Alt>F5")]
    [InlineData("Ctrl+Alt+Shift+Super+PageUp", "<Primary><Alt><Shift><Super>Prior")]
    public void Formats_the_cinnamon_accelerator(string input, string expected)
    {
        Assert.Equal(expected, HotkeySpec.Parse(input).ToCinnamonAccelerator());
    }
}
