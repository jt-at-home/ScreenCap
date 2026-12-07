using ScreenCap.Core.Annotations;

namespace ScreenCap.Tests;

public sealed class AnnotationGeometryTests
{
    [Fact]
    public void Normalizes_reverse_drag()
    {
        var rect = AnnotationGeometry.Normalize(
            new ImagePoint(100, 80),
            new ImagePoint(20, 10));

        Assert.Equal(new ImageRect(20, 10, 80, 70), rect);
    }

    [Theory]
    [InlineData(10, 20, 60, 40, 60, 70)]
    [InlineData(60, 40, 10, 20, 10, -10)]
    [InlineData(10, 20, 20, 70, 60, 70)]
    [InlineData(10, 20, 10, 70, 60, 70)]
    [InlineData(10, 20, 60, 20, 60, 70)]
    public void Square_constraint_keeps_drag_direction(
        double sx, double sy, double ex, double ey, double expectedX, double expectedY)
    {
        var result = AnnotationGeometry.ConstrainToSquare(
            new ImagePoint(sx, sy),
            new ImagePoint(ex, ey));

        Assert.Equal(new ImagePoint(expectedX, expectedY), result);
    }

    [Fact]
    public void Arrowhead_points_follow_the_line_direction()
    {
        var head = AnnotationGeometry.CreateArrowHead(
            new ImagePoint(0, 0),
            new ImagePoint(100, 0),
            headLength: 20,
            headWidth: 10);

        Assert.Equal(new ImagePoint(100, 0), head.Tip);
        Assert.Equal(new ImagePoint(80, 0), head.BaseCenter);
        Assert.Equal(new ImagePoint(80, 5), head.Left);
        Assert.Equal(new ImagePoint(80, -5), head.Right);
    }

    [Fact]
    public void Arrowhead_handles_diagonal_lines()
    {
        var head = AnnotationGeometry.CreateArrowHead(
            new ImagePoint(0, 0),
            new ImagePoint(30, 40),
            headLength: 10,
            headWidth: 8);

        Assert.Equal(new ImagePoint(30, 40), head.Tip);
        Assert.Equal(10, Distance(head.BaseCenter, head.Tip), 6);
        Assert.Equal(8, Distance(head.Left, head.Right), 6);
    }

    [Fact]
    public void Arrowhead_scales_with_stroke_width()
    {
        var thin = AnnotationGeometry.CreateArrowHead(
            new ImagePoint(0, 0),
            new ImagePoint(300, 0),
            strokeWidth: 2);
        var thick = AnnotationGeometry.CreateArrowHead(
            new ImagePoint(0, 0),
            new ImagePoint(300, 0),
            strokeWidth: 8);

        Assert.True(Distance(thick.BaseCenter, thick.Tip) > Distance(thin.BaseCenter, thin.Tip));
        Assert.True(Distance(thick.Left, thick.Right) > Distance(thin.Left, thin.Right));
    }

    [Fact]
    public void Arrowhead_length_is_bounded()
    {
        var tiny = AnnotationGeometry.CreateArrowHead(
            new ImagePoint(0, 0),
            new ImagePoint(300, 0),
            strokeWidth: 0.1);
        var huge = AnnotationGeometry.CreateArrowHead(
            new ImagePoint(0, 0),
            new ImagePoint(300, 0),
            strokeWidth: 1000);

        Assert.Equal(AnnotationGeometry.MinimumArrowHeadLength, Distance(tiny.BaseCenter, tiny.Tip), 6);
        Assert.Equal(AnnotationGeometry.MaximumArrowHeadLength, Distance(huge.BaseCenter, huge.Tip), 6);
    }

    [Fact]
    public void Clamps_to_image_bounds()
    {
        Assert.Equal(
            new ImagePoint(0, 0),
            AnnotationGeometry.Clamp(new ImagePoint(-20, -5), 100, 80));

        Assert.Equal(
            new ImagePoint(100, 80),
            AnnotationGeometry.Clamp(new ImagePoint(120, 90), 100, 80));
    }

    [Fact]
    public void Rejects_tiny_geometry()
    {
        Assert.False(AnnotationGeometry.IsRectangleLargeEnough(new ImageRect(0, 0, 2, 10)));
        Assert.False(AnnotationGeometry.IsLineLargeEnough(
            new ImagePoint(0, 0),
            new ImagePoint(2, 2)));
        Assert.True(AnnotationGeometry.IsRectangleLargeEnough(new ImageRect(0, 0, 4, 4)));
    }

    [Fact]
    public void Defaults_are_bounded()
    {
        Assert.Equal(2, AnnotationGeometry.DefaultStrokeWidth(100));
        Assert.Equal(6, AnnotationGeometry.DefaultStrokeWidth(10000));
        Assert.Equal(18, AnnotationGeometry.DefaultTextFontSize(100));
        Assert.Equal(48, AnnotationGeometry.DefaultTextFontSize(10000));
    }

    private static double Distance(ImagePoint a, ImagePoint b) =>
        Math.Sqrt(Math.Pow(a.X - b.X, 2) + Math.Pow(a.Y - b.Y, 2));
}
