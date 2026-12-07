using ScreenCap.Core;
using ScreenCap.X11;

namespace ScreenCap.Tests;

public sealed class X11IntegrationTests
{
    private static bool HasDisplay =>
        OperatingSystem.IsLinux() && !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("DISPLAY"));

    [Fact]
    public void Reads_screen_bounds()
    {
        if (!HasDisplay) return;

        var engine = new X11CaptureEngine();
        var bounds = engine.GetScreenBounds();

        Assert.True(bounds.Width > 0);
        Assert.True(bounds.Height > 0);
        Assert.Equal(0, bounds.X);
        Assert.Equal(0, bounds.Y);
    }

    [Fact]
    public void Captures_a_region()
    {
        if (!HasDisplay) return;

        var engine = new X11CaptureEngine();
        var frame = engine.CaptureRegion(new ScreenRect(0, 0, 64, 64));

        Assert.Equal(64, frame.Width);
        Assert.Equal(64, frame.Height);
        Assert.Equal(64 * 4, frame.Stride);
        Assert.Equal(64 * 64 * 4, frame.BgraPixels.Length);
        Assert.Contains(frame.BgraPixels, b => b != 0);
    }

    [Fact]
    public void Captures_the_full_screen()
    {
        if (!HasDisplay) return;

        var engine = new X11CaptureEngine();
        var bounds = engine.GetScreenBounds();
        var frame = engine.CaptureFullScreen();

        Assert.Equal(bounds.Width, frame.Width);
        Assert.Equal(bounds.Height, frame.Height);
        Assert.Equal(bounds.Width * 4, frame.Stride);
        Assert.Equal(bounds.Width * bounds.Height * 4, frame.BgraPixels.Length);
    }

    [Fact]
    public void Rejects_an_empty_region()
    {
        if (!HasDisplay) return;

        var engine = new X11CaptureEngine();
        var exception = Assert.Throws<X11Exception>(() => engine.CaptureRegion(default));
        Assert.Equal(X11ErrorCode.InvalidRegion, exception.Code);
    }

    [Fact]
    public void Rejects_a_region_outside_the_screen()
    {
        if (!HasDisplay) return;

        var engine = new X11CaptureEngine();
        var bounds = engine.GetScreenBounds();
        var outside = new ScreenRect(bounds.Right + 100, bounds.Bottom + 100, 32, 32);
        var exception = Assert.Throws<X11Exception>(() => engine.CaptureRegion(outside));
        Assert.Equal(X11ErrorCode.InvalidRegion, exception.Code);
    }
}
