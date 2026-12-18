using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using ScreenCap.Core;

namespace ScreenCap.App.Views;

public partial class SettingsWindow : Window
{
    private AppSettings _working;

    public SettingsWindow(AppSettings settings)
    {
        InitializeComponent();
        _working = settings.Clone();

        SaveDirectoryBox.Text = _working.SaveDirectory;
        HotkeyBox.Text = _working.Hotkey;
        HotkeyActionCombo.SelectedIndex = (int)_working.HotkeyAction;
        DelayCombo.SelectedIndex = DelayToIndex(_working.DelaySeconds);
        AutoSaveCheck.IsChecked = _working.AutoSave;
        MinimizeToTrayCheck.IsChecked = _working.MinimizeToTray;
        WaylandCaptureCombo.SelectedIndex = _working.WaylandCapture switch
        {
            WaylandCaptureMode.Portal => 1,
            WaylandCaptureMode.Cinnamon => 2,
            _ => 0
        };
        VersionText.Text = $"ScreenCap {AppVersion.Display}";
    }

    private async void OnBrowseClick(object? sender, RoutedEventArgs e)
    {
        var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "Choose the screenshot folder",
            AllowMultiple = false
        });

        if (folders.Count > 0)
        {
            var path = folders[0].Path.LocalPath;
            if (!string.IsNullOrWhiteSpace(path))
            {
                SaveDirectoryBox.Text = path;
            }
        }
    }

    private void OnSaveClick(object? sender, RoutedEventArgs e)
    {
        var saveDirectory = SaveDirectoryBox.Text?.Trim();
        if (string.IsNullOrWhiteSpace(saveDirectory))
        {
            ShowError("Choose a folder for saved screenshots.");
            return;
        }

        if (!HotkeySpec.TryParse(HotkeyBox.Text, out var hotkey, out var hotkeyError))
        {
            ShowError(hotkeyError);
            return;
        }

        ErrorText.IsVisible = false;
        var result = _working.Clone();
        result.SaveDirectory = saveDirectory;
        result.Hotkey = hotkey!.ToString();
        result.HotkeyAction = HotkeyActionCombo.SelectedIndex switch
        {
            1 => HotkeyAction.FullScreen,
            2 => HotkeyAction.ActiveWindow,
            _ => HotkeyAction.Region
        };
        result.DelaySeconds = IndexToDelay(DelayCombo.SelectedIndex);
        result.AutoSave = AutoSaveCheck.IsChecked == true;
        result.MinimizeToTray = MinimizeToTrayCheck.IsChecked == true;
        result.WaylandCapture = WaylandCaptureCombo.SelectedIndex switch
        {
            1 => WaylandCaptureMode.Portal,
            2 => WaylandCaptureMode.Cinnamon,
            _ => WaylandCaptureMode.Automatic
        };

        Close(result);
    }

    private void OnCancelClick(object? sender, RoutedEventArgs e)
    {
        Close(null);
    }

    private void ShowError(string message)
    {
        ErrorText.Text = message;
        ErrorText.IsVisible = true;
    }

    private static int DelayToIndex(int seconds) => seconds switch
    {
        3 => 1,
        5 => 2,
        10 => 3,
        _ => 0
    };

    private static int IndexToDelay(int index) => index switch
    {
        1 => 3,
        2 => 5,
        3 => 10,
        _ => 0
    };
}
