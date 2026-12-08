using ScreenCap.Core;

namespace ScreenCap.Tests;

public sealed class CaptureBackendSelectorTests
{
    [Fact]
    public void A_wayland_session_uses_the_portal()
    {
        Assert.Equal(
            CaptureBackendKind.Portal,
            CaptureBackendSelector.Select("wayland", "wayland-0", ":0"));
    }

    [Fact]
    public void An_x11_session_uses_direct_capture()
    {
        Assert.Equal(
            CaptureBackendKind.X11,
            CaptureBackendSelector.Select("x11", null, ":0"));
    }

    [Fact]
    public void The_wayland_display_selects_the_portal_when_the_session_type_is_missing()
    {
        Assert.Equal(
            CaptureBackendKind.Portal,
            CaptureBackendSelector.Select(null, "wayland-0", ":0"));
    }

    [Fact]
    public void The_display_selects_x11_when_the_session_type_is_missing()
    {
        Assert.Equal(
            CaptureBackendKind.X11,
            CaptureBackendSelector.Select(null, null, ":0"));
    }

    [Fact]
    public void Nothing_set_falls_back_to_the_portal()
    {
        Assert.Equal(
            CaptureBackendKind.Portal,
            CaptureBackendSelector.Select(null, null, null));
    }

    [Theory]
    [InlineData("portal", CaptureBackendKind.Portal)]
    [InlineData("PORTAL", CaptureBackendKind.Portal)]
    [InlineData("x11", CaptureBackendKind.X11)]
    [InlineData(" X11 ", CaptureBackendKind.X11)]
    public void The_override_wins(string value, CaptureBackendKind expected)
    {
        Assert.Equal(
            expected,
            CaptureBackendSelector.Select("wayland", "wayland-0", ":0", value));
    }

    [Fact]
    public void An_unknown_override_is_ignored()
    {
        Assert.Equal(
            CaptureBackendKind.X11,
            CaptureBackendSelector.Select("x11", null, ":0", "bogus"));
    }

    [Theory]
    [InlineData("portal", true, CaptureBackendKind.Portal)]
    [InlineData("x11", true, CaptureBackendKind.X11)]
    [InlineData("", false, CaptureBackendKind.X11)]
    [InlineData(null, false, CaptureBackendKind.X11)]
    public void Parses_override_values(string? value, bool expectedSuccess, CaptureBackendKind expectedKind)
    {
        var success = CaptureBackendSelector.TryParseOverride(value, out var kind);

        Assert.Equal(expectedSuccess, success);
        if (expectedSuccess)
        {
            Assert.Equal(expectedKind, kind);
        }
    }
}
