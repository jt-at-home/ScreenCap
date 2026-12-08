using ScreenCap.Core;

namespace ScreenCap.Portal;

public enum PortalErrorCode
{
    Unavailable,
    PermissionDenied,
    Cancelled,
    InvalidResponse,
    Failed
}

/// <summary>
/// A failure from the xdg-desktop-portal capture or shortcut path.
/// </summary>
public sealed class PortalException : CaptureException
{
    public PortalException(PortalErrorCode code, string message, Exception? inner = null)
        : base(ToFailureKind(code), message, inner)
    {
        Code = code;
    }

    public PortalErrorCode Code { get; }

    private static CaptureFailureKind ToFailureKind(PortalErrorCode code) => code switch
    {
        PortalErrorCode.Unavailable => CaptureFailureKind.Unavailable,
        PortalErrorCode.PermissionDenied => CaptureFailureKind.Unsupported,
        PortalErrorCode.Cancelled => CaptureFailureKind.Cancelled,
        PortalErrorCode.InvalidResponse => CaptureFailureKind.Failure,
        _ => CaptureFailureKind.Failure
    };
}
