namespace ScreenCap.Core;

/// <summary>
/// The minimum contract shared by every capture backend.
/// </summary>
public interface ICaptureBackend
{
    /// <summary>
    /// Human-readable name of the backend, for status text such as "X11" or
    /// "Wayland (xdg-desktop-portal)".
    /// </summary>
    string DisplayName { get; }

    /// <summary>
    /// Captures the whole desktop.
    /// </summary>
    Task<CaptureFrame> CaptureFullScreenAsync(CancellationToken cancellationToken = default);
}

/// <summary>
/// Capabilities of a backend that reads the framebuffer directly (X11).
/// </summary>
public interface IX11CaptureBackend : ICaptureBackend
{
    Task<ScreenRect> GetScreenBoundsAsync(CancellationToken cancellationToken = default);

    Task<CaptureFrame> CaptureRegionAsync(ScreenRect region, CancellationToken cancellationToken = default);

    Task<ScreenRect> GetActiveWindowBoundsAsync(CancellationToken cancellationToken = default);
}

/// <summary>
/// Capabilities of a backend that delegates area/window selection to the
/// desktop's own screenshot dialog (Wayland through xdg-desktop-portal).
/// </summary>
public interface IDesktopCaptureBackend : ICaptureBackend
{
    /// <summary>
    /// Lets the user select an area in the desktop dialog. Returns null when the
    /// user cancels.
    /// </summary>
    Task<CaptureFrame?> CaptureAreaAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Captures the active window (or lets the user pick one in the desktop
    /// dialog). Returns null when the user cancels.
    /// </summary>
    Task<CaptureFrame?> CaptureActiveWindowAsync(CancellationToken cancellationToken = default);
}
