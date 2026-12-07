using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using ScreenCap.Core;

namespace ScreenCap.App.Views;

/// <summary>
/// Four thin, non-activating windows that outline the chosen screen, region or
/// window while a countdown runs. The interior is left uncovered so the user can
/// still interact with the desktop underneath.
/// </summary>
public sealed class SelectionFrame : IDisposable
{
    private const int Thickness = 2;

    private static readonly IBrush FrameBrush = new SolidColorBrush(Color.Parse("#4C9DFF"));

    private readonly List<Window> _windows = new(4);
    private readonly double _scale;

    private bool _disposed;

    public SelectionFrame(ScreenRect bounds, double renderScaling)
    {
        _scale = renderScaling > 0 ? renderScaling : 1.0;

        for (var i = 0; i < 4; i++)
        {
            _windows.Add(new Window
            {
                WindowDecorations = WindowDecorations.None,
                CanResize = false,
                Topmost = true,
                ShowInTaskbar = false,
                ShowActivated = false,
                Focusable = false,
                IsHitTestVisible = false,
                WindowStartupLocation = WindowStartupLocation.Manual,
                Width = 1,
                Height = 1,
                Background = FrameBrush,
                Content = null
            });
        }

        UpdateBounds(bounds);
    }

    public void UpdateBounds(ScreenRect bounds)
    {
        if (_disposed)
        {
            return;
        }

        SetWindow(0, bounds.X, bounds.Y, bounds.Width, Thickness);
        SetWindow(1, bounds.X, bounds.Bottom - Thickness, bounds.Width, Thickness);
        SetWindow(2, bounds.X, bounds.Y, Thickness, bounds.Height);
        SetWindow(3, bounds.Right - Thickness, bounds.Y, Thickness, bounds.Height);
    }

    public void Show()
    {
        foreach (var window in _windows)
        {
            window.Show();
        }
    }

    public void Hide()
    {
        foreach (var window in _windows)
        {
            window.Hide();
        }
    }

    private void SetWindow(int index, int x, int y, int width, int height)
    {
        var window = _windows[index];
        window.Position = new PixelPoint(x, y);
        window.Width = Math.Max(1, width) / _scale;
        window.Height = Math.Max(1, height) / _scale;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        foreach (var window in _windows)
        {
            window.Close();
        }

        _windows.Clear();
    }
}
