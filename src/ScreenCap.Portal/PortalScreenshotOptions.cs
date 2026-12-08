using Tmds.DBus.Protocol;

namespace ScreenCap.Portal;

internal enum PortalScreenshotRequest
{
    Screen,
    Area,
    ActiveWindow
}

/// <summary>
/// Screenshot target bits from the portal's AvailableTargets property.
/// </summary>
internal static class PortalScreenshotTarget
{
    public const uint Screen = 1;
    public const uint Window = 2;
    public const uint Area = 4;
    public const uint ActiveWindow = 8;
}

/// <summary>
/// Builds the options dictionary for a Screenshot call. Kept pure so the
/// version-specific choices can be unit tested.
/// </summary>
internal static class PortalScreenshotOptions
{
    public static Dictionary<string, VariantValue> Create(
        PortalScreenshotRequest request,
        uint interfaceVersion,
        uint availableTargets,
        string handleToken)
    {
        var options = new Dictionary<string, VariantValue>
        {
            ["handle_token"] = handleToken,
            ["modal"] = true
        };

        switch (request)
        {
            case PortalScreenshotRequest.Screen:
                options["interactive"] = false;
                if (HasTarget(interfaceVersion, availableTargets, PortalScreenshotTarget.Screen))
                {
                    options["target"] = PortalScreenshotTarget.Screen;
                }

                break;

            case PortalScreenshotRequest.Area:
                if (HasTarget(interfaceVersion, availableTargets, PortalScreenshotTarget.Area))
                {
                    options["interactive"] = false;
                    options["target"] = PortalScreenshotTarget.Area;
                }
                else
                {
                    options["interactive"] = true;
                }

                break;

            case PortalScreenshotRequest.ActiveWindow:
                if (HasTarget(interfaceVersion, availableTargets, PortalScreenshotTarget.ActiveWindow))
                {
                    options["interactive"] = false;
                    options["target"] = PortalScreenshotTarget.ActiveWindow;
                }
                else
                {
                    options["interactive"] = true;
                }

                break;

            default:
                throw new ArgumentOutOfRangeException(nameof(request));
        }

        return options;
    }

    private static bool HasTarget(uint interfaceVersion, uint availableTargets, uint target) =>
        interfaceVersion >= 3 && (availableTargets & target) != 0;
}
