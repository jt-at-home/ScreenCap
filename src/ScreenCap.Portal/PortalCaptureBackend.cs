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
    private WaylandCaptureMode _regionCaptureMode;
    private CinnamonScreenshotClient? _cinnamon;
    private bool _disposed;

    private PortalCaptureBackend(
        PortalConnection connection,
        PortalScreenshotClient screenshots,
        WaylandCaptureMode regionCaptureMode)
    {
        _connection = connection;
        _screenshots = screenshots;
        _regionCaptureMode = regionCaptureMode;
    }

    /// <summary>
    /// Connects to the session bus and verifies that the desktop exposes its
    /// screenshot portal.
    /// </summary>
    public static async Task<PortalCaptureBackend> CreateAsync(
        WaylandCaptureMode regionCaptureMode = WaylandCaptureMode.Portal,
        CancellationToken cancellationToken = default)
    {
        var connection = await PortalConnection.ConnectAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var screenshots = new PortalScreenshotClient(connection);
            await screenshots.InitializeAsync(cancellationToken).ConfigureAwait(false);
            return new PortalCaptureBackend(connection, screenshots, regionCaptureMode);
        }
        catch
        {
            await connection.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    public string DisplayName => "Wayland (xdg-desktop-portal)";

    public uint PortalVersion => _screenshots.Version;

    /// <summary>
    /// How region/window captures are performed. The portal is the default; the
    /// Cinnamon interface is an explicit override for portal backends that
    /// ignore the interactive option.
    /// </summary>
    public WaylandCaptureMode RegionCaptureMode
    {
        get => _regionCaptureMode;
        set => _regionCaptureMode = value;
    }

    public Task<CaptureFrame> CaptureFullScreenAsync(CancellationToken cancellationToken = default) =>
        _screenshots.CaptureFullScreenAsync(cancellationToken);

    public async Task<CaptureFrame?> CaptureAreaAsync(CancellationToken cancellationToken = default)
    {
        if (_regionCaptureMode == WaylandCaptureMode.Cinnamon)
        {
            var cinnamon = await GetCinnamonAsync(cancellationToken).ConfigureAwait(false);
            return await cinnamon.CaptureAreaAsync(cancellationToken).ConfigureAwait(false);
        }

        return await _screenshots.CaptureAreaAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<CaptureFrame?> CaptureActiveWindowAsync(CancellationToken cancellationToken = default)
    {
        if (_regionCaptureMode == WaylandCaptureMode.Cinnamon)
        {
            var cinnamon = await GetCinnamonAsync(cancellationToken).ConfigureAwait(false);
            return await cinnamon.CaptureActiveWindowAsync(cancellationToken).ConfigureAwait(false);
        }

        return await _screenshots.CaptureActiveWindowAsync(cancellationToken).ConfigureAwait(false);
    }

    private async Task<CinnamonScreenshotClient> GetCinnamonAsync(CancellationToken cancellationToken)
    {
        if (_cinnamon is not null)
        {
            return _cinnamon;
        }

        if (!CinnamonScreenshotClient.IsCinnamonSession)
        {
            throw new PortalException(
                PortalErrorCode.Unavailable,
                "Cinnamon's screenshot interface is only available in a Cinnamon session. " +
                "Change the Wayland capture setting back to the desktop portal.");
        }

        _cinnamon = await CinnamonScreenshotClient.CreateAsync(cancellationToken).ConfigureAwait(false);
        return _cinnamon;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _cinnamon?.Dispose();
        _cinnamon = null;
        _connection.Dispose();
    }
}
