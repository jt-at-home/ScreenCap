using System.Globalization;
using Avalonia;
using Avalonia.Media;
using ScreenCap.Core.Annotations;

namespace ScreenCap.App.Annotations;

/// <summary>
/// Draws annotations in image coordinates into a target image rectangle. The
/// preview and the full-resolution exporter both use this renderer.
/// </summary>
public static class AnnotationRenderer
{
    private static readonly Typeface TextTypeface =
        new("Inter", FontStyle.Normal, FontWeight.SemiBold);

    public static void Draw(
        DrawingContext context,
        IReadOnlyList<Annotation> annotations,
        Rect imageRect,
        PixelSize imageSize)
    {
        if (annotations.Count == 0 || imageRect.Width <= 0 || imageRect.Height <= 0)
        {
            return;
        }

        var scale = imageRect.Width / imageSize.Width;
        using (context.PushClip(imageRect))
        {
            foreach (var annotation in annotations)
            {
                DrawAnnotation(context, annotation, imageRect, scale);
            }
        }
    }

    private static void DrawAnnotation(
        DrawingContext context,
        Annotation annotation,
        Rect imageRect,
        double scale)
    {
        var brush = new SolidColorBrush(ToColor(annotation.Color));
        var thickness = Math.Max(1, annotation.StrokeWidth * scale);
        var pen = new Pen(brush, thickness, null, PenLineCap.Round, PenLineJoin.Round, 10);

        var start = ToPoint(annotation.Start, imageRect, scale);
        var end = ToPoint(annotation.End, imageRect, scale);

        switch (annotation.Kind)
        {
            case AnnotationKind.Rectangle:
            {
                var rect = FromImageRect(AnnotationGeometry.Normalize(annotation.Start, annotation.End), imageRect, scale);
                if (rect.Width > 0 && rect.Height > 0)
                {
                    context.DrawRectangle(null, pen, rect);
                }

                break;
            }
            case AnnotationKind.Ellipse:
            {
                var rect = FromImageRect(AnnotationGeometry.Normalize(annotation.Start, annotation.End), imageRect, scale);
                if (rect.Width > 0 && rect.Height > 0)
                {
                    context.DrawEllipse(
                        null,
                        pen,
                        new Point(rect.Center.X, rect.Center.Y),
                        rect.Width / 2,
                        rect.Height / 2);
                }

                break;
            }
            case AnnotationKind.Line:
                context.DrawLine(pen, start, end);
                break;
            case AnnotationKind.Arrow:
                DrawArrow(context, annotation, brush, pen, imageRect, scale);
                break;
            case AnnotationKind.Text:
            {
                if (string.IsNullOrWhiteSpace(annotation.Text))
                {
                    break;
                }

                var fontSize = (annotation.FontSize > 0 ? annotation.FontSize : 24) * scale;
                var formatted = new FormattedText(
                    annotation.Text,
                    CultureInfo.CurrentCulture,
                    FlowDirection.LeftToRight,
                    TextTypeface,
                    fontSize,
                    brush);
                context.DrawText(formatted, start);
                break;
            }
        }
    }

    private static void DrawArrow(
        DrawingContext context,
        Annotation annotation,
        IBrush brush,
        IPen pen,
        Rect imageRect,
        double scale)
    {
        var head = AnnotationGeometry.CreateArrowHead(
            annotation.Start,
            annotation.End,
            annotation.StrokeWidth > 0 ? annotation.StrokeWidth : 4);

        var start = ToPoint(annotation.Start, imageRect, scale);
        var baseCenter = ToPoint(head.BaseCenter, imageRect, scale);
        var left = ToPoint(head.Left, imageRect, scale);
        var right = ToPoint(head.Right, imageRect, scale);
        var tip = ToPoint(head.Tip, imageRect, scale);

        if (start != tip)
        {
            context.DrawLine(pen, start, baseCenter);
        }

        var geometry = new StreamGeometry();
        using (var geometryContext = geometry.Open())
        {
            geometryContext.BeginFigure(tip, isFilled: true);
            geometryContext.LineTo(left);
            geometryContext.LineTo(right);
            geometryContext.EndFigure(isClosed: true);
        }

        context.DrawGeometry(brush, null, geometry);
    }

    private static Point ToPoint(ImagePoint point, Rect imageRect, double scale) =>
        new(imageRect.X + point.X * scale, imageRect.Y + point.Y * scale);

    private static Rect FromImageRect(ImageRect rect, Rect imageRect, double scale) =>
        new(
            imageRect.X + rect.X * scale,
            imageRect.Y + rect.Y * scale,
            rect.Width * scale,
            rect.Height * scale);

    public static Color ToColor(AnnotationColor color) => color switch
    {
        AnnotationColor.Red => Color.Parse("#FF3B30"),
        AnnotationColor.Blue => Color.Parse("#2F80ED"),
        AnnotationColor.Green => Color.Parse("#27AE60"),
        AnnotationColor.White => Colors.White,
        AnnotationColor.Black => Colors.Black,
        _ => Colors.Red
    };
}
