using Avalonia;
using Avalonia.Media.Imaging;
using ScreenCap.Core.Annotations;

namespace ScreenCap.App.Annotations;

public static class AnnotationExporter
{
    /// <summary>
    /// Flattens the base capture and annotations into a full-resolution bitmap.
    /// The caller owns and must dispose the returned bitmap.
    /// </summary>
    public static RenderTargetBitmap Compose(
        Bitmap baseImage,
        IReadOnlyList<Annotation> annotations)
    {
        ArgumentNullException.ThrowIfNull(baseImage);
        ArgumentNullException.ThrowIfNull(annotations);

        var width = baseImage.PixelSize.Width;
        var height = baseImage.PixelSize.Height;
        var target = new RenderTargetBitmap(
            new PixelSize(width, height),
            new Vector(96, 96));

        using (var context = target.CreateDrawingContext())
        {
            var imageRect = new Rect(0, 0, width, height);
            context.DrawImage(baseImage, new Rect(baseImage.Size), imageRect);
            AnnotationRenderer.Draw(
                context,
                annotations,
                imageRect,
                new PixelSize(width, height));
        }

        return target;
    }
}
