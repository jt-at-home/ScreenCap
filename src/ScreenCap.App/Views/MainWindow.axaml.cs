using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using ScreenCap.App.Services;
using ScreenCap.Core;
using ScreenCap.X11;

namespace ScreenCap.App.Views;

public partial class MainWindow : Window
{
    private readonly SettingsStore _settingsStore;
    private AppSettings _settings;
    private readonly string? _startupWarning;

    private X11CaptureEngine? _engine;
    private HotkeyService? _hotkeyService;
    private TrayService? _trayService;
    private WriteableBitmap? _bitmap;
    private CaptureFrame? _frame;
    private string? _currentPath;
    private bool _busy;
    private bool _ready;
    private bool _initializing;
    private bool _closed;
    private bool _exitRequested;

    public MainWindow()
    {
        InitializeComponent();

        _settingsStore = new SettingsStore();
        _settings = _settingsStore.Load(out _startupWarning);
        DelayCombo.SelectedIndex = DelayToIndex(_settings.DelaySeconds);

        Opened += OnOpened;
        Closing += OnClosing;
        Closed += OnClosed;
        PropertyChanged += OnWindowPropertyChanged;
    }

    private async void OnOpened(object? sender, EventArgs e)
    {
        if (_initializing)
        {
            return;
        }

        _initializing = true;
        ApplyTraySetting();
        await InitializeAsync();
    }

    private async Task InitializeAsync()
    {
        if (IsWaylandSession())
        {
            ShowFatal("ScreenCap currently requires an X11 session. Wayland capture is not supported yet.");
            return;
        }

        try
        {
            var engine = await Task.Run(() => new X11CaptureEngine());
            var bounds = await Task.Run(() => engine.GetScreenBounds());
            _engine = engine;

            try
            {
                _hotkeyService = new HotkeyService();
                _hotkeyService.Pressed += OnHotkeyPressed;

                if (_hotkeyService.TryRegister(_settings.Hotkey, out var hotkeyError))
                {
                    UpdateHotkeyLabel();
                }
                else
                {
                    HotkeyStatusText.Text = "Hotkey unavailable";
                    HotkeyStatusText.Foreground = Avalonia.Media.Brush.Parse("#E5A34A");
                    _trayService?.SetToolTip("ScreenCap");
                    ShowError("The global hotkey could not be registered. " + hotkeyError);
                }
            }
            catch (Exception hotkeyException)
            {
                _hotkeyService?.Dispose();
                _hotkeyService = null;
                HotkeyStatusText.Text = "Hotkey unavailable";
                HotkeyStatusText.Foreground = Avalonia.Media.Brush.Parse("#E5A34A");
                _trayService?.SetToolTip("ScreenCap");
                ShowError("The global hotkey is unavailable: " + hotkeyException.Message);
            }

            _ready = true;
            ScreenInfoText.Text = $"X11 display • {bounds.Width} × {bounds.Height} pixels";
            SetReadyState(true);
            SetStatus("Ready. Capture a screen, region, or the active window.");

            if (!string.IsNullOrWhiteSpace(_startupWarning))
            {
                ShowError(_startupWarning);
            }
        }
        catch (Exception ex)
        {
            ShowFatal("Screen capture could not start: " + ex.Message);
        }
    }

    private void ApplyTraySetting()
    {
        if (!_settings.MinimizeToTray)
        {
            _trayService?.Dispose();
            _trayService = null;
            return;
        }

        EnsureTrayIcon();
    }

    private void EnsureTrayIcon()
    {
        if (_trayService is not null || _closed)
        {
            return;
        }

        var service = new TrayService();
        var created = service.TryCreate(
            $"ScreenCap — {_settings.Hotkey}",
            () => RunOnUi(ShowFromTray),
            () => RunOnUi(() => _ = StartCaptureAsync(CaptureMode.FullScreen)),
            () => RunOnUi(() => _ = StartCaptureAsync(CaptureMode.Region)),
            () => RunOnUi(() => _ = StartCaptureAsync(CaptureMode.ActiveWindow)),
            () => RunOnUi(() => _ = OpenSettingsFromTrayAsync()),
            () => RunOnUi(ExitFromTray));

        if (created)
        {
            _trayService = service;
            return;
        }

        ShowError(
            "The system tray is unavailable: " +
            (service.Error ?? "the desktop did not accept a tray icon.") +
            " Closing ScreenCap will exit the app.");
        service.Dispose();
    }

    private static void RunOnUi(Action action) => Dispatcher.UIThread.Post(action);

    private void ShowFromTray() => RestoreWindow();

    private async Task OpenSettingsFromTrayAsync()
    {
        RestoreWindow();
        await Task.Yield();
        await OpenSettingsAsync();
    }

    private void ExitFromTray()
    {
        _exitRequested = true;
        _trayService?.Dispose();
        _trayService = null;
        Close();
    }

    private void OnClosing(object? sender, WindowClosingEventArgs e)
    {
        if (_exitRequested ||
            e.CloseReason is WindowCloseReason.ApplicationShutdown or WindowCloseReason.OSShutdown)
        {
            return;
        }

        if (_settings.MinimizeToTray && _trayService?.IsCreated == true)
        {
            e.Cancel = true;
            Hide();
        }
    }

    private void OnWindowPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property != WindowStateProperty ||
            WindowState != WindowState.Minimized ||
            !_settings.MinimizeToTray ||
            _trayService?.IsCreated != true)
        {
            return;
        }

        // Let the window manager finish its minimize request before hiding the
        // window; reacting inside the property change can deadlock the X11 event
        // loop on some WMs.
        DispatcherTimer.RunOnce(() =>
        {
            if (WindowState != WindowState.Minimized ||
                !_settings.MinimizeToTray ||
                _trayService?.IsCreated != true)
            {
                return;
            }

            WindowState = WindowState.Normal;
            Hide();
        }, TimeSpan.FromMilliseconds(120));
    }

    private void OnHotkeyPressed()
    {
        if (!_ready || _busy)
        {
            return;
        }

        var mode = _settings.HotkeyAction switch
        {
            HotkeyAction.FullScreen => CaptureMode.FullScreen,
            HotkeyAction.ActiveWindow => CaptureMode.ActiveWindow,
            _ => CaptureMode.Region
        };

        _ = StartCaptureAsync(mode);
    }

    private async void ScreenButton_Click(object? sender, RoutedEventArgs e) =>
        await StartCaptureAsync(CaptureMode.FullScreen);

    private async void RegionButton_Click(object? sender, RoutedEventArgs e) =>
        await StartCaptureAsync(CaptureMode.Region);

    private async void WindowButton_Click(object? sender, RoutedEventArgs e) =>
        await StartCaptureAsync(CaptureMode.ActiveWindow);

    private async Task StartCaptureAsync(CaptureMode mode)
    {
        if (!_ready || _engine is null || _busy)
        {
            return;
        }

        _busy = true;
        HideError();
        SetBusyState(true);

        var wasVisible = IsVisible;
        try
        {
            if (wasVisible)
            {
                Hide();
                await Task.Delay(mode == CaptureMode.ActiveWindow ? 250 : 150);
            }

            var delaySeconds = SelectedDelay;
            CaptureFrame frame;
            if (mode == CaptureMode.ActiveWindow)
            {
                ActiveWindowFrameTracker? tracker = null;
                if (delaySeconds > 0)
                {
                    tracker = new ActiveWindowFrameTracker(
                        _engine,
                        Screens.Primary?.Scaling ?? 1.0);
                    tracker.Start();
                }

                try
                {
                    // Resolve the active window after the countdown so the user can
                    // change focus while the timer runs.
                    if (!await RunCountdownAsync(delaySeconds, activateForKeyboard: false))
                    {
                        return;
                    }

                    if (tracker is not null)
                    {
                        tracker.Stop();
                        tracker.Dispose();
                        tracker = null;
                    }

                    await Task.Delay(150);
                    frame = await Task.Run(() =>
                    {
                        var bounds = _engine.GetActiveWindowBounds();
                        return _engine.CaptureRegion(bounds);
                    });
                }
                finally
                {
                    tracker?.Dispose();
                }
            }
            else if (mode == CaptureMode.Region && delaySeconds > 0)
            {
                // Freeze only for showing the selector. The countdown runs while
                // the user selects, and the selected area is captured live after
                // the countdown expires.
                await Task.Delay(150);
                var preview = await Task.Run(() => _engine.CaptureFullScreen());
                var selected = await SelectRegionAsync(preview, delaySeconds);
                if (selected is null)
                {
                    return;
                }

                // The full-screen selector closes as soon as the region is chosen,
                // leaving a thin frame around the selection and the live desktop
                // interactive (context menus included) for the rest of the countdown.
                await Task.Delay(150);
                using var selectionFrame = new SelectionFrame(
                    selected.Bounds,
                    Screens.Primary?.Scaling ?? 1.0);
                selectionFrame.Show();

                if (selected.RemainingSeconds > 0)
                {
                    if (!await RunCountdownAsync(selected.RemainingSeconds, activateForKeyboard: false))
                    {
                        return;
                    }

                    await Task.Delay(150);
                }

                selectionFrame.Hide();
                await Task.Delay(150);
                frame = await Task.Run(() => _engine.CaptureRegion(selected.Bounds));
            }
            else
            {
                SelectionFrame? screenFrame = null;
                if (mode == CaptureMode.FullScreen && delaySeconds > 0)
                {
                    var screenBounds = await Task.Run(() => _engine.GetScreenBounds());
                    screenFrame = new SelectionFrame(
                        screenBounds,
                        Screens.Primary?.Scaling ?? 1.0);
                    screenFrame.Show();
                }

                try
                {
                    if (!await RunCountdownAsync(delaySeconds))
                    {
                        return;
                    }

                    await Task.Delay(150);
                    if (screenFrame is not null)
                    {
                        screenFrame.Hide();
                        await Task.Delay(150);
                    }

                    var full = await Task.Run(() => _engine.CaptureFullScreen());

                    if (mode == CaptureMode.Region)
                    {
                        var selected = await SelectRegionAsync(full);
                        if (selected is null)
                        {
                            return;
                        }

                        frame = full.Crop(selected.Bounds);
                    }
                    else
                    {
                        frame = full;
                    }
                }
                finally
                {
                    screenFrame?.Dispose();
                }
            }

            SetPreview(frame);
            if (_settings.AutoSave)
            {
                SaveToDefault();
            }
        }
        catch (X11Exception ex)
        {
            ShowError(ex.Message);
            SetStatus("Capture failed.", error: true);
        }
        catch (Exception ex)
        {
            ShowError("Capture failed: " + ex.Message);
            SetStatus("Capture failed.", error: true);
        }
        finally
        {
            _busy = false;
            SetBusyState(false);
            if (!_closed)
            {
                RestoreWindow();
            }
        }
    }

    private async Task<RegionSelection?> SelectRegionAsync(CaptureFrame frame, int countdownSeconds = 0)
    {
        var overlay = new RegionOverlayWindow(
            frame,
            new ScreenRect(frame.OriginX, frame.OriginY, frame.Width, frame.Height),
            Screens.Primary?.Scaling ?? 1.0,
            countdownSeconds);

        var completion = overlay.WaitForSelectionAsync();
        overlay.Show();
        overlay.Activate();
        overlay.Focus();

        return await completion;
    }

    private async Task<bool> RunCountdownAsync(int seconds, bool activateForKeyboard = true)
    {
        if (seconds <= 0)
        {
            return true;
        }

        var countdown = new CountdownWindow();
        return await countdown.RunAsync(seconds, activateForKeyboard);
    }

    private void SetPreview(CaptureFrame frame)
    {
        _frame = frame;
        _currentPath = null;
        PathText.Text = string.Empty;

        _bitmap?.Dispose();
        _bitmap = BitmapFactory.Create(frame);
        PreviewImage.Source = _bitmap;
        PreviewPlaceholder.IsVisible = false;

        SetPreviewActions(true);
        SetStatus($"Captured {frame.Width} × {frame.Height}. Choose Save or Copy.");
    }

    private void SaveToDefault()
    {
        if (_bitmap is null || _frame is null)
        {
            return;
        }

        try
        {
            Directory.CreateDirectory(_settings.SaveDirectory);
            var path = CaptureFileNamer.CreatePath(_settings.SaveDirectory);
            _bitmap.Save(path, PngBitmapEncoderOptions.Default);
            _currentPath = path;
            PathText.Text = path;
            SetStatus("Saved to " + path);
        }
        catch (Exception ex)
        {
            ShowError("Could not save the screenshot: " + ex.Message);
        }
    }

    private void SaveButton_Click(object? sender, RoutedEventArgs e)
    {
        if (_bitmap is null)
        {
            return;
        }

        if (_currentPath is null)
        {
            SaveToDefault();
            return;
        }

        try
        {
            _bitmap.Save(_currentPath, PngBitmapEncoderOptions.Default);
            SetStatus("Saved to " + _currentPath);
        }
        catch (Exception ex)
        {
            ShowError("Could not save the screenshot: " + ex.Message);
        }
    }

    private async void SaveAsButton_Click(object? sender, RoutedEventArgs e)
    {
        if (_bitmap is null || _frame is null)
        {
            return;
        }

        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Save screenshot",
            SuggestedFileName = _currentPath is null
                ? $"ScreenCap_{DateTime.Now:yyyyMMdd_HHmmss}.png"
                : Path.GetFileName(_currentPath),
            DefaultExtension = "png",
            FileTypeChoices = new[]
            {
                new FilePickerFileType("PNG image")
                {
                    Patterns = new[] { "*.png" }
                }
            }
        });

        if (file is null)
        {
            return;
        }

        try
        {
            var path = file.Path.LocalPath;
            _bitmap.Save(path, PngBitmapEncoderOptions.Default);
            _currentPath = path;
            PathText.Text = path;
            SetStatus("Saved to " + path);
        }
        catch (Exception ex)
        {
            ShowError("Could not save the screenshot: " + ex.Message);
        }
    }

    private async void CopyButton_Click(object? sender, RoutedEventArgs e)
    {
        if (_bitmap is null)
        {
            return;
        }

        try
        {
            var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
            if (clipboard is null)
            {
                ShowError("The system clipboard is not available.");
                return;
            }

            await ClipboardExtensions.SetBitmapAsync(clipboard, _bitmap);
            SetStatus("Copied the screenshot to the clipboard.");
        }
        catch (Exception ex)
        {
            ShowError("Could not copy the screenshot: " + ex.Message);
        }
    }

    private void OpenFolderButton_Click(object? sender, RoutedEventArgs e)
    {
        try
        {
            Directory.CreateDirectory(_settings.SaveDirectory);
            Process.Start(new ProcessStartInfo
            {
                FileName = _settings.SaveDirectory,
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            ShowError("Could not open the save folder: " + ex.Message);
        }
    }

    private async void SettingsButton_Click(object? sender, RoutedEventArgs e) =>
        await OpenSettingsAsync();

    private bool _settingsOpen;

    private async Task OpenSettingsAsync()
    {
        if (_settingsOpen)
        {
            return;
        }

        _settingsOpen = true;
        try
        {
            var dialog = new SettingsWindow(_settings);
            var result = await dialog.ShowDialog<AppSettings?>(this);
            if (result is null)
            {
                return;
            }

            var hotkeyChanged = !string.Equals(result.Hotkey, _settings.Hotkey, StringComparison.OrdinalIgnoreCase);
            if (hotkeyChanged)
            {
                if (_hotkeyService is null)
                {
                    ShowError("The hotkey service is not available.");
                    return;
                }

                if (!_hotkeyService.TryChange(result.Hotkey, out var hotkeyError))
                {
                    ShowError("The hotkey could not be changed. " + hotkeyError);
                    return;
                }
            }

            _settings = result;
            try
            {
                _settingsStore.Save(_settings);
            }
            catch (Exception ex)
            {
                ShowError("The settings could not be saved: " + ex.Message);
            }

            ApplyTraySetting();
            DelayCombo.SelectedIndex = DelayToIndex(_settings.DelaySeconds);
            UpdateHotkeyLabel();
            SetStatus("Settings saved.");
        }
        finally
        {
            _settingsOpen = false;
        }
    }

    private void OnClosed(object? sender, EventArgs e)
    {
        _closed = true;
        _trayService?.Dispose();
        _trayService = null;
        _hotkeyService?.Dispose();
        _hotkeyService = null;
        _bitmap?.Dispose();
        _bitmap = null;
    }

    private int SelectedDelay => DelayCombo.SelectedIndex switch
    {
        1 => 3,
        2 => 5,
        3 => 10,
        _ => 0
    };

    private void SetBusyState(bool busy)
    {
        BusyBar.IsVisible = busy;
        SettingsButton.IsEnabled = !busy;
        ScreenButton.IsEnabled = !busy && _ready;
        RegionButton.IsEnabled = !busy && _ready;
        WindowButton.IsEnabled = !busy && _ready;
        SetPreviewActions(!busy && _frame is not null);
    }

    private void SetReadyState(bool ready)
    {
        _ready = ready;
        ScreenButton.IsEnabled = ready && !_busy;
        RegionButton.IsEnabled = ready && !_busy;
        WindowButton.IsEnabled = ready && !_busy;
    }

    private void SetPreviewActions(bool enabled)
    {
        SaveButton.IsEnabled = enabled;
        SaveAsButton.IsEnabled = enabled;
        CopyButton.IsEnabled = enabled;
    }

    private void RestoreWindow()
    {
        if (WindowState == WindowState.Minimized)
        {
            WindowState = WindowState.Normal;
        }

        if (!IsVisible)
        {
            Show();
        }

        Activate();
    }

    private void UpdateHotkeyLabel()
    {
        var current = _hotkeyService?.Current;
        HotkeyStatusText.Text = current is null ? "Hotkey: unavailable" : $"Hotkey: {current}";
        HotkeyStatusText.Foreground = Avalonia.Media.Brush.Parse(current is null ? "#E5A34A" : "#98A1B0");
        _trayService?.SetToolTip(current is null ? "ScreenCap" : $"ScreenCap — {current}");
    }

    private void SetStatus(string message, bool error = false)
    {
        StatusText.Text = message;
        StatusText.Foreground = Avalonia.Media.Brush.Parse(error ? "#FF8A95" : "#D7DBE3");
    }

    private void ShowError(string message)
    {
        ErrorText.Text = message;
        ErrorBanner.IsVisible = true;
    }

    private void HideError()
    {
        ErrorBanner.IsVisible = false;
    }

    private void ShowFatal(string message)
    {
        _ready = false;
        ScreenInfoText.Text = "X11 capture unavailable";
        SetReadyState(false);
        ShowError(message);
        SetStatus("Screen capture is unavailable.", error: true);
    }

    private static bool IsWaylandSession() =>
        string.Equals(Environment.GetEnvironmentVariable("XDG_SESSION_TYPE"), "wayland",
            StringComparison.OrdinalIgnoreCase);

    private static int DelayToIndex(int seconds) => seconds switch
    {
        3 => 1,
        5 => 2,
        10 => 3,
        _ => 0
    };
}
