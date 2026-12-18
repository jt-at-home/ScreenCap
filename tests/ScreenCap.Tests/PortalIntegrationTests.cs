using ScreenCap.Core;
using ScreenCap.Portal;

namespace ScreenCap.Tests;

/// <summary>
/// End-to-end portal checks. Skipped by default because they take a real
/// screenshot of the desktop; enable with SCREENCAP_PORTAL_TESTS=1.
/// </summary>
public sealed class PortalIntegrationTests
{
    private static bool IsEnabled =>
        OperatingSystem.IsLinux() &&
        Environment.GetEnvironmentVariable("SCREENCAP_PORTAL_TESTS") == "1" &&
        !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("DBUS_SESSION_BUS_ADDRESS"));

    [Fact]
    public async Task Reads_the_screenshot_portal_version()
    {
        if (!IsEnabled) return;

        using var backend = await PortalCaptureBackend.CreateAsync();

        Assert.True(backend.PortalVersion >= 1);
        Assert.Equal("Wayland (xdg-desktop-portal)", backend.DisplayName);
    }

    [Fact]
    public async Task Captures_the_screen_through_the_portal()
    {
        if (!IsEnabled) return;

        using var backend = await PortalCaptureBackend.CreateAsync();
        var frame = await backend.CaptureFullScreenAsync();

        Assert.True(frame.Width > 0);
        Assert.True(frame.Height > 0);
        Assert.Equal(frame.Width * 4, frame.Stride);
        Assert.Equal(frame.Width * frame.Height * 4, frame.BgraPixels.Length);
        Assert.Contains(frame.BgraPixels, value => value != 0);
    }

    [Fact]
    public async Task Captures_a_region_through_the_cinnamon_interface_on_cinnamon()
    {
        if (!IsEnabled) return;

        var desktop = Environment.GetEnvironmentVariable("XDG_CURRENT_DESKTOP");
        if (desktop is null ||
            !desktop.Contains("cinnamon", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        using var backend = await PortalCaptureBackend.CreateAsync(WaylandCaptureMode.Cinnamon);
        var frame = await backend.CaptureSelectedRegionAsync(new ScreenRect(0, 0, 64, 64));

        Assert.Equal(64, frame.Width);
        Assert.Equal(64, frame.Height);
        Assert.Equal(frame.Width * frame.Height * 4, frame.BgraPixels.Length);
    }
}
