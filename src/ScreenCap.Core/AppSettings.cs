namespace ScreenCap.Core;

public enum HotkeyAction
{
    Region,
    FullScreen,
    ActiveWindow
}

public sealed class AppSettings
{
    public string SaveDirectory { get; set; } = DefaultSaveDirectory;

    public string Hotkey { get; set; } = HotkeySpec.Default;

    public HotkeyAction HotkeyAction { get; set; } = HotkeyAction.Region;

    public int DelaySeconds { get; set; }

    public bool AutoSave { get; set; }

    public bool MinimizeToTray { get; set; } = true;

    /// <summary>
    /// Region/window capture path on Wayland. Automatic uses the desktop portal
    /// when it supports target selection and Cinnamon's selector otherwise.
    /// </summary>
    public WaylandCaptureMode WaylandCapture { get; set; } = WaylandCaptureMode.Automatic;

    /// <summary>
    /// Version of the persisted settings model. Older files are migrated when
    /// they are loaded; see <see cref="Normalize"/>.
    /// </summary>
    public int SettingsVersion { get; set; }

    public const int CurrentSettingsVersion = 1;

    public static string DefaultSaveDirectory
    {
        get
        {
            string pictures;
            try
            {
                pictures = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
            }
            catch
            {
                pictures = string.Empty;
            }

            if (string.IsNullOrWhiteSpace(pictures))
            {
                var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                pictures = Path.Combine(home, "Pictures");
            }

            return Path.Combine(pictures, "ScreenCap");
        }
    }

    public static AppSettings CreateDefault() => new()
    {
        SettingsVersion = CurrentSettingsVersion
    };

    public AppSettings Clone() => new()
    {
        SaveDirectory = SaveDirectory,
        Hotkey = Hotkey,
        HotkeyAction = HotkeyAction,
        DelaySeconds = DelaySeconds,
        AutoSave = AutoSave,
        MinimizeToTray = MinimizeToTray,
        WaylandCapture = WaylandCapture,
        SettingsVersion = SettingsVersion
    };

    public void Normalize()
    {
        if (string.IsNullOrWhiteSpace(SaveDirectory))
        {
            SaveDirectory = DefaultSaveDirectory;
        }

        if (!HotkeySpec.TryParse(Hotkey, out _, out _))
        {
            Hotkey = HotkeySpec.Default;
        }

        if (!Enum.IsDefined(HotkeyAction))
        {
            HotkeyAction = HotkeyAction.Region;
        }

        if (DelaySeconds is not (0 or 3 or 5 or 10))
        {
            DelaySeconds = 0;
        }

        if (!Enum.IsDefined(WaylandCapture))
        {
            WaylandCapture = WaylandCaptureMode.Automatic;
        }

        if (SettingsVersion < CurrentSettingsVersion)
        {
            // Migrations that depend on the on-disk JSON shape are applied by
            // SettingsStore.Load. This stamps the in-memory model so a save
            // records the current version.
            SettingsVersion = CurrentSettingsVersion;
        }
    }
}
