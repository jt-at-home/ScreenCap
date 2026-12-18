using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ScreenCap.Core;

public sealed class SettingsStore
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters =
        {
            new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false)
        }
    };

    public SettingsStore(string? path = null)
    {
        Path = path ?? GetDefaultConfigPath();
    }

    public string Path { get; }

    public static string GetDefaultConfigPath()
    {
        var configHome = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME");
        if (string.IsNullOrWhiteSpace(configHome))
        {
            configHome = System.IO.Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                ".config");
        }

        return System.IO.Path.Combine(configHome, "ScreenCap", "settings.json");
    }

    public AppSettings Load(out string? warning)
    {
        warning = null;

        if (!File.Exists(Path))
        {
            return AppSettings.CreateDefault();
        }

        try
        {
            var json = File.ReadAllText(Path);
            var settings = JsonSerializer.Deserialize<AppSettings>(json, SerializerOptions)
                           ?? AppSettings.CreateDefault();

            // Settings written before Automatic existed stored the old Portal
            // default. On Cinnamon that path opened the desktop screenshot app
            // for region/window captures, so migrate it to Automatic. An
            // explicit Desktop portal choice saved by a newer build records
            // settingsVersion and keeps that choice.
            if (!HasSettingsVersion(json) &&
                settings.WaylandCapture == WaylandCaptureMode.Portal)
            {
                settings.WaylandCapture = WaylandCaptureMode.Automatic;
            }

            settings.Normalize();
            return settings;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            warning = $"Settings could not be read ({ex.Message}). Defaults are in use.";
            TryBackupBadSettings();
            return AppSettings.CreateDefault();
        }
    }

    public void Save(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        settings.Normalize();

        var directory = System.IO.Path.GetDirectoryName(Path);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var temporaryPath = Path + ".tmp-" + Guid.NewGuid().ToString("N");
        try
        {
            File.WriteAllText(temporaryPath, JsonSerializer.Serialize(settings, SerializerOptions));
            File.Move(temporaryPath, Path, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporaryPath))
            {
                try
                {
                    File.Delete(temporaryPath);
                }
                catch
                {
                    // Best effort: the settings file itself was written or not.
                }
            }
        }
    }

    private static bool HasSettingsVersion(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.ValueKind == JsonValueKind.Object &&
               document.RootElement.EnumerateObject().Any(property =>
                   string.Equals(property.Name, "settingsVersion", StringComparison.OrdinalIgnoreCase));
    }

    private void TryBackupBadSettings()
    {
        try
        {
            if (File.Exists(Path))
            {
                File.Move(Path, Path + ".bad", overwrite: true);
            }
        }
        catch
        {
            // A backup is best effort; loading defaults is the important part.
        }
    }
}
