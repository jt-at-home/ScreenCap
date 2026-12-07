using Avalonia.Threading;
using ScreenCap.App.Views;
using ScreenCap.Core;
using ScreenCap.X11;

namespace ScreenCap.App.Services;

/// <summary>
/// Follows the active window during a countdown and keeps a selection frame
/// around it. The final window is resolved again after the countdown when the
/// capture is actually taken.
/// </summary>
public sealed class ActiveWindowFrameTracker : IDisposable
{
    private readonly X11CaptureEngine _engine;
    private readonly double _renderScaling;
    private readonly DispatcherTimer _timer;

    private SelectionFrame? _frame;
    private bool _active;
    private bool _polling;
    private bool _disposed;

    public ActiveWindowFrameTracker(X11CaptureEngine engine, double renderScaling)
    {
        _engine = engine;
        _renderScaling = renderScaling > 0 ? renderScaling : 1.0;
        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
        _timer.Tick += OnTimerTick;
    }

    public void Start()
    {
        if (_active || _disposed)
        {
            return;
        }

        _active = true;
        _timer.Start();
        _ = PollAsync();
    }

    public void Stop()
    {
        _active = false;
        _timer.Stop();
        _frame?.Dispose();
        _frame = null;
    }

    private void OnTimerTick(object? sender, EventArgs e)
    {
        _ = PollAsync();
    }

    private async Task PollAsync()
    {
        if (!_active || _polling)
        {
            return;
        }

        _polling = true;
        ScreenRect? bounds = null;
        try
        {
            bounds = await Task.Run(() => _engine.GetActiveWindowBounds());
        }
        catch (Exception)
        {
            bounds = null;
        }
        finally
        {
            _polling = false;
        }

        if (!_active)
        {
            return;
        }

        UpdateFrame(bounds);
    }

    private void UpdateFrame(ScreenRect? bounds)
    {
        if (bounds is not { IsEmpty: false } rect)
        {
            _frame?.Hide();
            return;
        }

        if (_frame is null)
        {
            _frame = new SelectionFrame(rect, _renderScaling);
            _frame.Show();
            return;
        }

        _frame.UpdateBounds(rect);
        _frame.Show();
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Stop();
        _timer.Tick -= OnTimerTick;
    }
}
