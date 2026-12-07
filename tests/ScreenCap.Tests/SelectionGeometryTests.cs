using ScreenCap.Core;

namespace ScreenCap.Tests;

public sealed class SelectionGeometryTests
{
    [Fact]
    public void Normalizes_reverse_drag()
    {
        var rect = SelectionGeometry.Normalize(80, 90, 20, 30, 100, 100, 200, 200);

        Assert.Equal(new ScreenRect(40, 60, 120, 120), rect);
    }

    [Fact]
    public void Clamps_to_image_bounds()
    {
        var rect = SelectionGeometry.Normalize(-20, -10, 250, 300, 100, 100, 200, 200);

        Assert.Equal(new ScreenRect(0, 0, 200, 200), rect);
    }

    [Fact]
    public void Rejects_tiny_selection()
    {
        var rect = SelectionGeometry.Normalize(10, 10, 10.5, 10.5, 100, 100, 200, 200);

        Assert.True(rect.IsEmpty);
    }

    [Fact]
    public void Supports_non_unit_overlay_scale()
    {
        var rect = SelectionGeometry.Normalize(10, 20, 60, 80, 100, 100, 200, 200);

        Assert.Equal(new ScreenRect(20, 40, 100, 120), rect);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(-1, 0)]
    [InlineData(0, -1)]
    public void Rejects_empty_view(double width, double height)
    {
        var rect = SelectionGeometry.Normalize(1, 2, 3, 4, width, height, 100, 100);
        Assert.True(rect.IsEmpty);
    }
}
