namespace ScreenCap.Core;

/// <summary>
/// Result of registering or changing a global hotkey.
/// </summary>
/// <param name="Success">True when the shortcut was registered.</param>
/// <param name="Error">A user-facing reason when registration failed.</param>
/// <param name="Unsupported">
/// True when the desktop has no mechanism for global shortcuts at all (for
/// example a Wayland desktop without the GlobalShortcuts portal). The UI can
/// present this as a limitation rather than an error.
/// </param>
public sealed record HotkeyRegistrationResult(bool Success, string? Error = null, bool Unsupported = false)
{
    public static HotkeyRegistrationResult Ok() => new(true);

    public static HotkeyRegistrationResult Failed(string error) => new(false, error);

    public static HotkeyRegistrationResult NotSupported(string error) =>
        new(false, error, Unsupported: true);
}

/// <summary>
/// A global hotkey service. Implementations raise <see cref="Pressed"/> on the
/// UI thread that created them.
/// </summary>
public interface IHotkeyService : IDisposable
{
    event Action? Pressed;

    HotkeySpec? Current { get; }

    Task<HotkeyRegistrationResult> RegisterAsync(string text, CancellationToken cancellationToken = default);

    Task<HotkeyRegistrationResult> ChangeAsync(string text, CancellationToken cancellationToken = default);
}
