using ScreenCap.Core;
using ScreenCap.Portal;
using ScreenCap.X11;

namespace ScreenCap.App.Services;

/// <summary>
/// Chooses and creates the capture backend for the current session.
/// </summary>
public static class CaptureBackendFactory
{
    public static async Task<ICaptureBackend> CreateAsync(
        WaylandCaptureMode waylandCapture = WaylandCaptureMode.Automatic,
        CancellationToken cancellationToken = default)
    {
        switch (CaptureBackendSelector.SelectFromEnvironment())
        {
            case CaptureBackendKind.X11:
                return await Task.Run(() => new X11CaptureEngine(), cancellationToken);
            case CaptureBackendKind.Portal:
                return await PortalCaptureBackend.CreateAsync(waylandCapture, cancellationToken);
            default:
                throw new InvalidOperationException("Unknown capture backend.");
        }
    }
}
