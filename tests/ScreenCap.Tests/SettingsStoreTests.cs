using ScreenCap.Core;

namespace ScreenCap.Tests;

public sealed class SettingsStoreTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "screencap-tests-" + Guid.NewGuid().ToString("N"));

    [Fact]
    public void Round_trips_settings()
    {
        Directory.CreateDirectory(_directory);
        var store = new SettingsStore(Path.Combine(_directory, "settings.json"));
        var settings = new AppSettings
        {
            SaveDirectory = Path.Combine(_directory, "images"),
            Hotkey = "Super+Print",
            HotkeyAction = HotkeyAction.ActiveWindow,
            DelaySeconds = 5,
            AutoSave = true,
            MinimizeToTray = false,
            WaylandCapture = WaylandCaptureMode.Cinnamon
        };

        store.Save(settings);
        var loaded = store.Load(out var warning);

        Assert.Null(warning);
        Assert.Equal(settings.SaveDirectory, loaded.SaveDirectory);
        Assert.Equal("Super+Print", loaded.Hotkey);
        Assert.Equal(HotkeyAction.ActiveWindow, loaded.HotkeyAction);
        Assert.Equal(5, loaded.DelaySeconds);
        Assert.True(loaded.AutoSave);
        Assert.False(loaded.MinimizeToTray);
        Assert.Equal(WaylandCaptureMode.Cinnamon, loaded.WaylandCapture);
    }

    [Fact]
    public void Defaults_wayland_capture_to_automatic()
    {
        Assert.Equal(WaylandCaptureMode.Automatic, new AppSettings().WaylandCapture);
    }

    [Fact]
    public void Old_settings_without_the_wayland_capture_field_use_automatic()
    {
        Directory.CreateDirectory(_directory);
        var path = Path.Combine(_directory, "settings.json");
        File.WriteAllText(path, """
            {
              "saveDirectory": "/tmp/images",
              "hotkey": "Ctrl+Shift+S",
              "hotkeyAction": "region",
              "delaySeconds": 0,
              "autoSave": false,
              "minimizeToTray": true
            }
            """);
        var store = new SettingsStore(path);

        var loaded = store.Load(out var warning);

        Assert.Null(warning);
        Assert.Equal(WaylandCaptureMode.Automatic, loaded.WaylandCapture);
    }

    [Fact]
    public void Old_portal_default_migrates_to_automatic()
    {
        Directory.CreateDirectory(_directory);
        var path = Path.Combine(_directory, "settings.json");
        File.WriteAllText(path, """
            {
              "saveDirectory": "/tmp/images",
              "hotkey": "Ctrl+Shift+S",
              "hotkeyAction": "region",
              "delaySeconds": 0,
              "autoSave": false,
              "minimizeToTray": true,
              "waylandCapture": "portal"
            }
            """);
        var store = new SettingsStore(path);

        var loaded = store.Load(out var warning);

        Assert.Null(warning);
        Assert.Equal(WaylandCaptureMode.Automatic, loaded.WaylandCapture);
        Assert.Equal(AppSettings.CurrentSettingsVersion, loaded.SettingsVersion);
    }

    [Fact]
    public void An_explicit_portal_choice_round_trips()
    {
        Directory.CreateDirectory(_directory);
        var store = new SettingsStore(Path.Combine(_directory, "settings.json"));

        store.Save(new AppSettings { WaylandCapture = WaylandCaptureMode.Portal });
        var loaded = store.Load(out _);

        Assert.Equal(WaylandCaptureMode.Portal, loaded.WaylandCapture);
    }

    [Fact]
    public void An_explicit_portal_choice_with_the_current_settings_version_is_kept()
    {
        Directory.CreateDirectory(_directory);
        var path = Path.Combine(_directory, "settings.json");
        File.WriteAllText(path, """
            {
              "settingsVersion": 1,
              "waylandCapture": "portal"
            }
            """);
        var store = new SettingsStore(path);

        var loaded = store.Load(out _);

        Assert.Equal(WaylandCaptureMode.Portal, loaded.WaylandCapture);
    }

    [Fact]
    public void Corrupt_settings_fall_back_to_defaults_and_are_backed_up()
    {
        Directory.CreateDirectory(_directory);
        var path = Path.Combine(_directory, "settings.json");
        File.WriteAllText(path, "{not json");
        var store = new SettingsStore(path);

        var loaded = store.Load(out var warning);

        Assert.NotNull(warning);
        Assert.Equal(HotkeySpec.Default, loaded.Hotkey);
        Assert.False(File.Exists(path));
        Assert.True(File.Exists(path + ".bad"));
    }

    [Fact]
    public void Minimizes_to_tray_by_default()
    {
        Assert.True(new AppSettings().MinimizeToTray);
    }

    [Fact]
    public void Normalizes_invalid_values()
    {
        var settings = new AppSettings
        {
            SaveDirectory = " ",
            Hotkey = "Not A Hotkey",
            DelaySeconds = 7
        };

        settings.Normalize();

        Assert.Equal(AppSettings.DefaultSaveDirectory, settings.SaveDirectory);
        Assert.Equal(HotkeySpec.Default, settings.Hotkey);
        Assert.Equal(0, settings.DelaySeconds);
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_directory))
            {
                Directory.Delete(_directory, recursive: true);
            }
        }
        catch
        {
            // Test cleanup is best effort.
        }
    }
}
