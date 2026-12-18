using ScreenCap.Core;
using Tmds.DBus.Protocol;

namespace ScreenCap.Portal;

/// <summary>
/// Global hotkeys on Cinnamon Wayland. xdg-desktop-portal-xapp does not
/// implement the GlobalShortcuts portal, but Cinnamon can bind an accelerator
/// to a JavaScript callback. ScreenCap adds a private keybinding through
/// <c>org.Cinnamon.Eval</c> and exposes a small D-Bus method that the callback
/// calls. The binding is removed again when ScreenCap shuts down.
/// </summary>
public sealed class CinnamonHotkeyService : IHotkeyService
{
    private const string BusName = "org.ScreenCap.Hotkey";
    private const string ObjectPath = "/org/ScreenCap/Hotkey";
    private const string InterfaceName = "org.ScreenCap.Hotkey";
    private const string KeybindingName = "screencap-hotkey";

    private const string CinnamonServiceName = "org.Cinnamon";
    private const string CinnamonObjectPath = "/org/Cinnamon";
    private const string CinnamonInterfaceName = "org.Cinnamon";

    private readonly SynchronizationContext? _synchronizationContext = SynchronizationContext.Current;

    private DBusConnection? _connection;
    private HotkeySpec? _current;
    private bool _disposed;

    public event Action? Pressed;

    public HotkeySpec? Current => _current;

    /// <summary>True when the current desktop is Cinnamon.</summary>
    public static bool IsCinnamonSession => CinnamonScreenshotClient.IsCinnamonSession;

    /// <summary>
    /// True when the current session exposes Cinnamon's shell D-Bus interface,
    /// which is what provides the Eval method used to install the keybinding.
    /// </summary>
    public static async Task<bool> IsAvailableAsync(CancellationToken cancellationToken = default)
    {
        if (!CinnamonScreenshotClient.IsCinnamonSession)
        {
            return false;
        }

        var address = DBusAddress.Session;
        if (string.IsNullOrWhiteSpace(address))
        {
            return false;
        }

        var connection = new DBusConnection(address);
        try
        {
            await connection.ConnectAsync().ConfigureAwait(false);
            MessageBuffer message;
            using (var writer = connection.GetMessageWriter())
            {
                writer.WriteMethodCallHeader(
                    destination: "org.freedesktop.DBus",
                    path: "/org/freedesktop/DBus",
                    @interface: "org.freedesktop.DBus",
                    member: "GetNameOwner",
                    signature: "s");
                writer.WriteString(CinnamonServiceName);
                message = writer.CreateMessage();
            }

            var owner = await connection
                .CallMethodAsync(
                    message,
                    static (Message reply, object? _) => reply.GetBodyReader().ReadString(),
                    null)
                .WaitAsync(cancellationToken)
                .ConfigureAwait(false);
            return !string.IsNullOrWhiteSpace(owner);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch
        {
            return false;
        }
        finally
        {
            connection.Dispose();
        }
    }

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

        var previous = _current;
        if (previous is not null &&
            string.Equals(previous.ToString(), spec!.ToString(), StringComparison.OrdinalIgnoreCase))
        {
            return HotkeyRegistrationResult.Ok();
        }

        var result = await BindAsync(spec!, cancellationToken).ConfigureAwait(false);
        if (result.Success || previous is null)
        {
            return result;
        }

        // addHotKeyArray removes the old accelerator before installing the new
        // one. If the new one was rejected, put the previous binding back so a
        // failed Settings change does not silently lose the working hotkey.
        var restore = await BindAsync(previous, cancellationToken).ConfigureAwait(false);
        if (restore.Success)
        {
            return result;
        }

        _current = null;
        return HotkeyRegistrationResult.Failed(
            (result.Error ?? "The hotkey could not be changed.") +
            " The previous hotkey could not be restored.");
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
            if (!await IsAvailableAsync(cancellationToken).ConfigureAwait(false))
            {
                return HotkeyRegistrationResult.NotSupported(
                    "This session does not expose Cinnamon's keybinding interface. " +
                    "Use the buttons or the tray menu to capture.");
            }

            var connection = await EnsureConnectionAsync(cancellationToken).ConfigureAwait(false);
            var eval = await EvalAsync(
                connection,
                BuildBindScript(spec.ToCinnamonAccelerator()),
                cancellationToken).ConfigureAwait(false);

            if (!eval.Success)
            {
                return HotkeyRegistrationResult.Failed(
                    "Cinnamon could not register the global shortcut. " +
                    "That key combination may already be in use.");
            }

            if (!string.Equals(eval.Result, "true", StringComparison.OrdinalIgnoreCase))
            {
                return HotkeyRegistrationResult.Failed(
                    "Cinnamon did not accept the global shortcut. " +
                    "That key combination may already be in use.");
            }

            _current = spec;
            return HotkeyRegistrationResult.Ok();
        }
        catch (OperationCanceledException)
        {
            return HotkeyRegistrationResult.Failed("The global hotkey registration was cancelled.");
        }
        catch (Exception ex)
        {
            return HotkeyRegistrationResult.Failed(ex.Message);
        }
    }

    private async Task<DBusConnection> EnsureConnectionAsync(CancellationToken cancellationToken)
    {
        if (_connection is not null)
        {
            return _connection;
        }

        var address = DBusAddress.Session;
        if (string.IsNullOrWhiteSpace(address))
        {
            throw new InvalidOperationException(
                "No D-Bus session bus is available, so Cinnamon's hotkey interface cannot be reached.");
        }

        var connection = new DBusConnection(address);
        try
        {
            await connection.ConnectAsync().ConfigureAwait(false);
            connection.AddMethodHandler(new TriggerHandler(this));

            var acquired = await connection
                .TryRequestNameAsync(BusName, RequestNameOptions.None)
                .WaitAsync(cancellationToken)
                .ConfigureAwait(false);
            if (!acquired)
            {
                throw new InvalidOperationException(
                    "Another ScreenCap instance already owns the hotkey interface.");
            }

            _connection = connection;
            return connection;
        }
        catch
        {
            connection.Dispose();
            throw;
        }
    }

    private static async Task<(bool Success, string Result)> EvalAsync(
        DBusConnection connection,
        string script,
        CancellationToken cancellationToken)
    {
        MessageBuffer message;
        using (var writer = connection.GetMessageWriter())
        {
            writer.WriteMethodCallHeader(
                destination: CinnamonServiceName,
                path: CinnamonObjectPath,
                @interface: CinnamonInterfaceName,
                member: "Eval",
                signature: "s");
            writer.WriteString(script);
            message = writer.CreateMessage();
        }

        return await connection
            .CallMethodAsync(
                message,
                static (Message reply, object? _) =>
                {
                    var reader = reply.GetBodyReader();
                    return (Success: reader.ReadBool(), Result: reader.ReadString());
                },
                null)
            .WaitAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    private static string BuildBindScript(string accelerator)
    {
        return
            "(function() {" +
            "  var name = '" + KeybindingName + "';" +
            "  var callback = function() {" +
            "    try {" +
            "      Gio.DBus.session.call(" +
            "        '" + BusName + "'," +
            "        '" + ObjectPath + "'," +
            "        '" + InterfaceName + "'," +
            "        'Trigger'," +
            "        null," +
            "        null," +
            "        Gio.DBusCallFlags.NONE," +
            "        -1," +
            "        null," +
            "        function(connection, result) {" +
            "          try { connection.call_finish(result); } catch (e) {}" +
            "        });" +
            "    } catch (e) {}" +
            "  };" +
            "  try {" +
            "    var manager = Main.keybindingManager;" +
            "    if (manager && typeof manager.addHotKeyArray === 'function') {" +
            "      return manager.addHotKeyArray(name, ['" + accelerator + "'], callback);" +
            "    }" +
            "    global.display.remove_keybinding(name);" +
            "    var id = global.display.add_custom_keybinding_full(name, ['" + accelerator + "'], 0, callback);" +
            "    return id !== 0 && id !== -1;" +
            "  } catch (e) {" +
            "    return false;" +
            "  }" +
            "})()";
    }

    private static string BuildRemoveScript()
    {
        return
            "(function() {" +
            "  var name = '" + KeybindingName + "';" +
            "  try {" +
            "    var manager = Main.keybindingManager;" +
            "    if (manager && typeof manager.removeHotKey === 'function') {" +
            "      manager.removeHotKey(name);" +
            "    }" +
            "    global.display.remove_keybinding(name);" +
            "  } catch (e) {}" +
            "  return true;" +
            "})()";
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
        _current = null;

        var connection = _connection;
        _connection = null;
        if (connection is null)
        {
            return;
        }

        try
        {
            // Remove the keybinding before dropping the bus name. This runs on
            // shutdown, so a short blocking wait is preferable to leaving an
            // orphaned accelerator behind in Cinnamon.
            Task.Run(async () =>
            {
                try
                {
                    await EvalAsync(connection, BuildRemoveScript(), CancellationToken.None)
                        .ConfigureAwait(false);
                }
                catch
                {
                    // The shell may already be shutting down.
                }
            }).Wait(TimeSpan.FromSeconds(1));
        }
        catch
        {
            // Best effort while shutting down.
        }
        finally
        {
            connection.Dispose();
        }
    }

    /// <summary>
    /// Handles the D-Bus call made by Cinnamon's keybinding callback.
    /// </summary>
    private sealed class TriggerHandler : IPathMethodHandler
    {
        private readonly CinnamonHotkeyService _service;

        public TriggerHandler(CinnamonHotkeyService service)
        {
            _service = service;
        }

        public string Path => ObjectPath;

        public bool HandlesChildPaths => false;

        public ValueTask HandleMethodAsync(MethodContext context)
        {
            if (context.Request.MemberIsSet &&
                context.Request.InterfaceIsSet &&
                string.Equals(context.Request.InterfaceAsString, InterfaceName, StringComparison.Ordinal) &&
                string.Equals(context.Request.MemberAsString, "Trigger", StringComparison.Ordinal))
            {
                _service.RaisePressed();

                if (!context.NoReplyExpected)
                {
                    using var writer = context.CreateReplyWriter(null);
                    context.Reply(writer.CreateMessage());
                }

                return default;
            }

            if (!context.NoReplyExpected)
            {
                context.ReplyUnknownMethodError();
            }

            return default;
        }
    }
}
