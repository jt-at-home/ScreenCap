using Avalonia;
using ScreenCap.App.Services;

namespace ScreenCap.App;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        using var singleInstance = SingleInstanceGuard.TryAcquire();
        if (singleInstance is null)
        {
            // Another instance is already running. It has been asked to show
            // its window; this process must not start a second copy.
            return;
        }

        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();
}
