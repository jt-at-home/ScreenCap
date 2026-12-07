using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using ScreenCap.App.Services;
using ScreenCap.Core;

namespace ScreenCap.App.Views;

public partial class RegionOverlayWindow : Window
{
    private readonly CaptureFrame _frame;
    private readonly Bitmap _bitmap;
    private readonly TaskCompletionSource<ScreenRect?> _completion =
        new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly int _delaySeconds;

    private DispatcherTimer? _countdownTimer;
    private int _remainingSeconds;
    private bool _countdownExpired;
    private Point _start;
    private bool _dragging;
    private ScreenRect _selection;
    private ScreenRect? _result;
    private bool _closed;

    public RegionOverlayWindow(
        CaptureFrame frame,
        ScreenRect screenBounds,
        double renderScaling,
        int delaySeconds = 0)
    {
        InitializeComponent();

        _frame = frame;
        _bitmap = BitmapFactory.Create(frame);
        Overlay.Image = _bitmap;
        _delaySeconds = Math.Max(0, delaySeconds);

        var scale = renderScaling > 0 ? renderScaling : 1.0;
        Position = new PixelPoint(screenBounds.X, screenBounds.Y);
        Width = frame.Width / scale;
        Height = frame.Height / scale;

        if (_delaySeconds > 0)
        {
            _remainingSeconds = _delaySeconds;
            CountdownBadge.IsVisible = true;
            CountdownText.Text = $"Capture in {_remainingSeconds}s";
            HintText.Text = "Drag to select while the countdown runs  •  Esc cancels";
            _countdownTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _countdownTimer.Tick += OnCountdownTick;
        }

        Opened += OnOverlayOpened;
        Closed += OnOverlayClosed;
    }

    public Task<ScreenRect?> WaitForSelectionAsync() => _completion.Task;

    private void OnOverlayOpened(object? sender, EventArgs e)
    {
        Activate();
        Focus();
        _countdownTimer?.Start();
    }

    private void OnOverlayClosed(object? sender, EventArgs e)
    {
        if (_closed)
        {
            return;
        }

        _closed = true;
        if (_countdownTimer is not null)
        {
            _countdownTimer.Stop();
            _countdownTimer.Tick -= OnCountdownTick;
            _countdownTimer = null;
        }

        _bitmap.Dispose();
        _completion.TrySetResult(_result);
    }

    private void OnPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        var point = e.GetCurrentPoint(this);
        if (point.Properties.IsRightButtonPressed)
        {
            Cancel();
            return;
        }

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

        if (_delaySeconds == 0 || _countdownExpired)
        {
            Accept();
            return;
        }

        HintText.Text = $"Selection set — capturing in {_remainingSeconds}s  •  Esc cancels";
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            Cancel();
            e.Handled = true;
        }
        else if (e.Key == Key.Enter && !_selection.IsEmpty && (_delaySeconds == 0 || _countdownExpired))
        {
            Accept();
            e.Handled = true;
        }
    }

    private void OnCountdownTick(object? sender, EventArgs e)
    {
        _remainingSeconds--;
        if (_remainingSeconds > 0)
        {
            CountdownText.Text = $"Capture in {_remainingSeconds}s";
            if (!_selection.IsEmpty && !_dragging)
            {
                HintText.Text = $"Selection set — capturing in {_remainingSeconds}s  •  Esc cancels";
            }

            return;
        }

        _countdownExpired = true;
        _countdownTimer?.Stop();
        CountdownText.Text = "Time's up";

        if (_selection.IsEmpty)
        {
            HintText.Text = "Time's up — drag to select a region  •  Esc cancels";
            return;
        }

        if (_dragging)
        {
            HintText.Text = "Time's up — release to capture";
            return;
        }

        Accept();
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
