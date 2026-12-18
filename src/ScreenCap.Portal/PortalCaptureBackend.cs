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
        WaylandCaptureMode regionCaptureMode = WaylandCaptureMode.Automatic,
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
    /// How region/window captures are requested. <see cref="WaylandCaptureMode.Automatic"/>
    /// resolves to the effective mode below.
    /// </summary>
    public WaylandCaptureMode RegionCaptureMode
    {
        get => _regionCaptureMode;
        set => _regionCaptureMode = value;
    }

    /// <summary>
    /// How region/window captures are actually performed. In Automatic mode
    /// Cinnamon is used when its interface is available and the portal cannot
    /// target a region/window directly. That keeps the default path from
    /// opening Cinnamon's standalone screenshot app on session where the
    /// portal only offers a one-shot interactive capture.
    /// </summary>
    public WaylandCaptureMode EffectiveRegionCaptureMode =>
        ResolveRegionCaptureMode(
            _regionCaptureMode,
            CinnamonScreenshotClient.IsCinnamonSession,
            _screenshots.SupportsTargetSelection);

    internal static WaylandCaptureMode ResolveRegionCaptureMode(
        WaylandCaptureMode requested,
        bool cinnamonSession,
        bool portalSupportsTargetSelection) =>
        requested switch
        {
            WaylandCaptureMode.Cinnamon => WaylandCaptureMode.Cinnamon,
            WaylandCaptureMode.Automatic when cinnamonSession && !portalSupportsTargetSelection =>
                WaylandCaptureMode.Cinnamon,
            _ => WaylandCaptureMode.Portal
        };

    private bool UsesCinnamon => EffectiveRegionCaptureMode == WaylandCaptureMode.Cinnamon;

    public Task<CaptureFrame> CaptureFullScreenAsync(CancellationToken cancellationToken = default) =>
        _screenshots.CaptureFullScreenAsync(cancellationToken);

    /// <summary>
    /// True when region capture is split into "select now" and "capture the
    /// selected area later" (the Cinnamon path). This lets the app show the
    /// selector immediately, run the countdown afterwards, and capture the
    /// chosen area live when the timer ends.
    /// </summary>
    public bool SupportsDeferredRegionSelection => UsesCinnamon;

    /// <summary>
    /// True when the focused window's rectangle can be queried for the
    /// countdown outline (the Cinnamon path).
    /// </summary>
    public bool SupportsWindowOutline =>
        UsesCinnamon && CinnamonScreenshotClient.IsCinnamonSession;

    /// <summary>
    /// The focused window's screen rectangle, or null when Cinnamon cannot
    /// provide it. Only used for the countdown outline; the capture itself does
    /// not need it.
    /// </summary>
    public async Task<ScreenRect?> GetFocusedWindowRectAsync(CancellationToken cancellationToken = default)
    {
        var cinnamon = await GetCinnamonAsync(cancellationToken).ConfigureAwait(false);
        return await cinnamon.GetFocusedWindowRectAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Shows the region selector and returns the chosen area, or null when the
    /// user cancels. Only valid when
    /// <see cref="SupportsDeferredRegionSelection"/> is true.
    /// </summary>
    public async Task<ScreenRect?> SelectRegionAsync(CancellationToken cancellationToken = default)
    {
        var cinnamon = await GetCinnamonAsync(cancellationToken).ConfigureAwait(false);
        return await cinnamon.SelectAreaAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Captures a previously selected screen area. Only valid when
    /// <see cref="SupportsDeferredRegionSelection"/> is true.
    /// </summary>
    public async Task<CaptureFrame> CaptureSelectedRegionAsync(
        ScreenRect area,
        CancellationToken cancellationToken = default)
    {
        var cinnamon = await GetCinnamonAsync(cancellationToken).ConfigureAwait(false);
        return await cinnamon.CaptureAreaAsync(area, cancellationToken).ConfigureAwait(false);
    }

    public async Task<CaptureFrame?> CaptureAreaAsync(CancellationToken cancellationToken = default)
    {
        if (UsesCinnamon)
        {
            var cinnamon = await GetCinnamonAsync(cancellationToken).ConfigureAwait(false);
            return await cinnamon.CaptureAreaAsync(cancellationToken).ConfigureAwait(false);
        }

        return await _screenshots.CaptureAreaAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<CaptureFrame?> CaptureActiveWindowAsync(CancellationToken cancellationToken = default)
    {
        if (UsesCinnamon)
        {
            var cinnamon = await GetCinnamonAsync(cancellationToken).ConfigureAwait(false);
            var rect = await cinnamon.GetFocusedWindowRectAsync(cancellationToken).ConfigureAwait(false);
            if (rect is not null)
            {
                // Capture the window's visible screen rectangle, including its
                // frame and border, as the X11 active-window capture does.
                // Cinnamon's window-only capture returns the surface and can
                // omit the compositor-drawn frame.
                try
                {
                    return await cinnamon.CaptureAreaAsync(rect.Value, cancellationToken)
                        .ConfigureAwait(false);
                }
                catch (PortalException)
                {
                    // Fall back to the window-only capture if the rectangle
                    // cannot be captured (for example when it is off-screen).
                }
            }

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
