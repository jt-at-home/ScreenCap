using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using ScreenCap.App.Annotations;
using ScreenCap.Core.Annotations;

namespace ScreenCap.App.Views;

/// <summary>
/// Fits the captured image into the available preview area, draws annotations
/// in image-pixel coordinates, and turns pointer drags into annotation objects.
/// </summary>
public sealed class AnnotationEditor : Control
{
    private readonly List<Annotation> _annotations = new();
    private readonly Stack<Annotation[]> _undo = new();

    private Bitmap? _image;
    private Annotation? _draft;
    private ImagePoint _draftStart;
    private bool _dragging;

    public AnnotationEditor()
    {
        ClipToBounds = true;
        Focusable = true;
        Cursor = new Cursor(StandardCursorType.Cross);
    }

    public Bitmap? Image => _image;

    public AnnotationKind? ActiveTool { get; set; } = AnnotationKind.Rectangle;

    public AnnotationColor ActiveColor { get; set; } = AnnotationColor.Red;

    public double TextSizeScale { get; set; } = 1.0;

    public double StrokeSizeScale { get; set; } = 1.0;

    public IReadOnlyList<Annotation> Annotations => _annotations;

    public bool HasAnnotations => _annotations.Count > 0;

    public bool CanUndo => _undo.Count > 0;

    public event EventHandler? AnnotationsChanged;

    public event EventHandler<AnnotationTextRequestedEventArgs>? TextRequested;

    public void SetImage(Bitmap? image)
    {
        _image = image;
        _annotations.Clear();
        _undo.Clear();
        _draft = null;
        _dragging = false;
        InvalidateVisual();
        AnnotationsChanged?.Invoke(this, EventArgs.Empty);
    }

    public void AddText(ImagePoint point, string text, double fontSize, AnnotationColor color)
    {
        if (string.IsNullOrWhiteSpace(text) || _image is null)
        {
            return;
        }

        PushUndoSnapshot();
        _annotations.Add(new Annotation(
            AnnotationKind.Text,
            color,
            point,
            point,
            text,
            fontSize,
            AnnotationGeometry.DefaultStrokeWidth(_image.PixelSize.Width)));
        InvalidateVisual();
        AnnotationsChanged?.Invoke(this, EventArgs.Empty);
    }

    public void Undo()
    {
        if (_undo.Count == 0)
        {
            return;
        }

        _annotations.Clear();
        _annotations.AddRange(_undo.Pop());
        InvalidateVisual();
        AnnotationsChanged?.Invoke(this, EventArgs.Empty);
    }

    public void Clear()
    {
        if (_annotations.Count == 0)
        {
            return;
        }

        PushUndoSnapshot();
        _annotations.Clear();
        InvalidateVisual();
        AnnotationsChanged?.Invoke(this, EventArgs.Empty);
    }

    public override void Render(DrawingContext context)
    {
        if (_image is null)
        {
            return;
        }

        var imageRect = GetImageRect();
        if (imageRect.Width <= 0 || imageRect.Height <= 0)
        {
            return;
        }

        using (context.PushRenderOptions(new RenderOptions
               {
                   BitmapInterpolationMode = BitmapInterpolationMode.HighQuality
               }))
        {
            context.DrawImage(_image, new Rect(_image.Size), imageRect);
        }

        AnnotationRenderer.Draw(context, _annotations, imageRect, _image.PixelSize);

        if (_draft is not null)
        {
            AnnotationRenderer.Draw(context, new[] { _draft }, imageRect, _image.PixelSize);
        }
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (_image is null || ActiveTool is null)
        {
            return;
        }

        var currentPoint = e.GetCurrentPoint(this);
        if (!currentPoint.Properties.IsLeftButtonPressed)
        {
            return;
        }

        var imagePoint = ToImagePoint(currentPoint.Position, clamp: false);
        if (imagePoint is null)
        {
            return;
        }

        if (ActiveTool == AnnotationKind.Text)
        {
            var scale = GetImageScale();
            var imageFontSize = Math.Clamp(
                AnnotationGeometry.DefaultTextFontSize(_image.PixelSize.Height) * TextSizeScale,
                12,
                96);
            TextRequested?.Invoke(
                this,
                new AnnotationTextRequestedEventArgs(
                    imagePoint.Value,
                    currentPoint.Position,
                    imageFontSize,
                    imageFontSize * scale));
            e.Handled = true;
            return;
        }

        _dragging = true;
        _draftStart = imagePoint.Value;
        _draft = new Annotation(
            ActiveTool.Value,
            ActiveColor,
            _draftStart,
            _draftStart,
            StrokeWidth: Math.Clamp(
                AnnotationGeometry.DefaultStrokeWidth(_image.PixelSize.Width) * StrokeSizeScale,
                1,
                40));
        e.Pointer.Capture(this);
        InvalidateVisual();
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);

        if (!_dragging || _draft is null || _image is null)
        {
            return;
        }

        var end = ToImagePoint(e.GetPosition(this), clamp: true);
        if (end is null)
        {
            return;
        }

        var altEnd = end.Value;
        if ((_draft.Kind is AnnotationKind.Rectangle or AnnotationKind.Ellipse) &&
            e.KeyModifiers.HasFlag(KeyModifiers.Shift))
        {
            altEnd = AnnotationGeometry.ConstrainToSquare(_draftStart, altEnd);
            altEnd = AnnotationGeometry.Clamp(altEnd, _image.PixelSize.Width, _image.PixelSize.Height);
        }

        _draft = _draft with { End = altEnd };
        InvalidateVisual();
        e.Handled = true;
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);

        if (!_dragging || _draft is null)
        {
            return;
        }

        var end = ToImagePoint(e.GetPosition(this), clamp: true);
        if (end is not null)
        {
            var finalEnd = end.Value;
            if ((_draft.Kind is AnnotationKind.Rectangle or AnnotationKind.Ellipse) &&
                e.KeyModifiers.HasFlag(KeyModifiers.Shift))
            {
                finalEnd = AnnotationGeometry.ConstrainToSquare(_draftStart, finalEnd);
                finalEnd = AnnotationGeometry.Clamp(finalEnd, _image!.PixelSize.Width, _image.PixelSize.Height);
            }

            _draft = _draft with { End = finalEnd };
        }

        _dragging = false;
        CommitDraft();
        e.Pointer.Capture(null);
        e.Handled = true;
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        _dragging = false;
        _draft = null;
        InvalidateVisual();
    }

    private void CommitDraft()
    {
        if (_draft is null || _image is null)
        {
            return;
        }

        var draft = _draft;
        _draft = null;

        var valid = draft.Kind switch
        {
            AnnotationKind.Rectangle or AnnotationKind.Ellipse =>
                AnnotationGeometry.IsRectangleLargeEnough(
                    AnnotationGeometry.Normalize(draft.Start, draft.End)),
            AnnotationKind.Line or AnnotationKind.Arrow =>
                AnnotationGeometry.IsLineLargeEnough(draft.Start, draft.End),
            _ => false
        };

        if (!valid)
        {
            InvalidateVisual();
            return;
        }

        PushUndoSnapshot();
        _annotations.Add(draft);
        InvalidateVisual();
        AnnotationsChanged?.Invoke(this, EventArgs.Empty);
    }

    private ImagePoint? ToImagePoint(Point point, bool clamp)
    {
        if (_image is null)
        {
            return null;
        }

        var rect = GetImageRect();
        if (rect.Width <= 0 || rect.Height <= 0)
        {
            return null;
        }

        if (!clamp && !rect.Contains(point))
        {
            return null;
        }

        var x = Math.Clamp(point.X, rect.X, rect.Right);
        var y = Math.Clamp(point.Y, rect.Y, rect.Bottom);
        return new ImagePoint(
            (x - rect.X) / rect.Width * _image.PixelSize.Width,
            (y - rect.Y) / rect.Height * _image.PixelSize.Height);
    }

    private Rect GetImageRect()
    {
        if (_image is null || Bounds.Width <= 0 || Bounds.Height <= 0)
        {
            return default;
        }

        var scale = Math.Min(
            Bounds.Width / _image.PixelSize.Width,
            Bounds.Height / _image.PixelSize.Height);
        var width = _image.PixelSize.Width * scale;
        var height = _image.PixelSize.Height * scale;
        return new Rect(
            (Bounds.Width - width) / 2,
            (Bounds.Height - height) / 2,
            width,
            height);
    }

    private double GetImageScale()
    {
        var rect = GetImageRect();
        return _image is null || _image.PixelSize.Width == 0
            ? 1
            : rect.Width / _image.PixelSize.Width;
    }

    private void PushUndoSnapshot()
    {
        _undo.Push(_annotations.ToArray());
    }
}
