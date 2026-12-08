using Tmds.DBus.Protocol;

namespace ScreenCap.Portal;

/// <summary>
/// Writes a portal method call's arguments. MessageWriter is a ref struct, so it
/// must be passed by reference; an ordinary Action would write into a copy and
/// leave the message body empty.
/// </summary>
internal delegate void PortalArgumentsWriter(ref MessageWriter writer, string handleToken);

/// <summary>
/// The subset of the portal connection the screenshot client needs. Keeping it
/// as an interface makes the response handling testable without a bus.
/// </summary>
internal interface IPortalConnection
{
    Task<uint> GetInterfaceVersionAsync(string interfaceName, CancellationToken cancellationToken = default);

    Task<uint> GetUInt32PropertyAsync(
        string interfaceName,
        string propertyName,
        CancellationToken cancellationToken = default);

    Task<PortalResponse> CallRequestAsync(
        string interfaceName,
        string member,
        string signature,
        PortalArgumentsWriter writeArguments,
        CancellationToken cancellationToken = default);
}
