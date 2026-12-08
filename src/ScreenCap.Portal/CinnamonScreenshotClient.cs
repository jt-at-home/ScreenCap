using ScreenCap.Core;
using Tmds.DBus.Protocol;

namespace ScreenCap.Portal;

/// <summary>
/// Cinnamon's own screenshot interface. Used as an opt-in substitute for the
/// portal's interactive region/window capture when the installed portal backend
/// ignores the interactive option (for example xdg-desktop-portal-xapp 1.1.3).
/// </summary>
internal sealed class CinnamonScreenshotClient : IDisposable
{
    private const string ServiceName = "org.gnome.Shell.Screenshot";
    private const string ObjectPath = "/org/gnome/Shell/Screenshot";
    private const string InterfaceName = "org.gnome.Shell.Screenshot";
    private const string BusServiceName = "org.freedesktop.DBus";
    private const string BusObjectPath = "/org/freedesktop/DBus";
    private const string BusInterfaceName = "org.freedesktop.DBus";
    private const string CinnamonServiceName = "org.Cinnamon";
    private const string CinnamonObjectPath = "/org/Cinnamon";
    private const string CinnamonInterfaceName = "org.Cinnamon";

    private const string FocusedWindowRectScript =
        "var w = global.display.focus_window; " +
        "w ? (function(){ var r = w.get_frame_rect(); " +
        "return r.x + \",\" + r.y + \",\" + r.width + \",\" + r.height; })() : \"\"";

    private delegate void ShellArgumentsWriter(ref MessageWriter writer);

    private readonly DBusConnection _connection;
    private bool _disposed;

    private CinnamonScreenshotClient(DBusConnection connection)
    {
        _connection = connection;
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
            var client = new CinnamonScreenshotClient(connection);
            if (!await client.IsAvailableAsync(cancellationToken).ConfigureAwait(false))
            {
                throw new PortalException(
                    PortalErrorCode.Unavailable,
                    "Cinnamon's screenshot interface (org.gnome.Shell.Screenshot) is not available in this session.");
            }

            return client;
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
            var owner = await CallAsync(
                destination: BusServiceName,
                path: BusObjectPath,
                interfaceName: BusInterfaceName,
                member: "GetNameOwner",
                signature: "s",
                writeArguments: (ref MessageWriter writer) => writer.WriteString(ServiceName),
                reader: static (Message message, object? _) => message.GetBodyReader().ReadString(),
                cancellationToken: cancellationToken).ConfigureAwait(false);

            return !string.IsNullOrWhiteSpace(owner);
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
        try
        {
            selection = await CallAsync(
                destination: ServiceName,
                path: ObjectPath,
                interfaceName: InterfaceName,
                member: "SelectArea",
                signature: string.Empty,
                writeArguments: null,
                reader: static (Message message, object? _) =>
                {
                    var reader = message.GetBodyReader();
                    return (reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32());
                },
                cancellationToken: cancellationToken).ConfigureAwait(false);
        }
        catch (PortalException ex) when (ex.Code == PortalErrorCode.Cancelled)
        {
            return null;
        }

        if (selection.Width <= 0 || selection.Height <= 0)
        {
            return null;
        }

        return new ScreenRect(selection.X, selection.Y, selection.Width, selection.Height);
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
                destination: ServiceName,
                path: ObjectPath,
                interfaceName: InterfaceName,
                member: "ScreenshotArea",
                signature: "iiiibs",
                writeArguments: (ref MessageWriter writer) =>
                {
                    writer.WriteInt32(area.X);
                    writer.WriteInt32(area.Y);
                    writer.WriteInt32(area.Width);
                    writer.WriteInt32(area.Height);
                    writer.WriteBool(false);
                    writer.WriteString(path);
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
            var result = await CallAsync(
                destination: CinnamonServiceName,
                path: CinnamonObjectPath,
                interfaceName: CinnamonInterfaceName,
                member: "Eval",
                signature: "s",
                writeArguments: (ref MessageWriter writer) =>
                    writer.WriteString(FocusedWindowRectScript),
                reader: static (Message message, object? _) =>
                {
                    var reader = message.GetBodyReader();
                    return (Success: reader.ReadBool(), Result: reader.ReadString());
                },
                cancellationToken: timeout.Token).ConfigureAwait(false);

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
                destination: ServiceName,
                path: ObjectPath,
                interfaceName: InterfaceName,
                member: "ScreenshotWindow",
                signature: "bbbs",
                writeArguments: (ref MessageWriter writer) =>
                {
                    writer.WriteBool(false);
                    writer.WriteBool(false);
                    writer.WriteBool(false);
                    writer.WriteString(path);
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
}
