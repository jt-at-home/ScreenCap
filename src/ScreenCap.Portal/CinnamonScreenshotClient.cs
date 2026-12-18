using ScreenCap.Core;
using Tmds.DBus.Protocol;

namespace ScreenCap.Portal;

/// <summary>
/// Cinnamon's own screenshot interface. Used as an opt-in substitute for the
/// portal's interactive region/window capture when the installed portal backend
/// ignores the interactive option or the desktop needs the deferred
/// select-then-countdown behavior.
/// </summary>
/// <remarks>
/// Cinnamon 6.8 moved the screenshot service from
/// <c>org.gnome.Shell.Screenshot</c> to <c>org.cinnamon.Screenshot</c> and
/// changed the argument lists of <c>ScreenshotArea</c> and
/// <c>ScreenshotWindow</c>. Both interfaces are supported here so the setting
/// keeps working on older Cinnamon Wayland sessions too.
/// </remarks>
internal sealed class CinnamonScreenshotClient : IDisposable
{
    private const string CinnamonServiceName = "org.cinnamon.Screenshot";
    private const string CinnamonObjectPath = "/org/cinnamon/Screenshot";
    private const string CinnamonInterfaceName = "org.cinnamon.Screenshot";
    private const string LegacyServiceName = "org.gnome.Shell.Screenshot";
    private const string LegacyObjectPath = "/org/gnome/Shell/Screenshot";
    private const string LegacyInterfaceName = "org.gnome.Shell.Screenshot";
    private const string BusServiceName = "org.freedesktop.DBus";
    private const string BusObjectPath = "/org/freedesktop/DBus";
    private const string BusInterfaceName = "org.freedesktop.DBus";
    private const string CinnamonEvalServiceName = "org.Cinnamon";
    private const string CinnamonEvalObjectPath = "/org/Cinnamon";
    private const string CinnamonEvalInterfaceName = "org.Cinnamon";

    private const string FocusedWindowRectScript =
        "var w = global.display.focus_window; " +
        "w ? (function(){ var r = w.get_frame_rect(); " +
        "return r.x + \",\" + r.y + \",\" + r.width + \",\" + r.height; })() : \"\"";

    private const string ShowRegionHintScript = """
        (function() {
            try {
                var St = imports.gi.St;
                var GLib = imports.gi.GLib;
                if (Main._screencapRegionHintActors) {
                    Main._screencapRegionHintActors.forEach(function(actor) { actor.destroy(); });
                    Main._screencapRegionHintActors = null;
                }
                if (Main._screencapRegionHintTimeout) {
                    GLib.source_remove(Main._screencapRegionHintTimeout);
                    Main._screencapRegionHintTimeout = 0;
                }
                var monitors = Main.layoutManager.monitors;
                var hintActors = [];
                for (var i = 0; i < monitors.length; i++) {
                    var monitor = monitors[i];
                    var label = new St.Label({
                        text: 'ScreenCap: select the region to capture now  •  Esc cancels',
                        style: 'color: #F4F5F7; font-size: 13px; font-weight: bold;',
                        reactive: false
                    });
                    var toast = new St.Bin({
                        child: label,
                        reactive: false,
                        can_focus: false,
                        style: 'background-color: rgba(17, 19, 24, 0.92); border: 1px solid rgba(255, 255, 255, 0.18); border-radius: 18px; padding: 8px 16px;'
                    });
                    Main.uiGroup.add_actor(toast);
                    var preferredWidth = toast.get_preferred_width(-1)[1];
                    var preferredHeight = toast.get_preferred_height(-1)[1];
                    toast.set_size(preferredWidth, preferredHeight);
                    toast.set_position(
                        monitor.x + Math.floor((monitor.width - preferredWidth) / 2),
                        monitor.y + 16);
                    hintActors.push(toast);
                }
                Main._screencapRegionHintActors = hintActors;
                Main._screencapRegionHintTimeout = GLib.timeout_add_seconds(
                    GLib.PRIORITY_DEFAULT,
                    120,
                    function() {
                        try {
                            if (Main._screencapRegionHintActors) {
                                Main._screencapRegionHintActors.forEach(function(actor) { actor.destroy(); });
                                Main._screencapRegionHintActors = null;
                            }
                        } catch (e) {}
                        Main._screencapRegionHintTimeout = 0;
                        return false;
                    });
                return true;
            } catch (e) {
                return false;
            }
        })()
        """;

    private const string HideRegionHintScript = """
        (function() {
            try {
                var GLib = imports.gi.GLib;
                if (Main._screencapRegionHintActors) {
                    Main._screencapRegionHintActors.forEach(function(actor) { actor.destroy(); });
                    Main._screencapRegionHintActors = null;
                }
                if (Main._screencapRegionHintTimeout) {
                    GLib.source_remove(Main._screencapRegionHintTimeout);
                    Main._screencapRegionHintTimeout = 0;
                }
                return true;
            } catch (e) {
                return false;
            }
        })()
        """;

    private delegate void ShellArgumentsWriter(ref MessageWriter writer);

    private readonly DBusConnection _connection;
    private readonly ScreenshotEndpoint _endpoint;
    private bool _disposed;

    private CinnamonScreenshotClient(DBusConnection connection, ScreenshotEndpoint endpoint)
    {
        _connection = connection;
        _endpoint = endpoint;
    }

    public static bool IsCinnamonSession
    {
        get
        {
            var desktop = Environment.GetEnvironmentVariable("XDG_CURRENT_DESKTOP");
            return desktop is not null &&
                   desktop
                       .Split(':', StringSplitOptions.RemoveEmptyEntries)
                       .Any(value => value.Contains("cinnamon", StringComparison.OrdinalIgnoreCase));
        }
    }

    /// <summary>
    /// True when the selected interface uses the Cinnamon 6.8 argument lists
    /// rather than the legacy GNOME Shell compatible ones.
    /// </summary>
    public bool IsModernInterface => _endpoint.Dialect == ScreenshotDialect.Cinnamon;

    public static async Task<CinnamonScreenshotClient> CreateAsync(CancellationToken cancellationToken = default)
    {
        var address = DBusAddress.Session;
        if (string.IsNullOrWhiteSpace(address))
        {
            throw new PortalException(
                PortalErrorCode.Unavailable,
                "No D-Bus session bus is available, so Cinnamon's screenshot interface cannot be reached.");
        }

        var connection = new DBusConnection(address);
        try
        {
            await connection.ConnectAsync().ConfigureAwait(false);
            var endpoint = await DetectEndpointAsync(connection, cancellationToken).ConfigureAwait(false);
            if (endpoint is null)
            {
                throw new PortalException(
                    PortalErrorCode.Unavailable,
                    "Cinnamon's screenshot interface (org.cinnamon.Screenshot) is not available in this session.");
            }

            return new CinnamonScreenshotClient(connection, endpoint.Value);
        }
        catch
        {
            connection.Dispose();
            throw;
        }
    }

    public async Task<bool> IsAvailableAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            return await IsServiceOwnedAsync(_connection, _endpoint.ServiceName, cancellationToken)
                .ConfigureAwait(false);
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Shows Cinnamon's area selector and returns the chosen rectangle, or
    /// null when the user cancels.
    /// </summary>
    public async Task<ScreenRect?> SelectAreaAsync(CancellationToken cancellationToken = default)
    {
        (int X, int Y, int Width, int Height) selection;
        var selectionTask = CallAsync(
            destination: _endpoint.ServiceName,
            path: _endpoint.ObjectPath,
            interfaceName: _endpoint.InterfaceName,
            member: "SelectArea",
            signature: string.Empty,
            writeArguments: null,
            reader: static (Message message, object? _) =>
            {
                var reader = message.GetBodyReader();
                return (reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32());
            },
            cancellationToken: cancellationToken);

        // The hint has to be added after SelectArea raises its modal selector,
        // so start the selection first and then publish the banner above it.
        await ShowRegionHintAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            selection = await selectionTask.ConfigureAwait(false);
        }
        catch (PortalException ex) when (ex.Code == PortalErrorCode.Cancelled)
        {
            return null;
        }
        finally
        {
            // Remove the hint before the caller shows its countdown or takes
            // the capture, so the banner can never end up in the image.
            await HideRegionHintAsync().ConfigureAwait(false);
        }

        if (selection.Width <= 0 || selection.Height <= 0)
        {
            return null;
        }

        return new ScreenRect(selection.X, selection.Y, selection.Width, selection.Height);
    }

    /// <summary>
    /// Shows Cinnamon's window picker and returns the chosen window id, or
    /// null when the user cancels. Only the modern Cinnamon interface supports
    /// this call.
    /// </summary>
    public async Task<ulong?> SelectWindowAsync(CancellationToken cancellationToken = default)
    {
        if (!IsModernInterface)
        {
            throw new PortalException(
                PortalErrorCode.Unavailable,
                "Window selection is not provided by this Cinnamon version.");
        }

        ulong windowId;
        try
        {
            windowId = await CallAsync(
                destination: _endpoint.ServiceName,
                path: _endpoint.ObjectPath,
                interfaceName: _endpoint.InterfaceName,
                member: "SelectWindow",
                signature: string.Empty,
                writeArguments: null,
                reader: static (Message message, object? _) => message.GetBodyReader().ReadUInt64(),
                cancellationToken: cancellationToken).ConfigureAwait(false);
        }
        catch (PortalException ex) when (ex.Code == PortalErrorCode.Cancelled)
        {
            return null;
        }

        return windowId == 0 ? null : windowId;
    }

    /// <summary>
    /// Captures a screen rectangle using Cinnamon's screenshot interface. The
    /// caller can run the countdown first, so the area is captured live at the
    /// end of the delay.
    /// </summary>
    public async Task<CaptureFrame> CaptureAreaAsync(
        ScreenRect area,
        CancellationToken cancellationToken = default)
    {
        var path = CreateTemporaryPath();
        using var timeout = CreateCaptureTimeout(cancellationToken);
        try
        {
            var result = await CallAsync(
                destination: _endpoint.ServiceName,
                path: _endpoint.ObjectPath,
                interfaceName: _endpoint.InterfaceName,
                member: "ScreenshotArea",
                signature: IsModernInterface ? "iiiibsb" : "iiiibs",
                writeArguments: (ref MessageWriter writer) =>
                {
                    writer.WriteInt32(area.X);
                    writer.WriteInt32(area.Y);
                    writer.WriteInt32(area.Width);
                    writer.WriteInt32(area.Height);
                    writer.WriteBool(false);
                    writer.WriteString(path);
                    if (IsModernInterface)
                    {
                        writer.WriteBool(false);
                    }
                },
                reader: ReadFileResult,
                cancellationToken: timeout.Token).ConfigureAwait(false);

            return ReadCapturedFile(result, path);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new PortalException(
                PortalErrorCode.Failed,
                "Cinnamon did not return the screenshot in time.");
        }
        finally
        {
            TryDelete(path);
        }
    }

    /// <summary>
    /// Selects an area and captures it immediately.
    /// </summary>
    public async Task<CaptureFrame?> CaptureAreaAsync(CancellationToken cancellationToken = default)
    {
        var selection = await SelectAreaAsync(cancellationToken).ConfigureAwait(false);
        if (selection is null)
        {
            return null;
        }

        return await CaptureAreaAsync(selection.Value, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Returns the focused window's frame rectangle, used to outline the target
    /// window during a delayed capture. Returns null when Cinnamon cannot
    /// provide it (Eval disabled, no focused window, ...).
    /// </summary>
    public async Task<ScreenRect?> GetFocusedWindowRectAsync(CancellationToken cancellationToken = default)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(2));
        try
        {
            var result = await EvalAsync(FocusedWindowRectScript, timeout.Token)
                .ConfigureAwait(false);

            return result.Success ? ParseWindowRect(result.Result) : null;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return null;
        }
        catch (PortalException)
        {
            return null;
        }
    }

    private async Task ShowRegionHintAsync(CancellationToken cancellationToken)
    {
        try
        {
            await EvalAsync(ShowRegionHintScript, cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            // The hint is informative; never let it break region selection.
        }
    }

    private async Task HideRegionHintAsync()
    {
        try
        {
            await EvalAsync(HideRegionHintScript, CancellationToken.None).ConfigureAwait(false);
        }
        catch
        {
            // Best effort while the selection is ending.
        }
    }

    private Task<(bool Success, string Result)> EvalAsync(
        string script,
        CancellationToken cancellationToken) =>
        CallAsync(
            destination: CinnamonEvalServiceName,
            path: CinnamonEvalObjectPath,
            interfaceName: CinnamonEvalInterfaceName,
            member: "Eval",
            signature: "s",
            writeArguments: (ref MessageWriter writer) => writer.WriteString(script),
            reader: static (Message message, object? _) =>
            {
                var reader = message.GetBodyReader();
                return (Success: reader.ReadBool(), Result: reader.ReadString());
            },
            cancellationToken: cancellationToken);

    private static ScreenRect? ParseWindowRect(string text)
    {
        text = text.Trim();
        if (text.Length >= 2 && text[0] == '"' && text[^1] == '"')
        {
            text = text[1..^1];
        }

        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var parts = text.Split(',');
        if (parts.Length != 4 ||
            !int.TryParse(parts[0], out var x) ||
            !int.TryParse(parts[1], out var y) ||
            !int.TryParse(parts[2], out var width) ||
            !int.TryParse(parts[3], out var height) ||
            width <= 0 ||
            height <= 0)
        {
            return null;
        }

        return new ScreenRect(x, y, width, height);
    }

    /// <summary>
    /// Captures the currently focused window using Cinnamon's screenshot
    /// interface. ScreenCap hides itself before calling this, so the target is
    /// the window that was focused before.
    /// </summary>
    public async Task<CaptureFrame?> CaptureActiveWindowAsync(CancellationToken cancellationToken = default)
    {
        var path = CreateTemporaryPath();
        using var timeout = CreateCaptureTimeout(cancellationToken);
        try
        {
            var result = await CallAsync(
                destination: _endpoint.ServiceName,
                path: _endpoint.ObjectPath,
                interfaceName: _endpoint.InterfaceName,
                member: "ScreenshotWindow",
                signature: IsModernInterface ? "bbsb" : "bbbs",
                writeArguments: (ref MessageWriter writer) =>
                {
                    writer.WriteBool(false);
                    writer.WriteBool(false);
                    if (IsModernInterface)
                    {
                        writer.WriteString(path);
                        writer.WriteBool(false);
                    }
                    else
                    {
                        writer.WriteBool(false);
                        writer.WriteString(path);
                    }
                },
                reader: ReadFileResult,
                cancellationToken: timeout.Token).ConfigureAwait(false);

            return ReadCapturedFile(result, path);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new PortalException(
                PortalErrorCode.Failed,
                "Cinnamon did not return the screenshot in time.");
        }
        finally
        {
            TryDelete(path);
        }
    }

    /// <summary>
    /// Captures a specific window by id. Used when the window was chosen in
    /// Cinnamon's picker instead of following focus.
    /// </summary>
    public async Task<CaptureFrame?> CaptureWindowAsync(
        ulong windowId,
        CancellationToken cancellationToken = default)
    {
        if (!IsModernInterface)
        {
            throw new PortalException(
                PortalErrorCode.Unavailable,
                "Window selection is not provided by this Cinnamon version.");
        }

        var path = CreateTemporaryPath();
        using var timeout = CreateCaptureTimeout(cancellationToken);
        try
        {
            var result = await CallAsync(
                destination: _endpoint.ServiceName,
                path: _endpoint.ObjectPath,
                interfaceName: _endpoint.InterfaceName,
                member: "ScreenshotWindowById",
                signature: "tbbsb",
                writeArguments: (ref MessageWriter writer) =>
                {
                    writer.WriteUInt64(windowId);
                    writer.WriteBool(false);
                    writer.WriteBool(false);
                    writer.WriteString(path);
                    writer.WriteBool(false);
                },
                reader: ReadFileResult,
                cancellationToken: timeout.Token).ConfigureAwait(false);

            return ReadCapturedFile(result, path);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new PortalException(
                PortalErrorCode.Failed,
                "Cinnamon did not return the screenshot in time.");
        }
        finally
        {
            TryDelete(path);
        }
    }

    private static (bool Success, string FileName) ReadFileResult(Message message, object? _)
    {
        var reader = message.GetBodyReader();
        var success = reader.ReadBool();
        var fileName = reader.ReadString();
        return (success, fileName);
    }

    private static CaptureFrame ReadCapturedFile((bool Success, string FileName) result, string requestedPath)
    {
        var file = string.IsNullOrWhiteSpace(result.FileName) ? requestedPath : result.FileName;
        if (!result.Success || !File.Exists(file))
        {
            var actual = File.Exists(requestedPath) ? requestedPath : file;
            if (!File.Exists(actual))
            {
                throw new PortalException(
                    PortalErrorCode.Failed,
                    "Cinnamon did not return a screenshot file.");
            }

            file = actual;
        }

        try
        {
            return PortalImageDecoder.Decode(File.ReadAllBytes(file));
        }
        catch (PortalException)
        {
            throw;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new PortalException(
                PortalErrorCode.Failed,
                "Cinnamon's screenshot could not be read: " + ex.Message,
                ex);
        }
        finally
        {
            if (!string.Equals(file, requestedPath, StringComparison.Ordinal))
            {
                TryDelete(file);
            }
        }
    }

    private async Task<T> CallAsync<T>(
        string destination,
        string path,
        string interfaceName,
        string member,
        string signature,
        ShellArgumentsWriter? writeArguments,
        MessageValueReader<T> reader,
        CancellationToken cancellationToken)
    {
        try
        {
            MessageBuffer message;
            var writer = _connection.GetMessageWriter();
            try
            {
                writer.WriteMethodCallHeader(
                    destination: destination,
                    path: path,
                    @interface: interfaceName,
                    member: member,
                    signature: signature);

                writeArguments?.Invoke(ref writer);
                message = writer.CreateMessage();
            }
            finally
            {
                writer.Dispose();
            }

            return await _connection
                .CallMethodAsync(message, reader, null)
                .WaitAsync(cancellationToken)
                .ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (DBusErrorReplyException ex) when (IsUnavailableError(ex.ErrorName))
        {
            throw new PortalException(
                PortalErrorCode.Unavailable,
                "Cinnamon's screenshot interface is not available: " + ex.ErrorMessage,
                ex);
        }
        catch (DBusErrorReplyException ex)
        {
            if (ex.ErrorMessage.Contains("cancel", StringComparison.OrdinalIgnoreCase) ||
                ex.ErrorName.Contains("cancel", StringComparison.OrdinalIgnoreCase))
            {
                throw new PortalException(
                    PortalErrorCode.Cancelled,
                    "The Cinnamon screenshot selection was cancelled.",
                    ex);
            }

            throw new PortalException(
                PortalErrorCode.Failed,
                "Cinnamon's screenshot call failed: " + ex.ErrorMessage,
                ex);
        }
        catch (DBusConnectionException ex)
        {
            throw new PortalException(
                PortalErrorCode.Unavailable,
                "The connection to Cinnamon's screenshot interface was lost: " + ex.Message,
                ex);
        }
        catch (Exception ex) when (ex is not PortalException)
        {
            throw new PortalException(
                PortalErrorCode.Failed,
                "Cinnamon's screenshot call failed: " + ex.Message,
                ex);
        }
    }

    private static async Task<ScreenshotEndpoint?> DetectEndpointAsync(
        DBusConnection connection,
        CancellationToken cancellationToken)
    {
        if (await IsServiceOwnedAsync(connection, CinnamonServiceName, cancellationToken).ConfigureAwait(false))
        {
            return new ScreenshotEndpoint(
                CinnamonServiceName,
                CinnamonObjectPath,
                CinnamonInterfaceName,
                ScreenshotDialect.Cinnamon);
        }

        if (await IsServiceOwnedAsync(connection, LegacyServiceName, cancellationToken).ConfigureAwait(false))
        {
            return new ScreenshotEndpoint(
                LegacyServiceName,
                LegacyObjectPath,
                LegacyInterfaceName,
                ScreenshotDialect.Legacy);
        }

        return null;
    }

    private static async Task<bool> IsServiceOwnedAsync(
        DBusConnection connection,
        string serviceName,
        CancellationToken cancellationToken)
    {
        try
        {
            MessageBuffer message;
            using (var writer = connection.GetMessageWriter())
            {
                writer.WriteMethodCallHeader(
                    destination: BusServiceName,
                    path: BusObjectPath,
                    @interface: BusInterfaceName,
                    member: "GetNameOwner",
                    signature: "s");
                writer.WriteString(serviceName);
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
    }

    private static bool IsUnavailableError(string errorName) =>
        errorName is
            "org.freedesktop.DBus.Error.ServiceUnknown" or
            "org.freedesktop.DBus.Error.NameHasNoOwner" or
            "org.freedesktop.DBus.Error.UnknownInterface" or
            "org.freedesktop.DBus.Error.UnknownMethod";

    private static CancellationTokenSource CreateCaptureTimeout(CancellationToken cancellationToken)
    {
        var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));
        return timeout;
    }

    private static string CreateTemporaryPath()
    {
        var runtimeDirectory = Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR");
        var directory = !string.IsNullOrWhiteSpace(runtimeDirectory) && Directory.Exists(runtimeDirectory)
            ? runtimeDirectory
            : Path.GetTempPath();

        return Path.Combine(directory, "screencap-cinnamon-" + Guid.NewGuid().ToString("N") + ".png");
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch
        {
            // Best effort.
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _connection.Dispose();
    }

    private enum ScreenshotDialect
    {
        Cinnamon,
        Legacy
    }

    private readonly record struct ScreenshotEndpoint(
        string ServiceName,
        string ObjectPath,
        string InterfaceName,
        ScreenshotDialect Dialect);
}
