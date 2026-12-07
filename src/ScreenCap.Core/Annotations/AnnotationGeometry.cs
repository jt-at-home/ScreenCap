namespace ScreenCap.Core.Annotations;

public readonly record struct ArrowHead(
    ImagePoint Tip,
    ImagePoint BaseCenter,
    ImagePoint Left,
    ImagePoint Right);

public static class AnnotationGeometry
{
    public const double MinimumRectangleSize = 3;
    public const double MinimumLineLength = 4;
    public const double ArrowHeadLengthPerStroke = 4.7;
    public const double ArrowHeadWidthRatio = 0.78;
    public const double MinimumArrowHeadLength = 12;
    public const double MaximumArrowHeadLength = 80;

    public static ImagePoint Clamp(ImagePoint point, int imageWidth, int imageHeight) =>
        new(
            Math.Clamp(point.X, 0, Math.Max(0, imageWidth)),
            Math.Clamp(point.Y, 0, Math.Max(0, imageHeight)));

    public static ImageRect Normalize(ImagePoint start, ImagePoint end)
    {
        var left = Math.Min(start.X, end.X);
        var top = Math.Min(start.Y, end.Y);
        return new ImageRect(left, top, Math.Abs(end.X - start.X), Math.Abs(end.Y - start.Y));
    }

    /// <summary>
    /// Applies a square/circle constraint while keeping the drag direction.
    /// </summary>
    public static ImagePoint ConstrainToSquare(ImagePoint start, ImagePoint end)
    {
        var dx = end.X - start.X;
        var dy = end.Y - start.Y;
        var size = Math.Max(Math.Abs(dx), Math.Abs(dy));

        var signX = dx == 0 ? 1 : Math.Sign(dx);
        var signY = dy == 0 ? 1 : Math.Sign(dy);

        return new ImagePoint(
            start.X + signX * size,
            start.Y + signY * size);
    }

    public static ArrowHead CreateArrowHead(
        ImagePoint start,
        ImagePoint end,
        double strokeWidth)
    {
        var headLength = Math.Clamp(
            strokeWidth * ArrowHeadLengthPerStroke,
            MinimumArrowHeadLength,
            MaximumArrowHeadLength);

        return CreateArrowHead(start, end, headLength, headLength * ArrowHeadWidthRatio);
    }

    public static ArrowHead CreateArrowHead(
        ImagePoint start,
        ImagePoint end,
        double headLength,
        double headWidth)
    {
        var dx = end.X - start.X;
        var dy = end.Y - start.Y;
        var length = Math.Sqrt(dx * dx + dy * dy);
        if (length < 0.001)
        {
            return new ArrowHead(end, end, end, end);
        }

        var ux = dx / length;
        var uy = dy / length;
        var actualHeadLength = Math.Clamp(headLength, 0, length);
        var baseCenter = new ImagePoint(
            end.X - ux * actualHeadLength,
            end.Y - uy * actualHeadLength);
        var halfWidth = headWidth / 2;
        var perpendicular = new ImagePoint(-uy * halfWidth, ux * halfWidth);

        return new ArrowHead(
            end,
            baseCenter,
            new ImagePoint(baseCenter.X + perpendicular.X, baseCenter.Y + perpendicular.Y),
            new ImagePoint(baseCenter.X - perpendicular.X, baseCenter.Y - perpendicular.Y));
    }

    public static bool IsRectangleLargeEnough(ImageRect rect, double minimum = MinimumRectangleSize) =>
        rect.Width >= minimum && rect.Height >= minimum;

    public static bool IsLineLargeEnough(
        ImagePoint start,
        ImagePoint end,
        double minimum = MinimumLineLength)
    {
        var dx = end.X - start.X;
        var dy = end.Y - start.Y;
        return Math.Sqrt(dx * dx + dy * dy) >= minimum;
    }

    public static double DefaultStrokeWidth(int imageWidth) =>
        Math.Clamp(imageWidth / 900.0, 2, 6);

    public static double DefaultTextFontSize(int imageHeight) =>
        Math.Clamp(imageHeight * 0.02, 18, 48);
}
