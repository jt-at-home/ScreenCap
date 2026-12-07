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

public sealed class X11Exception : Exception
{
    public X11Exception(X11ErrorCode code, string message, int xError = 0, Exception? inner = null)
        : base(message, inner)
    {
        Code = code;
        XError = xError;
    }

    public X11ErrorCode Code { get; }

    public int XError { get; }
}
