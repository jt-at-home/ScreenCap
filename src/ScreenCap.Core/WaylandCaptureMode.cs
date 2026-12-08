namespace ScreenCap.Core;

/// <summary>
/// How ScreenCap performs region and window captures on Wayland.
/// Full-screen captures always use the desktop portal.
/// </summary>
public enum WaylandCaptureMode
{
    /// <summary>
    /// Ask the desktop portal; on a portal that supports interactive selection
    /// this shows the desktop's own region/window chooser.
    /// </summary>
    Portal,

    /// <summary>
    /// Use Cinnamon's native screenshot interface. Useful when the installed
    /// portal backend ignores the interactive option (for example
    /// xdg-desktop-portal-xapp 1.1.3).
    /// </summary>
    Cinnamon
}
