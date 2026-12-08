namespace ScreenCap.Core;

/// <summary>
/// Which capture mechanism a session should use.
/// </summary>
public enum CaptureBackendKind
{
    X11,
    Portal
}

/// <summary>
/// Decides between direct X11 capture and the Wayland desktop portal. The
/// decision is kept as a pure function so it can be tested without a session.
/// </summary>
public static class CaptureBackendSelector
{
    public const string OverrideEnvironmentVariable = "SCREENCAP_CAPTURE_BACKEND";

    /// <summary>
    /// Selects a backend from session facts. An explicit
    /// <paramref name="backendOverride"/> ("x11" or "portal") wins; otherwise an
    /// explicit session type wins, then the presence of the session sockets.
    /// </summary>
    public static CaptureBackendKind Select(
        string? sessionType,
        string? waylandDisplay,
        string? display,
        string? backendOverride = null)
    {
        if (TryParseOverride(backendOverride, out var forced))
        {
            return forced;
        }

        if (string.Equals(sessionType, "wayland", StringComparison.OrdinalIgnoreCase))
        {
            return CaptureBackendKind.Portal;
        }

        if (string.Equals(sessionType, "x11", StringComparison.OrdinalIgnoreCase))
        {
            return CaptureBackendKind.X11;
        }

        if (!string.IsNullOrWhiteSpace(waylandDisplay))
        {
            return CaptureBackendKind.Portal;
        }

        if (!string.IsNullOrWhiteSpace(display))
        {
            return CaptureBackendKind.X11;
        }

        return CaptureBackendKind.Portal;
    }

    /// <summary>
    /// Selects a backend from the current process environment.
    /// </summary>
    public static CaptureBackendKind SelectFromEnvironment() =>
        Select(
            Environment.GetEnvironmentVariable("XDG_SESSION_TYPE"),
            Environment.GetEnvironmentVariable("WAYLAND_DISPLAY"),
            Environment.GetEnvironmentVariable("DISPLAY"),
            Environment.GetEnvironmentVariable(OverrideEnvironmentVariable));

    public static bool TryParseOverride(string? text, out CaptureBackendKind kind)
    {
        switch (text?.Trim().ToLowerInvariant())
        {
            case "portal":
                kind = CaptureBackendKind.Portal;
                return true;
            case "x11":
                kind = CaptureBackendKind.X11;
                return true;
            default:
                kind = CaptureBackendKind.X11;
                return false;
        }
    }
}
