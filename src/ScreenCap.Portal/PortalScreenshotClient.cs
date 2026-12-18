using ScreenCap.Core;
using Tmds.DBus.Protocol;

namespace ScreenCap.Portal;

/// <summary>
/// Calls org.freedesktop.portal.Screenshot. The portal shows its own dialog for
/// area/window requests and may ask the user for permission even for a screen
/// capture.
/// </summary>
internal sealed class PortalScreenshotClient
{
    private readonly IPortalConnection _connection;
    private uint _version;
    private uint _availableTargets;

    public PortalScreenshotClient(IPortalConnection connection)
    {
        _connection = connection;
    }

    public uint Version => _version;

    /// <summary>
    /// True when the portal can ask for a region or window target directly,
    /// without falling back to a one-shot interactive screenshot dialog.
    /// </summary>
    public bool SupportsTargetSelection =>
        _version >= 3 &&
        (_availableTargets & (PortalScreenshotTarget.Area | PortalScreenshotTarget.ActiveWindow)) ==
        (PortalScreenshotTarget.Area | PortalScreenshotTarget.ActiveWindow);

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        _version = await _connection
            .GetInterfaceVersionAsync(PortalConnection.ScreenshotInterface, cancellationToken)
            .ConfigureAwait(false);

        if (_version == 0)
        {
            throw new PortalException(
                PortalErrorCode.Unavailable,
                "The desktop's screenshot portal is not available. " +
                "Install xdg-desktop-portal and a portal backend for your desktop " +
                "(for example xdg-desktop-portal-gnome or xdg-desktop-portal-kde).");
        }

        _availableTargets = 0;
        if (_version >= 3)
        {
            try
            {
                _availableTargets = await _connection
                    .GetUInt32PropertyAsync(
                        PortalConnection.ScreenshotInterface,
                        "AvailableTargets",
                        cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (PortalException)
            {
                // A v3 interface without the property is unusual; fall back to
                // the interactive options rather than failing startup.
                _availableTargets = 0;
            }
        }
    }

    public async Task<CaptureFrame> CaptureFullScreenAsync(CancellationToken cancellationToken = default)
    {
        var frame = await CaptureAsync(PortalScreenshotRequest.Screen, allowCancel: false, cancellationToken)
            .ConfigureAwait(false);

        return frame ?? throw new PortalException(
            PortalErrorCode.InvalidResponse,
            "The desktop portal returned no screenshot.");
    }

    public Task<CaptureFrame?> CaptureAreaAsync(CancellationToken cancellationToken = default) =>
        CaptureAsync(PortalScreenshotRequest.Area, allowCancel: true, cancellationToken);

    public Task<CaptureFrame?> CaptureActiveWindowAsync(CancellationToken cancellationToken = default) =>
        CaptureAsync(PortalScreenshotRequest.ActiveWindow, allowCancel: true, cancellationToken);

    private async Task<CaptureFrame?> CaptureAsync(
        PortalScreenshotRequest request,
        bool allowCancel,
        CancellationToken cancellationToken)
    {
        var response = await _connection.CallRequestAsync(
            interfaceName: PortalConnection.ScreenshotInterface,
            member: "Screenshot",
            signature: "sa{sv}",
            writeArguments: (ref MessageWriter writer, string token) =>
            {
                writer.WriteString(string.Empty);
                writer.WriteDictionary(
                    PortalScreenshotOptions.Create(request, _version, _availableTargets, token));
            },
            cancellationToken: cancellationToken).ConfigureAwait(false);

        switch (response.Code)
        {
            case 0:
                break;
            case 1 when allowCancel:
                return null;
            case 1:
                throw new PortalException(
                    PortalErrorCode.Cancelled,
                    "The desktop cancelled the screenshot request.");
            default:
                throw new PortalException(
                    PortalErrorCode.Failed,
                    $"The desktop could not take the screenshot (portal response {response.Code}).");
        }

        if (!response.Results.TryGetValue("uri", out var uriValue) ||
            uriValue.Type != VariantValueType.String)
        {
            throw new PortalException(
                PortalErrorCode.InvalidResponse,
                "The desktop portal did not return a screenshot file.");
        }

        var uriText = uriValue.GetString();
        if (!Uri.TryCreate(uriText, UriKind.Absolute, out var uri) || !uri.IsFile)
        {
            throw new PortalException(
                PortalErrorCode.InvalidResponse,
                "The desktop portal returned an unsupported screenshot location.");
        }

        var path = uri.LocalPath;
        byte[] bytes;
        try
        {
            bytes = await Task.Run(() => File.ReadAllBytes(path), cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new PortalException(
                PortalErrorCode.InvalidResponse,
                "The portal screenshot could not be read: " + ex.Message,
                ex);
        }

        try
        {
            return await Task.Run(() => PortalImageDecoder.Decode(bytes), cancellationToken)
                .ConfigureAwait(false);
        }
        finally
        {
            TryDeletePortalFile(path);
        }
    }

    /// <summary>
    /// The portal writes a temporary file for each capture. Delete it, but only
    /// when it is inside a directory the portal is expected to use, so a
    /// misbehaving service cannot make the app delete arbitrary files.
    /// </summary>
    private static void TryDeletePortalFile(string path)
    {
        try
        {
            if (!File.Exists(path))
            {
                return;
            }

            var fullPath = Path.GetFullPath(path);
            var runtimeDirectory = Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR");
            var tempDirectory = Path.GetFullPath(Path.GetTempPath());

            var safe =
                (!string.IsNullOrWhiteSpace(runtimeDirectory) &&
                 IsUnder(fullPath, Path.GetFullPath(runtimeDirectory))) ||
                IsUnder(fullPath, tempDirectory);

            if (safe)
            {
                File.Delete(fullPath);
            }
        }
        catch
        {
            // Deleting the temporary file is best effort.
        }
    }

    private static bool IsUnder(string path, string directory)
    {
        var normalizedDirectory = directory.TrimEnd(Path.DirectorySeparatorChar);
        return path.Length > normalizedDirectory.Length + 1 &&
               path.StartsWith(normalizedDirectory + Path.DirectorySeparatorChar, StringComparison.Ordinal);
    }
}
