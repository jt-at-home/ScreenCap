namespace ScreenCap.Core;

/// <summary>
/// The general reason a capture backend failed, independent of the backend.
/// </summary>
public enum CaptureFailureKind
{
    NoDisplay,
    Unavailable,
    Cancelled,
    InvalidRequest,
    NoActiveWindow,
    Unsupported,
    Failure
}

/// <summary>
/// Base exception for capture failures. Backend-specific exceptions derive from
/// it so the UI can present a consistent error path.
/// </summary>
public class CaptureException : Exception
{
    public CaptureException(CaptureFailureKind kind, string message, Exception? inner = null)
        : base(message, inner)
    {
        Kind = kind;
    }

    public CaptureFailureKind Kind { get; }

    public bool IsCancelled => Kind == CaptureFailureKind.Cancelled;
}
