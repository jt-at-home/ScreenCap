using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using ScreenCap.App.Services;
using ScreenCap.Core;

namespace ScreenCap.App.Views;

/// <summary>
/// Full-screen frozen-screenshot selector. It runs no timer: the capture delay
/// starts only after the user has chosen a region.
/// </summary>
public partial class RegionOverlayWindow : Window
{
    private readonly CaptureFrame _frame;
    private readonly Bitmap _bitmap;
    private readonly TaskCompletionSource<ScreenRect?> _completion =
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    private Point _start;
    private bool _dragging;
    private ScreenRect _selection;
    private ScreenRect? _result;
    private bool _closed;

    public RegionOverlayWindow(
        CaptureFrame frame,
        ScreenRect screenBounds,
        double renderScaling)
    {
        InitializeComponent();

        _frame = frame;
        _bitmap = BitmapFactory.Create(frame);
        Overlay.Image = _bitmap;

        var scale = renderScaling > 0 ? renderScaling : 1.0;
        Position = new PixelPoint(screenBounds.X, screenBounds.Y);
        Width = frame.Width / scale;
        Height = frame.Height / scale;

        Opened += OnOverlayOpened;
        Closed += OnOverlayClosed;
    }

    public Task<ScreenRect?> WaitForSelectionAsync() => _completion.Task;

    private void OnOverlayOpened(object? sender, EventArgs e)
    {
        Activate();
        Focus();
    }

    private void OnOverlayClosed(object? sender, EventArgs e)
    {
        if (_closed)
        {
            return;
        }

        _closed = true;
        _bitmap.Dispose();
        _completion.TrySetResult(_result);
    }

    private void OnPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        var point = e.GetCurrentPoint(this);
        if (!point.Properties.IsLeftButtonPressed)
        {
            return;
        }

        _dragging = true;
        _start = point.Position;
        _selection = default;
        Overlay.Selection = default;
        Overlay.InvalidateVisual();
        SizeBadge.IsVisible = false;
        e.Pointer.Capture(this);
        e.Handled = true;
    }

    private void OnPointerMoved(object? sender, PointerEventArgs e)
    {
        if (!_dragging)
        {
            return;
        }

        UpdateSelection(e.GetPosition(this));
        e.Handled = true;
    }

    private void OnPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (!_dragging)
        {
            return;
        }

        UpdateSelection(e.GetPosition(this));
        _dragging = false;
        e.Pointer.Capture(null);
        e.Handled = true;

        if (_selection.IsEmpty)
        {
            return;
        }

        // Close the selector as soon as the region is chosen. The caller starts
        // the delay from here, so the capture happens after the selection.
        Accept();
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            Cancel();
            e.Handled = true;
        }
        else if (e.Key == Key.Enter && !_selection.IsEmpty)
        {
            Accept();
            e.Handled = true;
        }
    }

    private void UpdateSelection(Point current)
    {
        _selection = SelectionGeometry.Normalize(
            _start.X,
            _start.Y,
            current.X,
            current.Y,
            Bounds.Width,
            Bounds.Height,
            _frame.Width,
            _frame.Height);

        Overlay.Selection = _selection;
        Overlay.InvalidateVisual();
        UpdateSizeBadge();
    }

    private void UpdateSizeBadge()
    {
        if (_selection.IsEmpty)
        {
            SizeBadge.IsVisible = false;
            return;
        }

        var scaleX = Bounds.Width / _frame.Width;
        var scaleY = Bounds.Height / _frame.Height;
        var x = _selection.X * scaleX;
        var y = _selection.Y * scaleY;
        var left = Math.Clamp(x, 0, Math.Max(0, Bounds.Width - 110));
        var top = y >= 32 ? y - 30 : y + 8;

        SizeBadge.Margin = new Thickness(left, top, 0, 0);
        SizeText.Text = $"{_selection.Width} × {_selection.Height}";
        SizeBadge.IsVisible = true;
    }

    private void Accept()
    {
        if (_selection.IsEmpty)
        {
            return;
        }

        _result = _selection;
        Close();
    }

    private void Cancel()
    {
        _result = null;
        Close();
    }
}
