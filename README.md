# ScreenCap

A custom Linux screen-capture desktop tool written entirely in **C# / .NET 10**, with an
Avalonia desktop UI and native capture on both X11 and Wayland: direct X11 capture through
`libX11.so.6` P/Invoke, and Wayland capture through the desktop's xdg-desktop-portal.

On X11 no external screenshot utility is used: `XGetImage` is called directly and the
resulting XImage is converted to BGRA in managed code. On Wayland the compositor only
exposes capture through the portal, so the portal backend takes the screenshot and hands
ScreenCap a file to decode.

## Features

- Capture the whole screen (all monitors)
- Region capture: drag over a frozen screenshot on X11, or use the desktop's screenshot
  dialog on Wayland
- Capture the active window, or pick one in the desktop's dialog on Wayland
- Optional 3/5/10-second countdown
- Preview, PNG **Save**, **Save As**, and image **Copy** to the system clipboard
- **Clear capture** button beside the delay dropdown to discard the current image
- Annotation editor: boxes, ellipses/circles, lines, arrows, and text
- Five annotation colors: red, blue, green, white, black
- Annotation size selector (1–5) for line thickness and text size
- Arrowheads scale with the arrow's line thickness
- Undo and clear annotations; annotations are flattened into saved/copied images
- Configurable global hotkey (default `Ctrl+Shift+S`); `XGrabKey` on X11, the
  GlobalShortcuts portal on Wayland where the desktop provides it
- Optional system tray mode that keeps the app and hotkey running after the
  window is closed or minimized
- Persistent settings

## Requirements

- Linux with an **X11** or **Wayland** session.
- .NET 10 SDK, or .NET 11 SDK with the pinned `global.json`.
- X11: the X11 client runtime library `libX11.so.6` (Debian/Ubuntu/Mint package `libx11-6`).
- Wayland: XWayland for the UI (Avalonia 12 has no native Wayland backend), plus
  `xdg-desktop-portal`, a backend for your desktop (`xdg-desktop-portal-gnome`,
  `xdg-desktop-portal-kde`, `xdg-desktop-portal-xapp`, …) and a D-Bus session bus.
  Global hotkeys additionally need the `org.freedesktop.portal.GlobalShortcuts` interface.

## Build and run

```bash
./scripts/build.sh
./scripts/run.sh
```

`build.sh` restores, builds Release, and runs all tests. `run.sh` starts the app with
`dotnet run`.

To produce a publish folder:

```bash
./scripts/publish.sh
# artifacts/publish/linux-x64/
```

Run the published executable:

```bash
./artifacts/publish/linux-x64/ScreenCap
```

To exercise the Wayland/portal path from an X11 session (useful for development), set:

```bash
SCREENCAP_CAPTURE_BACKEND=portal ./scripts/run.sh
```

## Using the app

- **Capture screen** — captures the whole desktop: the X11 virtual root on X11, or the
  portal's full-screen capture on Wayland.
- **Capture region** — on X11, freezes the screen, opens a full-screen selector, and crops
  the selected rectangle. Drag in any direction. `Enter` accepts; `Esc` cancels. On
  Wayland the desktop's screenshot dialog chooses the area.
- **Capture window** — on X11, captures the focused window's visible screen area. The
  global hotkey is the most reliable way to use this: focus the target, then press the
  hotkey. When started from the button, ScreenCap hides itself and waits briefly for
  focus to return to the previous window. With a delay, the active window is resolved
  **after** the countdown, so you can change focus while it runs. The capture uses the
  client window plus its visible WM frame extents, excluding the WM's invisible
  resize/shadow margin. On Wayland the portal captures the active window, or the
  desktop's dialog lets you pick one.
- **Delay** — on X11, for screen and window captures, shows a countdown before capture.
  For region captures, the selector opens immediately and the countdown runs while
  you drag. As soon as you finish selecting, the full-screen selector closes, a thin
  selection frame remains around the region, and the remaining countdown continues in
  a small window. That leaves the desktop interactive, so you can right-click and open
  context menus before the capture. At the end, ScreenCap captures the selected area
  from the **live screen** — not the frozen image used for selecting. If the countdown
  expires before you finish selecting, the selector stays open and captures as soon
  as you release a valid selection. Timed screen and window captures show the same
  thin frame around the screen or current active window; the window frame follows
  focus changes and is hidden just before the capture. On Wayland the countdown runs
  first and then the portal capture (and its dialog) starts.
- **Annotate** — after a capture, the annotation toolbar appears above the preview.
  Choose **Box**, **Ellipse**, **Line**, **Arrow**, or **Text**, pick a color, then draw
  over the image. The **Size** selector (1–5) scales line thickness and text size for
  new annotations. Hold **Shift** while dragging Box/Ellipse to constrain to a
  square/circle. Text opens an inline editor: `Enter` commits, `Esc` cancels, and
  clicking elsewhere commits non-empty text. **Undo** removes the last annotation;
  **Clear** removes all. `Ctrl+Z` also undoes the last annotation.
- **Clear capture** — discards the current preview and its annotations without
  touching files already saved or the clipboard.
- **Save** writes a PNG to the configured folder using a timestamped filename.
  **Save as…** chooses another path. **Copy** places the image on the clipboard.
  Annotations are flattened into the PNG/clipboard bitmap at full capture resolution.
  Auto-save writes the raw capture when it is taken; after annotating, press Save to
  write the annotated image.

On **Wayland** the differences are:

- **Capture region** and **Capture window** are handled by the desktop's own screenshot
  UI through the portal. ScreenCap hides itself, runs the countdown, and then asks the
  portal to capture; the desktop may also show a permission or confirmation dialog.
  The frozen full-screen selector, the thin countdown frame, and the active-window
  tracking are X11-only, because a Wayland client cannot place full-screen overlays or
  read other windows' geometry.
- **Capture screen** asks the portal for the whole desktop; the desktop may ask for
  permission the first time.
- The desktop's backend decides how region/window selection looks; on some desktops the
  dialog offers area, window, and screen choices, and on some the `interactive` hint is
  ignored and a full-screen capture is returned.
- With the Cinnamon screenshot interface, **Capture window** uses the focused window's
  screen rectangle (including its visible frame), matching the X11 screen-area capture.
- **Settings → Wayland region/window capture** chooses between **Desktop portal**
  (default) and **Cinnamon screenshot interface**. Keep the portal default on desktops
  whose portal supports interactive selection (GNOME, KDE, or a newer
  xdg-desktop-portal-xapp); it will use the desktop's region/window UI. Choose the
  Cinnamon interface when the portal ignores interactive selection (for example
  xdg-desktop-portal-xapp 1.1.3): region capture opens Cinnamon's own selector and window
  capture takes the focused window. The option only affects region/window on Wayland;
  full-screen capture always uses the portal.
- **Delay** on Wayland: with the Cinnamon screenshot interface, the countdown and the
  region selector start together; the chosen area is captured when the countdown ends
  (or immediately after selection if the countdown has already ended). The selected
  region is outlined with the same thin frame as on X11 while the countdown runs, and a
  delayed window capture outlines the focused window and follows focus changes. With the
  desktop portal, the chooser captures when you finish selecting, so ScreenCap runs the
  countdown before opening it. Screen and window captures count down before capturing.

The app must remain running for the global hotkey and the clipboard selection to
work. When **Close and minimize to the tray** is enabled (the default), closing or
minimizing the main window hides it instead of exiting. The tray menu can reopen the
app, start a capture, open Settings, or exit. If the option is disabled — or the desktop
does not provide a system tray — closing the window exits the app.

## Defaults

| Setting | Default |
| --- | --- |
| Save folder | `~/Pictures/ScreenCap` |
| Hotkey | `Ctrl+Shift+S` |
| Hotkey action | Select a region |
| Delay | No delay |
| Auto-save | Off |
| Minimize to tray | On |
| Wayland region/window capture | Desktop portal |
| Annotation size | 3 (medium) |

Settings are stored at:

```text
$XDG_CONFIG_HOME/ScreenCap/settings.json
# or ~/.config/ScreenCap/settings.json
```

Supported hotkey syntax uses `Ctrl`, `Alt`, `Shift`, and `Super` modifiers plus one key.
Examples: `Ctrl+Shift+S`, `Super+Print`, `Alt+F5`. `PrintScreen` is accepted as an alias
for `Print`; however, desktop environments often reserve it, so ScreenCap reports a
conflict instead of silently failing.

On X11 the hotkey is grabbed with `XGrabKey`. On Wayland it is registered with the
desktop's `GlobalShortcuts` portal; the first time, the desktop may ask you to confirm
or choose the shortcut. If the desktop does not implement `GlobalShortcuts`, ScreenCap
reports that the hotkey is unavailable on this desktop and the buttons and tray menu
still work.

## Architecture

```text
src/ScreenCap.X11/     Xlib P/Invoke, XImage-to-BGRA conversion, screen/window bounds,
                       active-window lookup, global hotkey grab/poll
src/ScreenCap.Portal/  xdg-desktop-portal capture and GlobalShortcuts hotkey, D-Bus
                       request plumbing, portal image decoding
src/ScreenCap.Core/    settings, hotkey parsing, selection geometry, cropping, file naming,
                       annotation model and geometry, backend selection
src/ScreenCap.App/     Avalonia UI, preview, annotation editor/renderer/exporter, PNG save,
                       clipboard, countdown, region overlay, system tray icon and menu
tests/                 unit tests, X11 integration tests and opt-in portal integration tests
```

Capture flow on X11:

1. The app hides itself and waits for the compositor to repaint.
2. `X11CaptureEngine` opens an X display, clips the requested rectangle to the root,
   calls `XGetImage`, converts the XImage to tightly packed BGRA, and destroys the image.
3. The UI converts BGRA into an Avalonia `WriteableBitmap`.
4. Save uses Avalonia's PNG encoder; Copy uses the Avalonia clipboard API.

Capture flow on Wayland:

1. The app hides itself and runs the countdown.
2. `PortalCaptureBackend` calls `org.freedesktop.portal.Screenshot` (non-interactive for
   the whole screen, interactive for region/window) and waits for the portal's
   `Request.Response` signal.
3. The temporary image the portal writes is decoded to BGRA and then deleted.
4. The preview, annotations, Save and Copy work exactly as on X11.

## Tests

```bash
dotnet test tests/ScreenCap.Tests/ScreenCap.Tests.csproj
```

The X11 integration tests are skipped automatically when `DISPLAY` is not set or the
session is Wayland (XWayland's root window cannot be read with `XGetImage`). They
verify screen bounds, region capture, full-screen dimensions, and invalid-region errors.
Unit tests cover pixel conversion (16/24/32 bpp, both byte orders), settings, hotkey
parsing, selection geometry, cropping, filename collisions, annotation geometry
(rectangles, Shift constraints, arrowheads, clamping, and size thresholds), backend
selection, portal request handles, portal options and portal image decoding.

The portal integration tests take a real screenshot, so they are opt-in:

```bash
SCREENCAP_PORTAL_TESTS=1 dotnet test tests/ScreenCap.Tests/ScreenCap.Tests.csproj
```

Set `SCREENCAP_CAPTURE_BACKEND=portal` (or `x11`) to force a backend; this is useful for
exercising the Wayland code path from an X11 session and vice versa.

## Known limitations

- **Wayland capture is portal-based.** Region and window selection, permission prompts,
  and the exact capture UI are provided by the desktop. ScreenCap's frozen selector and
  selection frame are X11-only.
- **The portal backend must work.** Some distributions' backends delegate to a helper
  program (for example `xfce4-screenshooter` or `cinnamon-screenshot`); if that is
  missing, the portal reports a failure (and some versions crash). ScreenCap reports the
  error but cannot capture without a working portal.
- **Desktop-dependent portal behaviour.** Some backends ignore the `interactive` hint and
  always return a full-screen capture; the Cinnamon screenshot interface option exists for
  that case. Some backends save their own copy of the image (for example under
  `~/Pictures`); ScreenCap deletes only the portal's temporary file when it lives in the
  runtime or temp directory.
- **Hotkeys on Wayland** need a desktop that implements `GlobalShortcuts`; older or
  minimal desktops do not, and then only the buttons and tray menu work.
- **No cursor capture.** The pointer is not composited into screenshots.
- **Active-window capture on X11 is a screen-area capture**, not isolated off-screen
  content. Overlapping windows are part of the captured pixels.
- A single X screen/Xinerama root is assumed. Multiple X screens are not supported.
- Mixed per-monitor scaling is not modelled; X11 uses a global scale.
- The clipboard image is owned by ScreenCap while it runs. Once the app exits, an X11
  clipboard manager may or may not preserve it.
- Tray support depends on the desktop environment. If no system tray is available,
  ScreenCap reports it and closing the window exits.
- Annotations cannot be selected, moved, resized, or deleted individually; use Undo or
  Clear and redraw. There is no redo.
- Text annotations are single-line and cannot be edited after placement.
- Annotations are flattened into the output image and are not saved as an editable
  sidecar/project.
- No scrolling capture, video/GIF capture, OCR, or upload.

## Troubleshooting

- **“libX11.so.6 was not found”** — install `libx11-6`.
- **“Could not open the X11 display”** — run inside an X11 session and check
  `echo $DISPLAY`; on Wayland make sure XWayland is running.
- **“The desktop's screenshot portal is not available”** — install `xdg-desktop-portal`
  and a backend for your desktop, and check `echo $DBUS_SESSION_BUS_ADDRESS`.
- **Portal capture fails or the desktop's portal crashes** — update the portal backend;
  some versions depend on a helper program (`xfce4-screenshooter`, `cinnamon-screenshot`,
  …) that must be installed. ScreenCap shows the error and stays running.
- **Region or window capture always returns the full screen on Wayland** — the installed
  portal backend ignores interactive selection (for example xdg-desktop-portal-xapp
  1.1.3). In Settings, set **Wayland region/window capture** to **Cinnamon screenshot
  interface** if you use Cinnamon, or update the portal backend / use a desktop whose
  portal supports interactive selection.
- **“Cinnamon's screenshot interface is not available”** — the setting is Cinnamon-only;
  switch **Wayland region/window capture** back to **Desktop portal**.
- **Cinnamon crashes while taking screenshots on Wayland** — Cinnamon's experimental
  Wayland screenshot service can crash when several screenshot requests run at the same
  time (for example the app plus another screenshot tool). The crash is in Cinnamon, not
  ScreenCap; avoid concurrent capture requests until Cinnamon's implementation is fixed.
- **Hotkey unavailable on Wayland** — the desktop does not implement
  `org.freedesktop.portal.GlobalShortcuts`; use the buttons or the tray menu.
- **Hotkey unavailable on X11** — another application already grabs that combination.
  Choose a different hotkey in Settings. `Ctrl+Shift+S` is a good default because many
  desktops reserve `PrintScreen`.
- **Save failed with read-only/permission errors** — choose a writable folder in Settings.
  The current folder is shown in the status bar after saving.
- **Closing does not exit** — enable/disable **Close and minimize to the tray** in
  Settings. Use **Exit ScreenCap** from the tray menu to quit while tray mode is on.
- **No tray icon** — your desktop panel may hide new status icons behind an overflow
  menu, or may not support the StatusNotifier/XEmbed tray protocols.
