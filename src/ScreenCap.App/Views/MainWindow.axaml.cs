using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using ScreenCap.App.Annotations;
using ScreenCap.App.Services;
using ScreenCap.Core;
using ScreenCap.Core.Annotations;
using ScreenCap.Portal;
using ScreenCap.X11;

namespace ScreenCap.App.Views;

public partial class MainWindow : Window
{
    private readonly SettingsStore _settingsStore;
    private AppSettings _settings;
    private readonly string? _startupWarning;

    private ICaptureBackend? _capture;
    private IX11CaptureBackend? _direct;
    private IDesktopCaptureBackend? _desktop;
    private IHotkeyService? _hotkeyService;
    private TrayService? _trayService;
    private WriteableBitmap? _bitmap;
    private RenderTargetBitmap? _clipboardBitmap;
    private CaptureFrame? _frame;
    private string? _currentPath;
    private bool _busy;
    private bool _ready;
    private bool _initializing;
    private bool _closed;
    private bool _exitRequested;
    private bool _hotkeyUnsupported;
    private AnnotationColor _annotationColor = AnnotationColor.Red;
    private ImagePoint? _pendingTextPoint;
    private AnnotationColor _pendingTextColor = AnnotationColor.Red;
    private double _pendingTextImageFontSize = 24;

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
        KeyDown += OnMainWindowKeyDown;
        AnnotationEditor.AnnotationsChanged += OnAnnotationsChanged;
        AnnotationEditor.TextRequested += OnAnnotationTextRequested;
        AnnotationSizeCombo.SelectionChanged += OnAnnotationSizeChanged;
        UpdateAnnotationControls();
        UpdateAnnotationSize();
    }

    private async void OnOpened(object? sender, EventArgs e)
    {
        SingleInstanceGuard.Current?.SetActivationHandler(RestoreWindow);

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
        try
        {
            var backend = await CaptureBackendFactory.CreateAsync(_settings.WaylandCapture);
            _capture = backend;
            _direct = backend as IX11CaptureBackend;
            _desktop = backend as IDesktopCaptureBackend;

            if (_direct is not null)
            {
                var bounds = await _direct.GetScreenBoundsAsync();
                ScreenInfoText.Text = $"X11 display • {bounds.Width} × {bounds.Height} pixels";
            }
            else
            {
                var waylandSession =
                    string.Equals(
                        Environment.GetEnvironmentVariable("XDG_SESSION_TYPE"),
                        "wayland",
                        StringComparison.OrdinalIgnoreCase) ||
                    !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("WAYLAND_DISPLAY"));

                var prefix = waylandSession ? "Wayland" : "Portal";
                ScreenInfoText.Text = backend is PortalCaptureBackend portal
                    ? $"{prefix} • xdg-desktop-portal v{portal.PortalVersion}"
                    : $"{prefix} • xdg-desktop-portal";
            }

            try
            {
                _hotkeyService = _desktop is not null
                    ? new PortalHotkeyService()
                    : new X11HotkeyService();
                AttachHotkeyService(_hotkeyService);

                var hotkey = await _hotkeyService.RegisterAsync(_settings.Hotkey);

                // Cinnamon Wayland does not implement the GlobalShortcuts
                // portal. Fall back to Cinnamon's own keybinding manager, which
                // is driven through org.Cinnamon.Eval.
                if (_desktop is not null &&
                    !hotkey.Success &&
                    hotkey.Unsupported &&
                    CinnamonHotkeyService.IsCinnamonSession)
                {
                    DetachHotkeyService(_hotkeyService);
                    _hotkeyService.Dispose();
                    _hotkeyService = new CinnamonHotkeyService();
                    AttachHotkeyService(_hotkeyService);
                    hotkey = await _hotkeyService.RegisterAsync(_settings.Hotkey);
                }

                _hotkeyUnsupported = hotkey.Unsupported;
                if (hotkey.Success)
                {
                    UpdateHotkeyLabel();
                }
                else
                {
                    HotkeyStatusText.Text = hotkey.Unsupported
                        ? "Hotkey unavailable on this desktop"
                        : "Hotkey unavailable";
                    HotkeyStatusText.Foreground = Avalonia.Media.Brush.Parse("#E5A34A");
                    _trayService?.SetToolTip("ScreenCap");

                    // A desktop without the GlobalShortcuts portal is a
                    // limitation, not a configuration error.
                    if (!hotkey.Unsupported)
                    {
                        ShowError("The global hotkey could not be registered. " + hotkey.Error);
                    }
                }
            }
            catch (Exception hotkeyException)
            {
                _hotkeyUnsupported = false;
                _hotkeyService?.Dispose();
                _hotkeyService = null;
                HotkeyStatusText.Text = "Hotkey unavailable";
                HotkeyStatusText.Foreground = Avalonia.Media.Brush.Parse("#E5A34A");
                _trayService?.SetToolTip("ScreenCap");
                ShowError("The global hotkey is unavailable: " + hotkeyException.Message);
            }

            _ready = true;
            SetReadyState(true);

            if (_desktop is not null)
            {
                UpdateWaylandTooltips();
                SetStatus(EffectiveWaylandCaptureMode == WaylandCaptureMode.Cinnamon
                    ? "Ready. Region and window captures use Cinnamon's screenshot interface."
                    : "Ready. Region and window captures use the desktop's screenshot dialog.");
            }
            else
            {
                SetStatus("Ready. Capture a screen, region, or the active window.");
            }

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

    private void AttachHotkeyService(IHotkeyService service) =>
        service.Pressed += OnHotkeyServicePressed;

    private void DetachHotkeyService(IHotkeyService service) =>
        service.Pressed -= OnHotkeyServicePressed;

    private void OnHotkeyServicePressed() => Dispatcher.UIThread.Post(OnHotkeyPressed);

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
        if (!_ready || _capture is null || _busy)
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
            if (_desktop is not null)
            {
                var captured = await CaptureThroughDesktopAsync(mode, delaySeconds);
                if (captured is null)
                {
                    SetStatus("Capture cancelled.");
                    return;
                }

                frame = captured;
            }
            else if (_direct is not null)
            {
                var direct = _direct;
                if (mode == CaptureMode.ActiveWindow)
                {
                    ActiveWindowFrameTracker? tracker = null;
                    if (delaySeconds > 0)
                    {
                        tracker = new ActiveWindowFrameTracker(
                            direct,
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
                        var bounds = await direct.GetActiveWindowBoundsAsync();
                        frame = await direct.CaptureRegionAsync(bounds);
                    }
                    finally
                    {
                        tracker?.Dispose();
                    }
                }
                else if (mode == CaptureMode.Region && delaySeconds > 0)
                {
                    // Freeze only for showing the selector. The delay starts
                    // after the user finishes selecting, so the region is
                    // captured on the live screen when the countdown ends.
                    await Task.Delay(150);
                    var preview = await direct.CaptureFullScreenAsync();
                    var selection = await SelectRegionAsync(preview);
                    if (selection is not ScreenRect bounds)
                    {
                        return;
                    }

                    // Outline the chosen area while the countdown runs, leaving
                    // the desktop interactive (context menus included).
                    await Task.Delay(150);
                    using var selectionFrame = new SelectionFrame(
                        bounds,
                        Screens.Primary?.Scaling ?? 1.0);
                    selectionFrame.Show();

                    if (!await RunCountdownAsync(delaySeconds, activateForKeyboard: false))
                    {
                        return;
                    }

                    await Task.Delay(150);
                    selectionFrame.Hide();
                    await Task.Delay(150);
                    frame = await direct.CaptureRegionAsync(bounds);
                }
                else
                {
                    SelectionFrame? screenFrame = null;
                    if (mode == CaptureMode.FullScreen && delaySeconds > 0)
                    {
                        var screenBounds = await direct.GetScreenBoundsAsync();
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

                        var full = await direct.CaptureFullScreenAsync();

                        if (mode == CaptureMode.Region)
                        {
                            var selected = await SelectRegionAsync(full);
                            if (selected is not ScreenRect bounds)
                            {
                                return;
                            }

                            frame = full.Crop(bounds);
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
            }
            else
            {
                throw new InvalidOperationException("No capture backend is available.");
            }

            SetPreview(frame);
            if (_settings.AutoSave)
            {
                SaveToDefault();
            }
        }
        catch (CaptureException ex)
        {
            if (ex.IsCancelled)
            {
                SetStatus("Capture cancelled.");
            }
            else
            {
                ShowError(ex.Message);
                SetStatus("Capture failed.", error: true);
            }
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

    /// <summary>
    /// Wayland capture. With the Cinnamon capture override, the region selector
    /// opens first, the countdown then runs, and the selected area is captured
    /// when it ends. The portal path runs the countdown before the chooser
    /// because the portal captures when the user finishes selecting.
    /// </summary>
    private async Task<CaptureFrame?> CaptureThroughDesktopAsync(CaptureMode mode, int delaySeconds)
    {
        var desktop = _desktop!;

        // Give the compositor time to finish hiding ScreenCap before the portal
        // takes its snapshot or opens its dialog.
        await Task.Delay(150);

        if (mode == CaptureMode.Region &&
            desktop is PortalCaptureBackend { SupportsDeferredRegionSelection: true } portalBackend)
        {
            // Show the desktop's selector first. The countdown starts only after
            // the user has chosen an area, then that area is captured live.
            var selection = await portalBackend.SelectRegionAsync();
            if (selection is null)
            {
                return null;
            }

            using var selectionFrame = delaySeconds > 0
                ? new SelectionFrame(selection.Value, Screens.Primary?.Scaling ?? 1.0)
                : null;
            selectionFrame?.Show();

            if (!await RunCountdownAsync(delaySeconds, activateForKeyboard: false))
            {
                return null;
            }

            selectionFrame?.Hide();
            await Task.Delay(150);
            return await portalBackend.CaptureSelectedRegionAsync(selection.Value);
        }

        if (mode == CaptureMode.ActiveWindow &&
            delaySeconds > 0 &&
            desktop is PortalCaptureBackend { SupportsWindowOutline: true } windowBackend)
        {
            // Follow the focused window during the countdown and outline it, as
            // the X11 active-window tracker does.
            using var tracker = new ActiveWindowFrameTracker(
                () => windowBackend.GetFocusedWindowRectAsync(),
                Screens.Primary?.Scaling ?? 1.0);
            tracker.Start();

            if (!await RunCountdownAsync(delaySeconds, activateForKeyboard: false))
            {
                return null;
            }

            tracker.Stop();
            await Task.Delay(150);
            return await desktop.CaptureActiveWindowAsync();
        }

        if (!await RunCountdownAsync(delaySeconds))
        {
            return null;
        }

        await Task.Delay(150);

        return mode switch
        {
            CaptureMode.FullScreen => await desktop.CaptureFullScreenAsync(),
            CaptureMode.Region => await desktop.CaptureAreaAsync(),
            CaptureMode.ActiveWindow => await desktop.CaptureActiveWindowAsync(),
            _ => throw new ArgumentOutOfRangeException(nameof(mode))
        };
    }

    private async Task<ScreenRect?> SelectRegionAsync(CaptureFrame frame)
    {
        var overlay = new RegionOverlayWindow(
            frame,
            new ScreenRect(frame.OriginX, frame.OriginY, frame.Width, frame.Height),
            Screens.Primary?.Scaling ?? 1.0);

        var completion = overlay.WaitForSelectionAsync();
        overlay.Show();
        overlay.Activate();
        overlay.Focus();

        return await completion;
    }

    private async Task<bool> RunCountdownAsync(
        int seconds,
        bool activateForKeyboard = true,
        CancellationToken cancellationToken = default)
    {
        if (seconds <= 0)
        {
            return true;
        }

        var countdown = new CountdownWindow();
        return await countdown.RunAsync(seconds, activateForKeyboard, cancellationToken);
    }

    private void SetPreview(CaptureFrame frame)
    {
        _frame = frame;
        _currentPath = null;
        PathText.Text = string.Empty;
        HideAnnotationText();

        AnnotationEditor.SetImage(null);
        _bitmap?.Dispose();
        _bitmap = BitmapFactory.Create(frame);
        AnnotationEditor.SetImage(_bitmap);
        AnnotationEditor.ActiveColor = _annotationColor;
        AnnotationToolbar.IsVisible = true;
        PreviewPlaceholder.IsVisible = false;

        UpdateAnnotationControls();
        SetPreviewActions(true);
        SetStatus($"Captured {frame.Width} × {frame.Height}. Choose Save or Copy.");
    }

    private void AnnotationTool_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is not ToggleButton button ||
            button.Tag is not string tag ||
            !Enum.TryParse<AnnotationKind>(tag, out var tool))
        {
            return;
        }

        AnnotationEditor.ActiveTool = tool;
        UpdateToolButtons();
    }

    private void AnnotationColor_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button button ||
            button.Tag is not string tag ||
            !Enum.TryParse<AnnotationColor>(tag, out var color))
        {
            return;
        }

        _annotationColor = color;
        AnnotationEditor.ActiveColor = color;
        UpdateColorButtons();
    }

    private void AnnotationUndoButton_Click(object? sender, RoutedEventArgs e)
    {
        CommitAnnotationText();
        AnnotationEditor.Undo();
    }

    private void AnnotationClearButton_Click(object? sender, RoutedEventArgs e)
    {
        CommitAnnotationText();
        AnnotationEditor.Clear();
    }

    private void OnAnnotationSizeChanged(object? sender, SelectionChangedEventArgs e) =>
        UpdateAnnotationSize();

    private void UpdateAnnotationSize()
    {
        var index = AnnotationSizeCombo.SelectedIndex;
        AnnotationEditor.TextSizeScale = index switch
        {
            0 => 0.6,
            1 => 0.8,
            3 => 1.35,
            4 => 1.7,
            _ => 1.0
        };
        AnnotationEditor.StrokeSizeScale = index switch
        {
            0 => 0.4,
            1 => 0.6,
            3 => 2.0,
            4 => 3.2,
            _ => 1.0
        };
    }

    private void UpdateAnnotationControls()
    {
        var canAnnotate = _frame is not null && !_busy;
        AnnotationToolbar.IsEnabled = canAnnotate;
        AnnotationUndoButton.IsEnabled = canAnnotate && AnnotationEditor.CanUndo;
        AnnotationClearButton.IsEnabled = canAnnotate && AnnotationEditor.HasAnnotations;
        UpdateToolButtons();
        UpdateColorButtons();
    }

    private void UpdateToolButtons()
    {
        var tool = AnnotationEditor.ActiveTool;
        BoxToolButton.IsChecked = tool == AnnotationKind.Rectangle;
        EllipseToolButton.IsChecked = tool == AnnotationKind.Ellipse;
        LineToolButton.IsChecked = tool == AnnotationKind.Line;
        ArrowToolButton.IsChecked = tool == AnnotationKind.Arrow;
        TextToolButton.IsChecked = tool == AnnotationKind.Text;
    }

    private void UpdateColorButtons()
    {
        var buttons = new[]
        {
            (RedColorButton, AnnotationColor.Red),
            (BlueColorButton, AnnotationColor.Blue),
            (GreenColorButton, AnnotationColor.Green),
            (WhiteColorButton, AnnotationColor.White),
            (BlackColorButton, AnnotationColor.Black)
        };

        var unselectedBorder = new SolidColorBrush(Color.Parse("#55FFFFFF"));
        foreach (var (button, color) in buttons)
        {
            var selected = color == _annotationColor;
            button.BorderBrush = selected ? Brushes.White : unselectedBorder;
            button.BorderThickness = new Thickness(selected ? 3 : 1);
        }
    }

    private void OnAnnotationsChanged(object? sender, EventArgs e)
    {
        UpdateAnnotationControls();

        if (_frame is null)
        {
            return;
        }

        SetStatus(AnnotationEditor.HasAnnotations
            ? "Annotated. Save or Copy to keep the annotations."
            : $"Captured {_frame.Width} × {_frame.Height}. Choose Save or Copy.");
    }

    private void OnAnnotationTextRequested(object? sender, AnnotationTextRequestedEventArgs e)
    {
        if (_frame is null || _bitmap is null)
        {
            return;
        }

        CommitAnnotationText();

        _pendingTextPoint = e.ImagePoint;
        _pendingTextColor = _annotationColor;
        _pendingTextImageFontSize = e.ImageFontSize;

        var color = AnnotationRenderer.ToColor(_pendingTextColor);
        AnnotationTextBox.Foreground = new SolidColorBrush(color);
        AnnotationTextBox.BorderBrush = new SolidColorBrush(color);
        AnnotationTextBox.Background = new SolidColorBrush(
            _pendingTextColor == AnnotationColor.Black
                ? Color.FromArgb(245, 255, 255, 255)
                : Color.FromArgb(238, 17, 19, 24));
        AnnotationTextBox.FontSize = Math.Clamp(e.PreviewFontSize, 12, 56);
        AnnotationTextBox.Text = string.Empty;

        var left = Math.Clamp(e.ViewPoint.X, 0, Math.Max(0, AnnotationEditor.Bounds.Width - 300));
        var top = Math.Clamp(e.ViewPoint.Y, 0, Math.Max(0, AnnotationEditor.Bounds.Height - 40));
        Canvas.SetLeft(AnnotationTextBox, left);
        Canvas.SetTop(AnnotationTextBox, top);

        AnnotationTextLayer.IsHitTestVisible = true;
        AnnotationTextBox.IsVisible = true;
        AnnotationTextBox.Focus();
    }

    private void AnnotationTextBox_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            CommitAnnotationText();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            HideAnnotationText();
            e.Handled = true;
        }
    }

    private void AnnotationTextBox_LostFocus(object? sender, RoutedEventArgs e)
    {
        CommitAnnotationText();
    }

    private void CommitAnnotationText()
    {
        if (!AnnotationTextBox.IsVisible)
        {
            return;
        }

        var text = AnnotationTextBox.Text;
        var point = _pendingTextPoint;
        var color = _pendingTextColor;
        var fontSize = _pendingTextImageFontSize;
        HideAnnotationText();

        if (point is not null && !string.IsNullOrWhiteSpace(text))
        {
            AnnotationEditor.AddText(point.Value, text.Trim(), fontSize, color);
        }
    }

    private void HideAnnotationText()
    {
        AnnotationTextBox.IsVisible = false;
        AnnotationTextLayer.IsHitTestVisible = false;
        AnnotationTextBox.Text = string.Empty;
        _pendingTextPoint = null;
    }

    private void OnMainWindowKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Z &&
            e.KeyModifiers.HasFlag(KeyModifiers.Control) &&
            !AnnotationTextBox.IsVisible &&
            _frame is not null &&
            AnnotationEditor.CanUndo)
        {
            AnnotationEditor.Undo();
            e.Handled = true;
        }
    }

    private void SaveBitmap(string path)
    {
        CommitAnnotationText();
        if (_bitmap is null)
        {
            return;
        }

        if (AnnotationEditor.HasAnnotations)
        {
            using var composed = AnnotationExporter.Compose(_bitmap, AnnotationEditor.Annotations);
            composed.Save(path, PngBitmapEncoderOptions.Default);
        }
        else
        {
            _bitmap.Save(path, PngBitmapEncoderOptions.Default);
        }
    }

    private void ClearCaptureButton_Click(object? sender, RoutedEventArgs e) =>
        ClearCurrentCapture();

    private void ClearCurrentCapture()
    {
        if (_frame is null)
        {
            return;
        }

        _frame = null;
        _currentPath = null;
        PathText.Text = string.Empty;
        HideAnnotationText();
        AnnotationEditor.SetImage(null);

        _bitmap?.Dispose();
        _bitmap = null;

        AnnotationToolbar.IsVisible = false;
        PreviewPlaceholder.IsVisible = true;
        SetPreviewActions(false);
        HideError();
        SetStatus("Cleared the current capture. Capture the screen, a region, or the active window.");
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
            SaveBitmap(path);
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
            SaveBitmap(_currentPath);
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
            SaveBitmap(path);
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

            CommitAnnotationText();
            RenderTargetBitmap? composed = null;
            if (AnnotationEditor.HasAnnotations)
            {
                composed = AnnotationExporter.Compose(_bitmap, AnnotationEditor.Annotations);
            }

            Bitmap clipboardImage = composed is not null ? composed : _bitmap;
            try
            {
                await ClipboardExtensions.SetBitmapAsync(clipboard, clipboardImage);
            }
            catch
            {
                composed?.Dispose();
                throw;
            }

            // The X11 clipboard reads the bitmap after SetBitmapAsync returns.
            // Keep the composed bitmap alive until the next copy or app shutdown.
            var previous = _clipboardBitmap;
            _clipboardBitmap = composed;
            previous?.Dispose();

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

                var hotkeyResult = await _hotkeyService.ChangeAsync(result.Hotkey);
                if (!hotkeyResult.Success && !hotkeyResult.Unsupported)
                {
                    ShowError("The hotkey could not be changed. " + hotkeyResult.Error);
                    return;
                }

                _hotkeyUnsupported = hotkeyResult.Unsupported;
            }

            _settings = result;
            if (_capture is PortalCaptureBackend portalBackend)
            {
                portalBackend.RegionCaptureMode = _settings.WaylandCapture;
                UpdateWaylandTooltips();
            }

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
        (_capture as IDisposable)?.Dispose();
        _capture = null;
        _direct = null;
        _desktop = null;
        AnnotationEditor.AnnotationsChanged -= OnAnnotationsChanged;
        AnnotationEditor.TextRequested -= OnAnnotationTextRequested;
        HideAnnotationText();
        AnnotationEditor.SetImage(null);
        _clipboardBitmap?.Dispose();
        _clipboardBitmap = null;
        _bitmap?.Dispose();
        _bitmap = null;
    }

    private WaylandCaptureMode EffectiveWaylandCaptureMode =>
        _capture is PortalCaptureBackend portal
            ? portal.EffectiveRegionCaptureMode
            : _settings.WaylandCapture;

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
        ClearCaptureButton.IsEnabled = enabled;
        AnnotationToolbar.IsEnabled = enabled;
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

    private void UpdateWaylandTooltips()
    {
        if (_desktop is null)
        {
            return;
        }

        var cinnamon = EffectiveWaylandCaptureMode == WaylandCaptureMode.Cinnamon;
        ToolTip.SetTip(
            RegionButton,
            cinnamon
                ? "Select an area with Cinnamon's screenshot selector"
                : "Select an area in the desktop's screenshot dialog");
        ToolTip.SetTip(
            WindowButton,
            cinnamon
                ? "Capture the focused window with Cinnamon's screenshot interface"
                : "Capture a window using the desktop's screenshot dialog");
    }

    private void UpdateHotkeyLabel()
    {
        var current = _hotkeyService?.Current;
        HotkeyStatusText.Text = current is null
            ? _hotkeyUnsupported
                ? "Hotkey unavailable on this desktop"
                : "Hotkey: unavailable"
            : $"Hotkey: {current}";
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
        ScreenInfoText.Text = "Screen capture unavailable";
        SetReadyState(false);
        ShowError(message);
        SetStatus("Screen capture is unavailable.", error: true);
    }

    private static int DelayToIndex(int seconds) => seconds switch
    {
        3 => 1,
        5 => 2,
        10 => 3,
        _ => 0
    };
}
