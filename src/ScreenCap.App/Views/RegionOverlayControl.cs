using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using ScreenCap.Core;

namespace ScreenCap.App.Views;

/// <summary>
/// Draws a frozen screenshot with a dimmed exterior and a bright selection.
/// </summary>
public sealed class RegionOverlayControl : Control
{
    private static readonly IBrush DimBrush = new SolidColorBrush(Color.FromArgb(158, 0, 0, 0));
    private static readonly IPen SelectionPen = new Pen(Brushes.White, 1.5);

    public Bitmap? Image { get; set; }

    public ScreenRect Selection { get; set; }

    public override void Render(DrawingContext context)
    {
        var bounds = new Rect(Bounds.Size);
        if (Image is null)
        {
            context.FillRectangle(Brushes.Black, bounds);
            return;
        }

        context.DrawImage(Image, new Rect(Image.Size), bounds);
        context.FillRectangle(DimBrush, bounds);

        if (Selection.IsEmpty)
        {
            return;
        }

        var scaleX = bounds.Width / Image.PixelSize.Width;
        var scaleY = bounds.Height / Image.PixelSize.Height;
        var destination = new Rect(
            Selection.X * scaleX,
            Selection.Y * scaleY,
            Selection.Width * scaleX,
            Selection.Height * scaleY);

        var source = new Rect(
            Selection.X * Image.Size.Width / Image.PixelSize.Width,
            Selection.Y * Image.Size.Height / Image.PixelSize.Height,
            Selection.Width * Image.Size.Width / Image.PixelSize.Width,
            Selection.Height * Image.Size.Height / Image.PixelSize.Height);

        context.DrawImage(Image, source, destination);
        context.DrawRectangle(null, SelectionPen, destination);
    }
}
