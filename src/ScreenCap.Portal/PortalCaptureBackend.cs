using ScreenCap.Core;

namespace ScreenCap.Portal;

/// <summary>
/// Wayland capture through the desktop portal. The portal's own UI selects
/// areas and windows because a Wayland client cannot read the framebuffer or
/// position a full-screen overlay.
/// </summary>
public sealed class PortalCaptureBackend : ICaptureBackend, IDesktopCaptureBackend, IDisposable
{
    private readonly PortalConnection _connection;
    private readonly PortalScreenshotClient _screenshots;
    private bool _disposed;

    private PortalCaptureBackend(PortalConnection connection, PortalScreenshotClient screenshots)
    {
        _connection = connection;
        _screenshots = screenshots;
    }

    /// <summary>
    /// Connects to the session bus and verifies that the desktop exposes its
    /// screenshot portal.
    /// </summary>
    public static async Task<PortalCaptureBackend> CreateAsync(
        CancellationToken cancellationToken = default)
    {
        var connection = await PortalConnection.ConnectAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var screenshots = new PortalScreenshotClient(connection);
            await screenshots.InitializeAsync(cancellationToken).ConfigureAwait(false);
            return new PortalCaptureBackend(connection, screenshots);
        }
        catch
        {
            await connection.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    public string DisplayName => "Wayland (xdg-desktop-portal)";

    public uint PortalVersion => _screenshots.Version;

    public Task<CaptureFrame> CaptureFullScreenAsync(CancellationToken cancellationToken = default) =>
        _screenshots.CaptureFullScreenAsync(cancellationToken);

    public Task<CaptureFrame?> CaptureAreaAsync(CancellationToken cancellationToken = default) =>
        _screenshots.CaptureAreaAsync(cancellationToken);

    public Task<CaptureFrame?> CaptureActiveWindowAsync(CancellationToken cancellationToken = default) =>
        _screenshots.CaptureActiveWindowAsync(cancellationToken);

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _connection.Dispose();
    }
}
