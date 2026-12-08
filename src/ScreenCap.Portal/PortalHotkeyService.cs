using ScreenCap.Core;
using Tmds.DBus.Protocol;

namespace ScreenCap.Portal;

/// <summary>
/// Global hotkeys on Wayland through org.freedesktop.portal.GlobalShortcuts.
/// Desktops that do not implement the interface report the feature as
/// unsupported rather than failing the app.
/// </summary>
public sealed class PortalHotkeyService : IHotkeyService
{
    private const string ShortcutId = "capture";
    private const string SessionInterface = "org.freedesktop.portal.Session";

    private readonly SynchronizationContext? _synchronizationContext = SynchronizationContext.Current;

    private PortalConnection? _connection;
    private HotkeySpec? _current;
    private string? _sessionHandle;
    private IDisposable? _activatedWatch;
    private bool _disposed;

    public event Action? Pressed;

    public HotkeySpec? Current => _current;

    public async Task<HotkeyRegistrationResult> RegisterAsync(
        string text,
        CancellationToken cancellationToken = default)
    {
        if (!HotkeySpec.TryParse(text, out var spec, out var error))
        {
            return HotkeyRegistrationResult.Failed(error);
        }

        return await BindAsync(spec!, cancellationToken).ConfigureAwait(false);
    }

    public async Task<HotkeyRegistrationResult> ChangeAsync(
        string text,
        CancellationToken cancellationToken = default)
    {
        if (!HotkeySpec.TryParse(text, out var spec, out var error))
        {
            return HotkeyRegistrationResult.Failed(error);
        }

        if (_current is not null &&
            string.Equals(_current.ToString(), spec!.ToString(), StringComparison.OrdinalIgnoreCase))
        {
            return HotkeyRegistrationResult.Ok();
        }

        return await BindAsync(spec!, cancellationToken).ConfigureAwait(false);
    }

    private async Task<HotkeyRegistrationResult> BindAsync(
        HotkeySpec spec,
        CancellationToken cancellationToken)
    {
        if (_disposed)
        {
            return HotkeyRegistrationResult.Failed("The hotkey service has been disposed.");
        }

        try
        {
            var connection = await EnsureConnectionAsync(cancellationToken).ConfigureAwait(false);

            uint version;
            try
            {
                version = await connection
                    .GetInterfaceVersionAsync(PortalConnection.GlobalShortcutsInterface, cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (PortalException ex) when (ex.Code == PortalErrorCode.Unavailable)
            {
                return NotSupported();
            }

            if (version == 0)
            {
                return NotSupported();
            }

            var session = await CreateSessionAsync(connection, cancellationToken).ConfigureAwait(false);

            IDisposable? watch = null;
            var bound = false;
            try
            {
                watch = await WatchActivatedAsync(connection, cancellationToken).ConfigureAwait(false);
                var response = await BindShortcutsAsync(connection, session, spec, cancellationToken)
                    .ConfigureAwait(false);

                if (response.Code == 1)
                {
                    return HotkeyRegistrationResult.Failed(
                        "The desktop did not grant the global shortcut.");
                }

                if (response.Code != 0)
                {
                    return HotkeyRegistrationResult.Failed(
                        $"The desktop could not register the global shortcut (response {response.Code}).");
                }

                bound = true;

                var previousWatch = _activatedWatch;
                var previousSession = _sessionHandle;
                _activatedWatch = watch;
                watch = null;
                _sessionHandle = session;
                _current = spec;

                previousWatch?.Dispose();
                if (previousSession is not null)
                {
                    await CloseSessionAsync(connection, previousSession, CancellationToken.None)
                        .ConfigureAwait(false);
                }

                return HotkeyRegistrationResult.Ok();
            }
            finally
            {
                watch?.Dispose();
                if (!bound)
                {
                    await CloseSessionAsync(connection, session, CancellationToken.None)
                        .ConfigureAwait(false);
                }
            }
        }
        catch (PortalException ex) when (ex.Code == PortalErrorCode.Unavailable)
        {
            return NotSupported();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return HotkeyRegistrationResult.Failed(ex.Message);
        }
        catch (OperationCanceledException)
        {
            return HotkeyRegistrationResult.Failed("The global hotkey registration was cancelled.");
        }
    }

    private static HotkeyRegistrationResult NotSupported() =>
        HotkeyRegistrationResult.NotSupported(
            "This desktop does not support global shortcuts through xdg-desktop-portal. " +
            "Use the buttons or the tray menu to capture.");

    private async Task<PortalConnection> EnsureConnectionAsync(CancellationToken cancellationToken)
    {
        if (_connection is not null)
        {
            return _connection;
        }

        _connection = await PortalConnection.ConnectAsync(cancellationToken).ConfigureAwait(false);
        return _connection;
    }

    private static async Task<string> CreateSessionAsync(
        PortalConnection connection,
        CancellationToken cancellationToken)
    {
        var response = await connection.CallRequestAsync(
            interfaceName: PortalConnection.GlobalShortcutsInterface,
            member: "CreateSession",
            signature: "a{sv}",
            writeArguments: static (ref MessageWriter writer, string token) => writer.WriteDictionary(
                new Dictionary<string, VariantValue>
                {
                    ["handle_token"] = token,
                    ["session_handle_token"] = PortalRequest.CreateToken()
                }),
            cancellationToken: cancellationToken).ConfigureAwait(false);

        if (response.Code != 0)
        {
            throw new PortalException(
                PortalErrorCode.Failed,
                $"The desktop could not create a shortcut session (response {response.Code}).");
        }

        if (!response.Results.TryGetValue("session_handle", out var handle) ||
            handle.Type != VariantValueType.String ||
            string.IsNullOrWhiteSpace(handle.GetString()))
        {
            throw new PortalException(
                PortalErrorCode.InvalidResponse,
                "The desktop did not return a global shortcut session.");
        }

        return handle.GetString();
    }

    private async Task<IDisposable> WatchActivatedAsync(
        PortalConnection connection,
        CancellationToken cancellationToken)
    {
        return await connection.WatchSignalAsync(
            objectPath: PortalConnection.ObjectPath,
            interfaceName: PortalConnection.GlobalShortcutsInterface,
            signalName: "Activated",
            reader: static (Message message, object? _) =>
            {
                var reader = message.GetBodyReader();
                var sessionHandle = reader.ReadObjectPathAsString();
                var shortcutId = reader.ReadString();
                return new ActivatedShortcut(sessionHandle, shortcutId);
            },
            handler: notification =>
            {
                if (notification.Type != NotificationType.Value || !notification.HasValue)
                {
                    return;
                }

                var shortcut = notification.Value;
                if (!string.Equals(shortcut.ShortcutId, ShortcutId, StringComparison.Ordinal))
                {
                    return;
                }

                var session = _sessionHandle;
                if (session is null ||
                    !string.Equals(shortcut.SessionHandle, session, StringComparison.Ordinal))
                {
                    return;
                }

                RaisePressed();
            },
            cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    private static async Task<PortalResponse> BindShortcutsAsync(
        PortalConnection connection,
        string sessionHandle,
        HotkeySpec spec,
        CancellationToken cancellationToken)
    {
        return await connection.CallRequestAsync(
            interfaceName: PortalConnection.GlobalShortcutsInterface,
            member: "BindShortcuts",
            signature: "oa(sa{sv})sa{sv}",
            writeArguments: (ref MessageWriter writer, string token) =>
            {
                writer.WriteObjectPath(sessionHandle);

                var shortcuts = writer.WriteArrayStart(DBusType.Struct);
                writer.WriteStructureStart();
                writer.WriteString(ShortcutId);
                writer.WriteDictionary(new Dictionary<string, VariantValue>
                {
                    ["description"] = "Take a screenshot with ScreenCap",
                    ["preferred_trigger"] = spec.ToXdgTrigger()
                });
                writer.WriteArrayEnd(shortcuts);

                writer.WriteString(string.Empty);
                writer.WriteDictionary(new Dictionary<string, VariantValue>
                {
                    ["handle_token"] = token
                });
            },
            cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    private static async Task CloseSessionAsync(
        PortalConnection connection,
        string sessionHandle,
        CancellationToken cancellationToken)
    {
        try
        {
            await connection.CallMethodAsync(
                objectPath: sessionHandle,
                interfaceName: SessionInterface,
                member: "Close",
                signature: string.Empty,
                cancellationToken: cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            // The session is also destroyed when the bus connection closes.
        }
    }

    private void RaisePressed()
    {
        var pressed = Pressed;
        if (pressed is null)
        {
            return;
        }

        if (_synchronizationContext is not null)
        {
            _synchronizationContext.Post(static state => ((Action)state!).Invoke(), pressed);
        }
        else
        {
            pressed();
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _activatedWatch?.Dispose();
        _activatedWatch = null;
        _sessionHandle = null;
        _current = null;

        // Closing the bus connection also removes the session on the portal side.
        _connection?.Dispose();
        _connection = null;
    }

    private readonly record struct ActivatedShortcut(string SessionHandle, string ShortcutId);
}
