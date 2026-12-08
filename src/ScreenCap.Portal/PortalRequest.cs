namespace ScreenCap.Portal;

/// <summary>
/// Request handle construction for xdg-desktop-portal calls.
/// </summary>
internal static class PortalRequest
{
    private const string RequestPathPrefix = "/org/freedesktop/portal/desktop/request";

    /// <summary>A fresh, valid handle token.</summary>
    public static string CreateToken() => "screencap_" + Guid.NewGuid().ToString("N");

    /// <summary>
    /// The object path the portal will export the request on, derived from the
    /// caller's unique bus name and the handle token. The caller must subscribe
    /// here before making the call.
    /// </summary>
    public static string BuildRequestPath(string uniqueName, string handleToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(uniqueName);

        if (!IsValidToken(handleToken))
        {
            throw new ArgumentException("The handle token is not a valid object path element.", nameof(handleToken));
        }

        var sender = uniqueName.TrimStart(':').Replace('.', '_');
        if (sender.Length == 0 || !sender.All(IsObjectPathElementChar))
        {
            throw new ArgumentException("The bus name is not usable in an object path.", nameof(uniqueName));
        }

        return $"{RequestPathPrefix}/{sender}/{handleToken}";
    }

    public static bool IsValidToken(string? token) =>
        !string.IsNullOrEmpty(token) && token.All(IsObjectPathElementChar);

    private static bool IsObjectPathElementChar(char value) =>
        value is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9' or '_';
}
