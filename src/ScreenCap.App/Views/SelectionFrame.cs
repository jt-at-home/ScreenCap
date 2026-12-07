using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using ScreenCap.Core;

namespace ScreenCap.App.Views;

/// <summary>
/// Four thin, non-activating windows that outline the chosen region while the
/// countdown finishes. The interior is left uncovered so the user can still
/// right-click and use the desktop underneath.
/// </summary>
public sealed class SelectionFrame : IDisposable
{
    private static readonly IBrush FrameBrush = new SolidColorBrush(Color.Parse("#4C9DFF"));

    private readonly List<Window> _windows = new(4);
    private bool _disposed;

    public SelectionFrame(ScreenRect bounds, double renderScaling)
    {
        var scale = renderScaling > 0 ? renderScaling : 1.0;
        const int thickness = 2;

        AddWindow(bounds.X, bounds.Y, bounds.Width, thickness, scale);
        AddWindow(bounds.X, bounds.Bottom - thickness, bounds.Width, thickness, scale);
        AddWindow(bounds.X, bounds.Y, thickness, bounds.Height, scale);
        AddWindow(bounds.Right - thickness, bounds.Y, thickness, bounds.Height, scale);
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

    private void AddWindow(int x, int y, int width, int height, double scale)
    {
        var window = new Window
        {
            WindowDecorations = WindowDecorations.None,
            CanResize = false,
            Topmost = true,
            ShowInTaskbar = false,
            ShowActivated = false,
            Focusable = false,
            IsHitTestVisible = false,
            WindowStartupLocation = WindowStartupLocation.Manual,
            Position = new PixelPoint(x, y),
            Width = width / scale,
            Height = height / scale,
            Background = FrameBrush,
            Content = null
        };

        _windows.Add(window);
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
