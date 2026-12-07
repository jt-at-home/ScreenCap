using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform;

namespace ScreenCap.App.Services;

/// <summary>
/// Owns the system tray icon and its native menu. Tray support depends on the
/// desktop environment; creation failure is reported rather than thrown.
/// </summary>
public sealed class TrayService : IDisposable
{
    private TrayIcon? _trayIcon;
    private TrayIcons? _trayIcons;
    private bool _disposed;

    public bool IsCreated => _trayIcon is not null;

    public string? Error { get; private set; }

    public bool TryCreate(
        string toolTip,
        Action open,
        Action captureScreen,
        Action captureRegion,
        Action captureWindow,
        Action settings,
        Action exit)
    {
        if (_trayIcon is not null)
        {
            return true;
        }

        try
        {
            using var stream = AssetLoader.Open(new Uri("avares://ScreenCap/Assets/screencap.png"));
            var icon = new WindowIcon(stream);
            var trayIcon = new TrayIcon
            {
                Icon = icon,
                ToolTipText = toolTip,
                IsVisible = true
            };

            var menu = new NativeMenu();
            menu.Add(CreateItem("Open ScreenCap", open));
            menu.Add(new NativeMenuItemSeparator());
            menu.Add(CreateItem("Capture screen", captureScreen));
            menu.Add(CreateItem("Capture region", captureRegion));
            menu.Add(CreateItem("Capture window", captureWindow));
            menu.Add(new NativeMenuItemSeparator());
            menu.Add(CreateItem("Settings…", settings));
            menu.Add(new NativeMenuItemSeparator());
            menu.Add(CreateItem("Exit ScreenCap", exit));

            trayIcon.Menu = menu;
            trayIcon.Clicked += (_, _) => open();

            var icons = new TrayIcons { trayIcon };
            TrayIcon.SetIcons(Application.Current!, icons);

            _trayIcon = trayIcon;
            _trayIcons = icons;
            return true;
        }
        catch (Exception ex)
        {
            Error = ex.Message;
            Dispose();
            return false;
        }
    }

    public void SetToolTip(string text)
    {
        if (_trayIcon is not null)
        {
            _trayIcon.ToolTipText = text;
        }
    }

    private static NativeMenuItem CreateItem(string header, Action action)
    {
        var item = new NativeMenuItem(header);
        item.Click += (_, _) => action();
        return item;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;

        if (_trayIcons is not null && Application.Current is not null)
        {
            try
            {
                TrayIcon.SetIcons(Application.Current, new TrayIcons());
            }
            catch
            {
                // Best effort while the application is shutting down.
            }
        }

        _trayIcon?.Dispose();
        _trayIcon = null;
        _trayIcons = null;
    }
}
