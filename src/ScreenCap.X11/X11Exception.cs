using ScreenCap.Core;

namespace ScreenCap.X11;

public enum X11ErrorCode
{
    NoDisplay,
    X11Failure,
    UnsupportedVisual,
    InvalidRegion,
    NoActiveWindow,
    OutOfMemory,
    HotkeyConflict,
    NotInitialized,
    Internal
}

public sealed class X11Exception : CaptureException
{
    public X11Exception(X11ErrorCode code, string message, int xError = 0, Exception? inner = null)
        : base(ToFailureKind(code), message, inner)
    {
        Code = code;
        XError = xError;
    }

    public X11ErrorCode Code { get; }

    public int XError { get; }

    private static CaptureFailureKind ToFailureKind(X11ErrorCode code) => code switch
    {
        X11ErrorCode.NoDisplay or X11ErrorCode.NotInitialized => CaptureFailureKind.NoDisplay,
        X11ErrorCode.InvalidRegion => CaptureFailureKind.InvalidRequest,
        X11ErrorCode.NoActiveWindow => CaptureFailureKind.NoActiveWindow,
        X11ErrorCode.UnsupportedVisual => CaptureFailureKind.Unsupported,
        _ => CaptureFailureKind.Failure
    };
}
