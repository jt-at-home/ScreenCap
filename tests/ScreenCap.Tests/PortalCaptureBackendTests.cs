using ScreenCap.Core;
using ScreenCap.Portal;

namespace ScreenCap.Tests;

public sealed class PortalCaptureBackendTests
{
    [Theory]
    [InlineData(WaylandCaptureMode.Automatic, true, false, WaylandCaptureMode.Cinnamon)]
    [InlineData(WaylandCaptureMode.Automatic, true, true, WaylandCaptureMode.Portal)]
    [InlineData(WaylandCaptureMode.Automatic, false, false, WaylandCaptureMode.Portal)]
    [InlineData(WaylandCaptureMode.Portal, true, false, WaylandCaptureMode.Portal)]
    [InlineData(WaylandCaptureMode.Cinnamon, false, true, WaylandCaptureMode.Cinnamon)]
    public void Resolves_the_effective_wayland_region_mode(
        WaylandCaptureMode requested,
        bool cinnamonSession,
        bool portalSupportsTargetSelection,
        WaylandCaptureMode expected)
    {
        Assert.Equal(
            expected,
            PortalCaptureBackend.ResolveRegionCaptureMode(
                requested,
                cinnamonSession,
                portalSupportsTargetSelection));
    }
}
