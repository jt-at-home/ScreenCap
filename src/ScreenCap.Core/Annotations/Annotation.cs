namespace ScreenCap.Core.Annotations;

public enum AnnotationKind
{
    Rectangle,
    Ellipse,
    Line,
    Arrow,
    Text
}

public enum AnnotationColor
{
    Red,
    Blue,
    Green,
    White,
    Black
}

public readonly record struct ImagePoint(double X, double Y)
{
    public static ImagePoint operator +(ImagePoint point, ImagePoint offset) =>
        new(point.X + offset.X, point.Y + offset.Y);
}

public readonly record struct ImageRect(double X, double Y, double Width, double Height)
{
    public double Right => X + Width;

    public double Bottom => Y + Height;

    public bool IsEmpty => Width <= 0 || Height <= 0;
}

/// <summary>
/// An annotation in image-pixel coordinates. Coordinates are independent of
/// preview scaling, so the same data renders identically in the preview and in
/// a full-resolution export.
/// </summary>
public sealed record Annotation(
    AnnotationKind Kind,
    AnnotationColor Color,
    ImagePoint Start,
    ImagePoint End,
    string? Text = null,
    double FontSize = 0,
    double StrokeWidth = 0);
