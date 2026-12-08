using Tmds.DBus.Protocol;

namespace ScreenCap.Portal;

internal sealed record PortalResponse(uint Code, Dictionary<string, VariantValue> Results);

/// <summary>
/// A private connection to the session bus plus the request/response plumbing
/// shared by the portal interfaces ScreenCap uses.
/// </summary>
internal sealed class PortalConnection : IPortalConnection, IAsyncDisposable, IDisposable
{
    public const string ServiceName = "org.freedesktop.portal.Desktop";
    public const string ObjectPath = "/org/freedesktop/portal/desktop";
    public const string RequestInterface = "org.freedesktop.portal.Request";
    public const string PropertiesInterface = "org.freedesktop.DBus.Properties";
    public const string ScreenshotInterface = "org.freedesktop.portal.Screenshot";
    public const string GlobalShortcutsInterface = "org.freedesktop.portal.GlobalShortcuts";

    // The portal sends Request.Response as a directed (unicast) signal. The
    // high-level WatchSignalAsync path in Tmds.DBus.Protocol does not surface
    // those, so responses are observed on a dedicated monitor connection. The
    // rule keeps the monitor to portal responses rather than the whole bus.
    private static readonly MatchRule[] MonitorRules =
    [
        new()
        {
            Type = MessageType.Signal,
            Interface = RequestInterface,
            Member = "Response"
        }
    ];

    private readonly DBusConnection _connection;
    private readonly DBusConnection _monitor;
    private readonly object _responseGate = new();
    private readonly Dictionary<string, TaskCompletionSource<PortalResponse>> _pendingResponses = new();

    private PortalException? _monitorFailure;
    private bool _disposed;

    private PortalConnection(DBusConnection connection, DBusConnection monitor)
    {
        _connection = connection;
        _monitor = monitor;
    }

    public string UniqueName =>
        _connection.UniqueName ?? throw new PortalException(
            PortalErrorCode.Unavailable,
            "The D-Bus connection has no unique name.");

    public static async Task<PortalConnection> ConnectAsync(CancellationToken cancellationToken = default)
    {
        var address = DBusAddress.Session;
        if (string.IsNullOrWhiteSpace(address))
        {
            throw new PortalException(
                PortalErrorCode.Unavailable,
                "No D-Bus session bus is available, so the desktop portal cannot be reached.");
        }

        var connection = new DBusConnection(address);
        var monitor = new DBusConnection(address);
        try
        {
            await connection.ConnectAsync().ConfigureAwait(false);
            await monitor.ConnectAsync().ConfigureAwait(false);

            var result = new PortalConnection(connection, monitor);
            await monitor.BecomeMonitorAsync(result.OnMonitorMessage, MonitorRules).ConfigureAwait(false);
            return result;
        }
        catch (Exception ex)
        {
            monitor.Dispose();
            connection.Dispose();
            throw Map(ex, "Connecting to the session bus");
        }
    }

    /// <summary>
    /// Reads an interface's version property. A missing interface/property is
    /// reported as <see cref="PortalErrorCode.Unavailable"/>.
    /// </summary>
    public Task<uint> GetInterfaceVersionAsync(
        string interfaceName,
        CancellationToken cancellationToken = default) =>
        GetUInt32PropertyAsync(interfaceName, "version", cancellationToken);

    public async Task<uint> GetUInt32PropertyAsync(
        string interfaceName,
        string propertyName,
        CancellationToken cancellationToken = default)
    {
        try
        {
            MessageBuffer message;
            using (var writer = _connection.GetMessageWriter())
            {
                writer.WriteMethodCallHeader(
                    destination: ServiceName,
                    path: ObjectPath,
                    @interface: PropertiesInterface,
                    member: "Get",
                    signature: "ss");

                writer.WriteString(interfaceName);
                writer.WriteString(propertyName);
                message = writer.CreateMessage();
            }

            return await _connection
                .CallMethodAsync(
                    message,
                    static (Message reply, object? _) =>
                    {
                        var value = reply.GetBodyReader().ReadVariantValue();
                        return value.Type == VariantValueType.UInt32 ? value.GetUInt32() : 0u;
                    },
                    null)
                .WaitAsync(cancellationToken)
                .ConfigureAwait(false);
        }
        catch (DBusErrorReplyException ex) when (
            ex.ErrorName == "org.freedesktop.DBus.Error.InvalidArgs" &&
            ex.ErrorMessage.Contains("No such interface", StringComparison.OrdinalIgnoreCase))
        {
            throw new PortalException(
                PortalErrorCode.Unavailable,
                $"The desktop portal does not implement {interfaceName}.",
                ex);
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not PortalException)
        {
            throw Map(ex, $"Reading {interfaceName}.{propertyName}");
        }
    }

    /// <summary>
    /// Calls a portal method that returns a Request handle, waits for the
    /// Response signal on that handle, and returns the response. The callback
    /// receives the handle token so it can be included in the options
    /// dictionary.
    /// </summary>
    public async Task<PortalResponse> CallRequestAsync(
        string interfaceName,
        string member,
        string signature,
        PortalArgumentsWriter writeArguments,
        CancellationToken cancellationToken = default)
    {
        if (_monitorFailure is not null)
        {
            throw _monitorFailure;
        }

        var token = PortalRequest.CreateToken();
        var expectedHandle = PortalRequest.BuildRequestPath(UniqueName, token);
        var completion = new TaskCompletionSource<PortalResponse>(
            TaskCreationOptions.RunContinuationsAsynchronously);

        lock (_responseGate)
        {
            _pendingResponses[expectedHandle] = completion;
        }

        try
        {
            MessageBuffer message;
            var writer = _connection.GetMessageWriter();
            try
            {
                writer.WriteMethodCallHeader(
                    destination: ServiceName,
                    path: ObjectPath,
                    @interface: interfaceName,
                    member: member,
                    signature: signature);

                writeArguments(ref writer, token);
                message = writer.CreateMessage();
            }
            finally
            {
                writer.Dispose();
            }

            var handle = await _connection
                .CallMethodAsync(
                    message,
                    static (Message reply, object? _) => reply.GetBodyReader().ReadObjectPathAsString(),
                    null)
                .WaitAsync(cancellationToken)
                .ConfigureAwait(false);

            if (!string.Equals(handle, expectedHandle, StringComparison.Ordinal))
            {
                throw new PortalException(
                    PortalErrorCode.InvalidResponse,
                    $"The portal returned an unexpected request handle ('{handle}').");
            }

            using var registration = cancellationToken.Register(
                () => _ = CloseRequestAsync(expectedHandle));

            return await completion.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex) when (ex is not PortalException)
        {
            throw Map(ex, $"{interfaceName}.{member}");
        }
        finally
        {
            lock (_responseGate)
            {
                _pendingResponses.Remove(expectedHandle);
            }
        }
    }

    private void OnMonitorMessage(Exception? exception, DisposableMessage message)
    {
        try
        {
            if (exception is not null)
            {
                var failure = Map(exception, "Waiting for the portal response");
                _monitorFailure = failure;
                FailPendingResponses(failure);
                return;
            }

            var signal = message.Message;
            if (signal.MessageType != MessageType.Signal ||
                !signal.InterfaceIsSet ||
                !signal.MemberIsSet ||
                !string.Equals(signal.InterfaceAsString, RequestInterface, StringComparison.Ordinal) ||
                !string.Equals(signal.MemberAsString, "Response", StringComparison.Ordinal) ||
                !signal.PathIsSet)
            {
                return;
            }

            if (_monitorFailure is not null)
            {
                return;
            }

            var path = signal.PathAsString;
            if (string.IsNullOrEmpty(path))
            {
                return;
            }

            TaskCompletionSource<PortalResponse>? pending;
            lock (_responseGate)
            {
                if (!_pendingResponses.Remove(path, out pending))
                {
                    return;
                }
            }

            try
            {
                var reader = signal.GetBodyReader();
                var code = reader.ReadUInt32();
                var results = reader.ReadDictionaryOfStringToVariantValue();
                pending.TrySetResult(new PortalResponse(code, results));
            }
            catch (Exception ex)
            {
                pending.TrySetException(new PortalException(
                    PortalErrorCode.InvalidResponse,
                    "The portal response could not be read: " + ex.Message,
                    ex));
            }
        }
        finally
        {
            message.Dispose();
        }
    }

    private void FailPendingResponses(Exception exception)
    {
        List<TaskCompletionSource<PortalResponse>> pending;
        lock (_responseGate)
        {
            pending = _pendingResponses.Values.ToList();
            _pendingResponses.Clear();
        }

        foreach (var completion in pending)
        {
            completion.TrySetException(exception);
        }
    }

    /// <summary>
    /// Subscribes to a broadcast portal signal. Used for
    /// GlobalShortcuts.Activated, whose signal is filtered by session and
    /// shortcut id in the handler.
    /// </summary>
    public async Task<IDisposable> WatchSignalAsync<T>(
        string objectPath,
        string interfaceName,
        string signalName,
        MessageValueReader<T> reader,
        Action<Notification<T>> handler,
        CancellationToken cancellationToken = default)
    {
        try
        {
            return await _connection.WatchSignalAsync<T>(
                sender: ServiceName,
                path: objectPath,
                @interface: interfaceName,
                signal: signalName,
                reader: reader,
                handler: handler,
                flags: ObserverFlags.EmitOnConnectionClosed | ObserverFlags.EmitOnReaderFailed,
                emitOnCapturedContext: false,
                state: null).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not PortalException)
        {
            throw Map(ex, $"{interfaceName}.{signalName}");
        }
    }

    /// <summary>
    /// Sends a portal method call that has no useful reply (for example
    /// Request.Close or Session.Close).
    /// </summary>
    public async Task CallMethodAsync(
        string objectPath,
        string interfaceName,
        string member,
        string signature,
        CancellationToken cancellationToken = default)
    {
        try
        {
            MessageBuffer message;
            using (var writer = _connection.GetMessageWriter())
            {
                writer.WriteMethodCallHeader(
                    destination: ServiceName,
                    path: objectPath,
                    @interface: interfaceName,
                    member: member,
                    signature: signature);

                message = writer.CreateMessage();
            }

            await _connection.CallMethodAsync(message).WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not PortalException)
        {
            throw Map(ex, $"{interfaceName}.{member}");
        }
    }

    private async Task CloseRequestAsync(string handle)
    {
        try
        {
            await CallMethodAsync(handle, RequestInterface, "Close", "").ConfigureAwait(false);
        }
        catch
        {
            // Closing a request is best effort; it may already be gone.
        }
    }

    public static PortalException Map(Exception ex, string operation)
    {
        if (ex is PortalException portalException)
        {
            return portalException;
        }

        if (ex is DBusErrorReplyException reply)
        {
            return reply.ErrorName switch
            {
                "org.freedesktop.DBus.Error.ServiceUnknown" or
                "org.freedesktop.DBus.Error.NameHasNoOwner" or
                "org.freedesktop.DBus.Error.UnknownInterface" or
                "org.freedesktop.DBus.Error.UnknownMethod" =>
                    new PortalException(
                        PortalErrorCode.Unavailable,
                        $"The desktop portal service is not available ({reply.ErrorMessage}).",
                        ex),
                "org.freedesktop.DBus.Error.AccessDenied" or
                "org.freedesktop.DBus.Error.AuthFailed" =>
                    new PortalException(
                        PortalErrorCode.PermissionDenied,
                        "The desktop denied the request. " + reply.ErrorMessage,
                        ex),
                _ => new PortalException(
                    PortalErrorCode.Failed,
                    $"{operation} failed: {reply.ErrorMessage}",
                    ex)
            };
        }

        if (ex is DBusConnectionException)
        {
            return new PortalException(
                PortalErrorCode.Unavailable,
                "The connection to the desktop portal was lost. Its screenshot backend may have " +
                "crashed or exited. Retry, or restart ScreenCap. (" + ex.Message + ")",
                ex);
        }

        return new PortalException(PortalErrorCode.Failed, $"{operation} failed: {ex.Message}", ex);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        FailPendingResponses(new PortalException(
            PortalErrorCode.Unavailable,
            "The desktop portal connection was closed."));
        _monitor.Dispose();
        _connection.Dispose();
    }

    public ValueTask DisposeAsync()
    {
        Dispose();
        return ValueTask.CompletedTask;
    }
}
