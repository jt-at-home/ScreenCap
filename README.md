# ScreenCap

A custom Linux screen-capture desktop tool written entirely in **C# / .NET 10**, with an
Avalonia desktop UI and direct X11 capture through `libX11.so.6` P/Invoke.

No external screenshot utility is used: `XGetImage` is called directly and the resulting
XImage is converted to BGRA in managed code.

## Features

- Capture the whole X11 screen (all monitors in the virtual root)
- Drag-to-select a region over a frozen screenshot
- Capture the active window area
- Optional 3/5/10-second countdown
- Preview, PNG **Save**, **Save As**, and image **Copy** to the X11 clipboard
- **Clear capture** button beside the delay dropdown to discard the current image
- Annotation editor: boxes, ellipses/circles, lines, arrows, and text
- Five annotation colors: red, blue, green, white, black
- Annotation size selector (1–5) for line thickness and text size
- Arrowheads scale with the arrow's line thickness
- Undo and clear annotations; annotations are flattened into saved/copied images
- Configurable global hotkey (default `Ctrl+Shift+S`)
- Optional system tray mode that keeps the app and hotkey running after the
  window is closed or minimized
- Single-instance: launching ScreenCap again (including from the menu) asks the
  running instance to show its window and then exits
- Persistent settings

## Requirements

- Linux with an **X11** session. Wayland is not supported in this version.
- Building from source needs the .NET 10 SDK, or the .NET 11 SDK with the pinned
  `global.json`. The AppImage bundles the runtime and needs no SDK.
- The X11 client runtime library `libX11.so.6` (Debian/Ubuntu/Mint package `libx11-6`).
- Avalonia runs on X11 through its desktop backend.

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

Run the published executable with the X11 display available:

```bash
./artifacts/publish/linux-x64/ScreenCap
```

### AppImage

`build-appimage.sh` publishes a **self-contained** linux-x86_64 build (the .NET
runtime is bundled) and wraps it in an AppImage:

```bash
./scripts/build-appimage.sh
# dist/ScreenCap-1.0.0-x86_64.AppImage
```

The script requires `curl` and `mksquashfs` (package `squashfs-tools`). It downloads
`appimagetool` into `.build/tools/` on first use; set `APPIMAGETOOL=/path/to/appimagetool`
to use an existing copy. The AppImage itself includes:

- `usr/lib/screencap/` — the published application and bundled runtime
- a desktop entry and a 256×256 icon for desktop integration
- an `AppRun` launcher

Make it executable and run it:

```bash
chmod +x dist/ScreenCap-1.0.0-x86_64.AppImage
./dist/ScreenCap-1.0.0-x86_64.AppImage
```

If FUSE is unavailable, run it with `--appimage-extract-and-run`.

The desktop entry sets `SingleMainWindow=true` (plus the older
`X-GNOME-SingleWindow=true` alias), so desktop environments that support the hint
activate the already-running ScreenCap window instead of starting a second instance.
ScreenCap also enforces this itself: a later launch connects to the running instance
over a per-user Unix socket, asks it to restore its window, and exits. This covers
launches that bypass the desktop entry, such as starting the AppImage directly.

## Using the app

- **Capture screen** — captures the complete virtual X11 screen.
- **Capture region** — freezes the screen, opens a full-screen selector, and crops the
  selected rectangle. Drag in any direction. `Enter` accepts; `Esc` cancels.
- **Capture window** — captures the focused window's visible screen area. The global
  hotkey is the most reliable way to use this: focus the target, then press the hotkey.
  When started from the button, ScreenCap hides itself and waits briefly for focus to
  return to the previous window. With a delay, the active window is resolved **after**
  the countdown, so you can change focus while it runs. The capture uses the client
  window plus its visible WM frame extents, excluding the WM's invisible resize/shadow
  margin.
- **Delay** — for screen and window captures, shows a countdown before capture.
  For region captures, the full-screen selector opens immediately with no timer. Once
  you finish selecting and release the mouse, the selector closes, a thin selection
  frame remains around the region, and the full countdown starts. That leaves the
  desktop interactive, so you can right-click and open context menus before the
  capture. At the end, ScreenCap captures the selected area from the **live screen**
  — not the frozen image used for selecting. Timed screen and window captures show
  the same thin frame around the screen or current active window; the window frame
  follows focus changes and is hidden just before the capture. The full delayed-capture
  contract and the Wayland acceptance checklist are in
  [docs/capture-delay-behavior.md](docs/capture-delay-behavior.md).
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

The app must remain running for the global hotkey and the X11 clipboard selection to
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

## Architecture

```text
src/ScreenCap.X11/   Xlib P/Invoke, XImage-to-BGRA conversion, screen/window bounds,
                     active-window lookup, global hotkey grab/poll
src/ScreenCap.Core/  settings, hotkey parsing, selection geometry, cropping, file naming,
                     annotation model and geometry
src/ScreenCap.App/   Avalonia UI, preview, annotation editor/renderer/exporter, PNG save,
                     clipboard, countdown, region overlay, system tray icon and menu
tests/               unit tests and X11 integration tests
docs/                behavior specs, including delayed capture sequencing
packaging/           AppRun launcher, desktop entry and icon for the AppImage
scripts/             build, run, publish and AppImage packaging scripts
```

Capture flow:

1. The app hides itself and waits for the compositor to repaint.
2. `X11CaptureEngine` opens an X display, clips the requested rectangle to the root,
   calls `XGetImage`, converts the XImage to tightly packed BGRA, and destroys the image.
3. The UI converts BGRA into an Avalonia `WriteableBitmap`.
4. Save uses Avalonia's PNG encoder; Copy uses the Avalonia clipboard API.

## Tests

```bash
dotnet test tests/ScreenCap.Tests/ScreenCap.Tests.csproj
```

The X11 integration tests are skipped automatically when `DISPLAY` is not set. They
verify screen bounds, region capture, full-screen dimensions, and invalid-region errors.
Unit tests cover pixel conversion (16/24/32 bpp, both byte orders), settings, hotkey
parsing, selection geometry, cropping, filename collisions, and annotation geometry
(rectangles, Shift constraints, arrowheads, clamping, and size thresholds).

## Known limitations

- **X11 only.** Wayland requires an xdg-desktop-portal/PipeWire backend, which is not
  implemented.
- **No cursor capture.** The pointer is not composited into screenshots.
- **Active-window capture is a screen-area capture**, not isolated off-screen content.
  Overlapping windows are part of the captured pixels.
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
- **“Could not open the X11 display”** — run inside an X11 session; check `echo $DISPLAY`.
- **Hotkey unavailable** — another application already grabs that combination. Choose a
  different hotkey in Settings. `Ctrl+Shift+S` is a good default because many desktops
  reserve `PrintScreen`.
- **Save failed with read-only/permission errors** — choose a writable folder in Settings.
  The current folder is shown in the status bar after saving.
- **Closing does not exit** — enable/disable **Close and minimize to the tray** in
  Settings. Use **Exit ScreenCap** from the tray menu to quit while tray mode is on.
- **No tray icon** — your desktop panel may hide new status icons behind an overflow
  menu, or may not support the StatusNotifier/XEmbed tray protocols.
