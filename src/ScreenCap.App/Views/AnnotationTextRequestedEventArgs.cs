using Avalonia;
using ScreenCap.Core.Annotations;

namespace ScreenCap.App.Views;

public sealed class AnnotationTextRequestedEventArgs : EventArgs
{
    public AnnotationTextRequestedEventArgs(
        ImagePoint imagePoint,
        Point viewPoint,
        double imageFontSize,
        double previewFontSize)
    {
        ImagePoint = imagePoint;
        ViewPoint = viewPoint;
        ImageFontSize = imageFontSize;
        PreviewFontSize = previewFontSize;
    }

    public ImagePoint ImagePoint { get; }

    public Point ViewPoint { get; }

    public double ImageFontSize { get; }

    public double PreviewFontSize { get; }
}
