namespace ScreenCap.Core;

/// <summary>
/// How ScreenCap performs region and window captures on Wayland.
/// Full-screen captures always use the desktop portal.
/// </summary>
public enum WaylandCaptureMode
{
    /// <summary>
    /// Use the desktop portal when it supports asking for a region/window
    /// directly. On Cinnamon sessions whose portal only offers a one-shot
    /// interactive capture (which opens Cinnamon's own screenshot app), use
    /// Cinnamon's area/window selector instead.
    /// </summary>
    Automatic,

    /// <summary>
    /// Ask the desktop portal; on a portal that supports interactive selection
    /// this shows the desktop's own region/window chooser.
    /// </summary>
    Portal,

    /// <summary>
    /// Use Cinnamon's native screenshot interface. This shows Cinnamon's area
    /// selector and captures the focused window, and allows the countdown to
    /// start after a region is selected.
    /// </summary>
    Cinnamon
}
