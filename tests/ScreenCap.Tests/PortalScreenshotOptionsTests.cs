using ScreenCap.Portal;

namespace ScreenCap.Tests;

public sealed class PortalScreenshotOptionsTests
{
    private const string Token = "screencap_token";

    [Fact]
    public void Version_2_screen_capture_is_non_interactive()
    {
        var options = PortalScreenshotOptions.Create(PortalScreenshotRequest.Screen, 2, 0, Token);

        Assert.Equal(Token, options["handle_token"].GetString());
        Assert.False(options["interactive"].GetBool());
        Assert.False(options.ContainsKey("target"));
    }

    [Fact]
    public void Version_2_area_capture_falls_back_to_the_interactive_dialog()
    {
        var options = PortalScreenshotOptions.Create(PortalScreenshotRequest.Area, 2, 0, Token);

        Assert.True(options["interactive"].GetBool());
        Assert.False(options.ContainsKey("target"));
    }

    [Fact]
    public void Version_2_window_capture_falls_back_to_the_interactive_dialog()
    {
        var options = PortalScreenshotOptions.Create(PortalScreenshotRequest.ActiveWindow, 2, 0, Token);

        Assert.True(options["interactive"].GetBool());
        Assert.False(options.ContainsKey("target"));
    }

    [Fact]
    public void Version_3_targets_are_used_when_advertised()
    {
        const uint allTargets = 1 | 2 | 4 | 8;

        var screen = PortalScreenshotOptions.Create(PortalScreenshotRequest.Screen, 3, allTargets, Token);
        Assert.False(screen["interactive"].GetBool());
        Assert.Equal(1u, screen["target"].GetUInt32());

        var area = PortalScreenshotOptions.Create(PortalScreenshotRequest.Area, 3, allTargets, Token);
        Assert.False(area["interactive"].GetBool());
        Assert.Equal(4u, area["target"].GetUInt32());

        var window = PortalScreenshotOptions.Create(
            PortalScreenshotRequest.ActiveWindow,
            3,
            allTargets,
            Token);
        Assert.False(window["interactive"].GetBool());
        Assert.Equal(8u, window["target"].GetUInt32());
    }

    [Fact]
    public void Version_3_falls_back_when_a_target_is_not_advertised()
    {
        var options = PortalScreenshotOptions.Create(PortalScreenshotRequest.Area, 3, 1, Token);

        Assert.True(options["interactive"].GetBool());
        Assert.False(options.ContainsKey("target"));
    }

    [Fact]
    public void Options_always_include_the_handle_token()
    {
        foreach (var request in Enum.GetValues<PortalScreenshotRequest>())
        {
            var options = PortalScreenshotOptions.Create(request, 2, 0, Token);
            Assert.Equal(Token, options["handle_token"].GetString());
        }
    }
}
