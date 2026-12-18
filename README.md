<div align="center">
  <img src="packaging/screencap.png" width="88" alt="ScreenCap icon">
  <h1>ScreenCap</h1>
  <p><strong>Capture, annotate and share screenshots on Linux — without leaving the app.</strong></p>
  <p>
    <a href="https://github.com/jt-at-home/ScreenCap/releases/latest"><img src="https://img.shields.io/github/v/release/jt-at-home/ScreenCap?style=flat-square&label=release" alt="Latest release"></a>
    <a href="https://github.com/jt-at-home/ScreenCap/actions/workflows/ci.yml"><img src="https://img.shields.io/github/actions/workflow/status/jt-at-home/ScreenCap/ci.yml?style=flat-square" alt="CI"></a>
    <a href="LICENSE"><img src="https://img.shields.io/badge/license-MIT-blue?style=flat-square" alt="MIT license"></a>
    <img src="https://img.shields.io/badge/platform-Linux%20%2F%20X11%20%26%20Wayland-2ea44f?style=flat-square" alt="Linux / X11 and Wayland">
  </p>
</div>

ScreenCap is a native Linux screenshot tool written in **C# / .NET 10** with
**Avalonia**. On X11 it captures directly through `XGetImage` — no external
screenshot utility — and on Wayland it captures through `xdg-desktop-portal`,
with Cinnamon's own screenshot interface available for the Wayland capture
dialog and deferred region selection.

![ScreenCap with a captured image and annotations](docs/screenshots/main-window.png)

## Download

The AppImage is self-contained: it bundles the .NET runtime and needs no
installer. Grab the latest from
**[Releases](https://github.com/jt-at-home/ScreenCap/releases/latest)**.

```bash
chmod +x ScreenCap-1.1.4-x86_64.AppImage
./ScreenCap-1.1.4-x86_64.AppImage
```

Each release also publishes a `.sha256` checksum:

```bash
sha256sum -c ScreenCap-1.1.4-x86_64.AppImage.sha256
```

If FUSE is unavailable, run the AppImage with `--appimage-extract-and-run`.

## Requirements

- Linux with an **X11** or **Wayland** session.
- X11: the X11 client library `libX11.so.6` (Debian/Ubuntu/Mint: `libx11-6`).
- Wayland: XWayland for the UI (Avalonia 12 has no native Wayland backend),
  `xdg-desktop-portal`, a backend for your desktop (`xdg-desktop-portal-gnome`,
  `xdg-desktop-portal-kde`, `xdg-desktop-portal-xapp`, …) and a D-Bus session.
- On Cinnamon, the **Cinnamon screenshot interface** uses
  `org.cinnamon.Screenshot` on Cinnamon 6.8 and newer. Older Cinnamon sessions
  use the legacy `org.gnome.Shell.Screenshot` interface when available.

## Features

- **Three capture modes** — full screen (all monitors), region, active window.
- **X11 region capture that waits for you** — the screen freezes for a precise
  selection; with a delay set, the countdown starts *after* you release the
  mouse, so menus and hover states can be included.
- **Wayland capture** — through the desktop portal, or Cinnamon's screenshot
  interface where the portal does not expose the desired chooser. Cinnamon's
  deferred region selector keeps the X11 select-first-then-count-down behavior.
- **Annotation editor** — boxes, ellipses, lines, arrows and text; five colors;
  five sizes; arrowheads scale with the line; undo and clear.
- **Save or copy** — timestamped PNGs, **Save As**, optional auto-save and
  clipboard copy. Annotations are flattened into the output at full capture
  resolution.
- **Tray mode and a global hotkey** — default `Ctrl+Shift+S`; closing or
  minimizing the window keeps ScreenCap and its hotkey alive in the tray.
  X11 uses `XGrabKey`, Wayland uses the `GlobalShortcuts` portal where
  available, and Cinnamon uses its own keybinding manager.
- **Single instance** — launching again restores the running window instead of
  starting another copy.
- **Persistent settings** — save folder, hotkey and action, delay, auto-save,
  Wayland capture mode and tray behavior.

## Screenshots

### Select first, wait second

![Region selection overlay](docs/screenshots/region-selection.png)

On X11 the desktop is frozen for a precise region selection. With a delay
configured, the countdown begins after you release the mouse, and the pixels
are taken from the live screen when it ends. The Cinnamon Wayland path follows
the same sequence.

### Make it yours

![Settings window](docs/screenshots/settings.png)

Save folder, global hotkey and action, default delay, auto-save, Wayland
region/window capture mode and tray behavior.

## Using ScreenCap

- **Capture screen** — the whole virtual X11 screen across monitors on X11, or
  the whole desktop through the portal on Wayland.
- **Capture region** — on X11, freezes the screen, opens a full-screen selector,
  and crops the selected rectangle. Drag in any direction; `Enter` accepts,
  `Esc` cancels. With a delay, the countdown starts after selection. On Wayland
  the desktop's portal chooser or Cinnamon's selector chooses the area.
- **Capture window** — on X11, captures the focused window's visible screen
  area. From the button, ScreenCap hides itself and waits briefly for focus to
  return; with a delay, the active window is resolved after the countdown. The
  capture includes the client area plus the visible WM frame, excluding
  invisible resize/shadow margins. On Wayland the portal chooses the window, or
  the Cinnamon interface captures the focused window's frame rectangle.
- **Annotate** — choose **Box**, **Ellipse**, **Line**, **Arrow** or **Text**, a
  color and a **Size** (1–5), then draw over the preview. Hold **Shift** while
  dragging Box/Ellipse to constrain to a square/circle. For text, `Enter`
  commits, `Esc` cancels, and clicking elsewhere commits non-empty text.
  `Ctrl+Z` or **Undo** removes the last annotation; **Clear** removes all.
- **Save / Save As / Copy** — writes a PNG or puts the image on the clipboard.
  Annotations are included. **Auto-save** writes the raw capture when it is
  taken; press **Save** after annotating to write the annotated image.
- **Clear capture** — discards the preview and annotations without touching
  saved files or the clipboard.
- **Tray** — with **Close and minimize to the tray** enabled (the default),
  closing or minimizing hides the window. Use the tray menu to reopen, start a
  capture, open Settings, or exit. If no tray is available, closing exits.
- **Single instance** — starting ScreenCap again (from the menu, the AppImage or
  the command line) activates the existing window and exits the new process.

The app must stay running for the global hotkey and the X11 clipboard selection
to work.

### On Wayland

- **Capture screen** asks the portal for the whole desktop; the desktop may ask
  for permission the first time.
- **Capture region** and **Capture window** normally use the portal's
  interactive screenshot flow. ScreenCap hides itself, runs the countdown, and
  then asks the portal to capture; the desktop may show a permission,
  confirmation or selection dialog.
- The frozen full-screen selector, the countdown selection frame and
  active-window tracking are only available where the desktop exposes a
  separate selection step. The default portal is one-shot, so the countdown has
  to run before its chooser opens.
- While Cinnamon's area selector is open, a small ScreenCap toast at the top of
  the screen reminds you to select a region. It is removed before the countdown
  and capture, so it is never part of the screenshot.
- **Settings → Wayland region/window capture** offers **Automatic
  (recommended)**, **Desktop portal** and **Cinnamon screenshot interface**.
  Automatic uses the portal when it can target a region or window directly.
  Otherwise, on a Cinnamon session, it uses Cinnamon's selector instead of
  opening Cinnamon's standalone screenshot app. The Cinnamon path shows the
  area selector before the countdown and captures the selected area from the
  live screen when it ends. Delayed window capture outlines and follows the
  focused window, as on X11. Choose **Desktop portal** to force the portal
  dialog, or **Cinnamon screenshot interface** to force Cinnamon's selector.
- Cinnamon 6.8 and newer use `org.cinnamon.Screenshot`; ScreenCap also supports
  the older `org.gnome.Shell.Screenshot` interface when that is what the session
  provides.
- **Global hotkeys** on Wayland use the desktop's `GlobalShortcuts` portal when
  it implements it. Cinnamon does not, so ScreenCap installs a private binding
  through Cinnamon's keybinding manager while it is running and removes it when
  the app exits. If neither mechanism is available, the buttons and tray menu
  still work.

The full delayed-capture contract and the Wayland acceptance checklist are in
[docs/capture-delay-behavior.md](docs/capture-delay-behavior.md).

## Settings

| Setting | Default |
| --- | --- |
| Save folder | `~/Pictures/ScreenCap` |
| Hotkey | `Ctrl+Shift+S` |
| Hotkey action | Select a region |
| Delay | No delay |
| Auto-save | Off |
| Minimize to tray | On |
| Wayland region/window capture | Automatic |
| Annotation size | 3 |

Settings are stored at `$XDG_CONFIG_HOME/ScreenCap/settings.json` (or
`~/.config/ScreenCap/settings.json`). The Settings footer shows the version of
the running build. Hotkey syntax uses `Ctrl`, `Alt`, `Shift` and `Super` plus
one key, for example `Ctrl+Shift+S`, `Super+Print` or `Alt+F5`. `PrintScreen` is
accepted as an alias for `Print`; some desktops reserve it, in which case
ScreenCap reports a conflict instead of silently failing.

## Build from source

**Requirements:** the .NET SDK pinned by `global.json` (`11.0.100`; the app
targets .NET 10), plus the runtime requirements above for the session you want
to test.

```bash
./scripts/build.sh   # restore, build Release, run all tests
./scripts/run.sh     # dotnet run
```

To produce a framework-dependent publish folder:

```bash
./scripts/publish.sh
# artifacts/publish/linux-x64/
```

To exercise the Wayland/portal path from an X11 session, or the X11 path from a
Wayland session, set `SCREENCAP_CAPTURE_BACKEND`:

```bash
SCREENCAP_CAPTURE_BACKEND=portal ./scripts/run.sh
SCREENCAP_CAPTURE_BACKEND=x11 ./scripts/run.sh
```

### AppImage

```bash
./scripts/build-appimage.sh
# dist/ScreenCap-1.1.4-x86_64.AppImage
```

The script publishes a self-contained linux-x86_64 build, wraps it in an
AppImage and requires `curl` and `mksquashfs` (`squashfs-tools`). It downloads
`appimagetool` into `.build/tools/` on first use; set
`APPIMAGETOOL=/path/to/appimagetool` to use an existing copy.

## How it works

Capture flow on X11:

1. The app hides itself and waits for the compositor to repaint.
2. `X11CaptureEngine` opens an X display, clips the requested rectangle to the
   root, calls `XGetImage`, converts the XImage to tightly packed BGRA, and
   destroys the image.
3. The UI converts BGRA into an Avalonia `WriteableBitmap`.
4. Save uses Avalonia's PNG encoder; Copy uses the Avalonia clipboard API.

Capture flow on Wayland:

1. The app hides itself and runs the countdown.
2. `PortalCaptureBackend` calls `org.freedesktop.portal.Screenshot`
   (non-interactive for the whole screen, interactive for region/window) and
   waits for the portal's `Request.Response` signal. With the Cinnamon mode it
   instead selects an area and captures it through `org.cinnamon.Screenshot`.
3. The temporary image the capture service writes is decoded to BGRA and then
   deleted.
4. The preview, annotations, Save and Copy work exactly as on X11.

```text
src/ScreenCap.X11/     Xlib P/Invoke, XImage conversion, screen/window bounds,
                       active-window lookup, global hotkey grab/poll
src/ScreenCap.Portal/  xdg-desktop-portal capture and GlobalShortcuts hotkey,
                       Cinnamon screenshot and keybinding integration, D-Bus
                       request plumbing, portal image decoding
src/ScreenCap.Core/    settings, hotkey parsing, selection geometry, cropping,
                       file naming, annotation model and geometry, backend
                       selection
src/ScreenCap.App/     Avalonia UI, preview, annotation editor/renderer/exporter,
                       PNG save, clipboard, countdown, region overlay, tray,
                       single-instance guard
packaging/             AppRun, desktop entry and icon for the AppImage
tests/                 unit tests, X11 integration tests and opt-in portal tests
docs/                  behavior specs including delayed capture sequencing
```

## Tests

```bash
dotnet test tests/ScreenCap.Tests/ScreenCap.Tests.csproj
```

The suite covers pixel conversion (16/24/32 bpp, both byte orders), settings,
hotkey parsing and accelerator formats, selection geometry, cropping, filename
collisions, annotation geometry (rectangles, Shift constraints, arrowheads,
clamping and size thresholds), backend selection, portal request handles, portal
options and portal image decoding.

The X11 integration tests are skipped automatically when `DISPLAY` is unset or
the session is Wayland, because XWayland's root window cannot be read with
`XGetImage`.

The portal integration tests take a real screenshot, so they are opt-in:

```bash
SCREENCAP_PORTAL_TESTS=1 dotnet test tests/ScreenCap.Tests/ScreenCap.Tests.csproj
```

They also include a Cinnamon region-capture check that runs when the session is
Cinnamon.

## Known limitations

- **Wayland capture depends on the desktop.** Region/window selection and
  permission prompts come from the portal or Cinnamon's screenshot interface.
  ScreenCap cannot read the Wayland framebuffer directly.
- **Portal behaviour varies.** Some backends ignore the `interactive` hint and
  return a full-screen capture (for example xdg-desktop-portal-xapp 1.1.3). On
  Cinnamon, Automatic mode uses Cinnamon's selector when the portal cannot target
  region/window directly; use newer xapp for the portal target path. Some
  backends save their own copy of the
  image (for example under `~/Pictures`); ScreenCap deletes only the capture
  service's temporary file when it lives in the runtime or temp directory.
- **Hotkeys on Wayland** need the `GlobalShortcuts` portal or Cinnamon's
  keybinding manager. Other desktops without either only support the buttons and
  tray menu. Cinnamon's binding exists only while ScreenCap is running.
- **The Cinnamon screenshot interface is Cinnamon-only.** It requires Cinnamon's
  D-Bus screenshot service; the legacy interface alone does not provide
  deferred window-selection features.
- **Cinnamon's Wayland screenshot service can crash** when several screenshot
  requests run at the same time (for example ScreenCap plus another screenshot
  tool). The crash is in Cinnamon, not ScreenCap; avoid concurrent capture
  requests until Cinnamon's implementation is fixed.
- **No cursor capture.** The pointer is not composited into screenshots.
- **Active-window capture is a screen-area capture** on X11 and in Cinnamon's
  interface, not isolated off-screen content. Overlapping windows are included.
- A **single X screen/Xinerama root** is assumed; multiple X screens and mixed
  per-monitor scaling are not modelled.
- The clipboard image is owned by ScreenCap while it runs; an X11 clipboard
  manager may or may not preserve it after exit.
- Tray support depends on the desktop environment. If no tray is available,
  closing the window exits.
- Annotations cannot be selected, moved, resized or deleted individually; use
  Undo/Clear and redraw. There is no redo.
- Text annotations are single-line and cannot be edited after placement.
- Annotations are flattened into the output; there is no editable sidecar or
  project file.
- No scrolling capture, video/GIF capture, OCR or upload.
- The AppImage is built for **x86_64** only.

## Troubleshooting

- **“libX11.so.6 was not found”** — install `libx11-6`.
- **“Could not open the X11 display”** — run inside an X11 session and check
  `echo $DISPLAY`; on Wayland make sure XWayland is running.
- **“The desktop's screenshot portal is not available”** — install
  `xdg-desktop-portal` and a backend for your desktop, and check
  `echo $DBUS_SESSION_BUS_ADDRESS`.
- **Portal capture fails or the desktop's portal crashes** — update the portal
  backend; some versions depend on a helper program (`xfce4-screenshooter`,
  `cinnamon-screenshot`, …) that must be installed. ScreenCap shows the error
  and stays running.
- **Region or window capture always returns the full screen on Wayland** — the
  installed portal backend ignores interactive selection (for example
  xdg-desktop-portal-xapp 1.1.3). With **Automatic** on Cinnamon, ScreenCap uses
  Cinnamon's selector when the portal cannot target region/window directly; you
  can also force **Cinnamon screenshot interface** or update the portal backend.
- **Cinnamon's screenshot app opens instead of a selector** — this happens when
  **Desktop portal** is forced on a portal that only offers a one-shot
  interactive capture. Set **Wayland region/window capture** to **Automatic**
  (the default) or **Cinnamon screenshot interface** to use Cinnamon's selector.
- **“Cinnamon's screenshot interface is not available”** — the setting is
  Cinnamon-only, and Cinnamon's screenshot service must be running; switch
  **Wayland region/window capture** back to **Desktop portal**.
- **Cinnamon crashes while taking screenshots on Wayland** — avoid concurrent
  capture requests until Cinnamon's implementation is fixed.
- **Hotkey unavailable on Wayland** — the desktop implements neither the
  `GlobalShortcuts` portal nor Cinnamon's keybinding manager; use the buttons or
  the tray menu.
- **Hotkey unavailable on X11** — another application already grabs that
  combination. Choose a different hotkey in Settings. `Ctrl+Shift+S` is a good
  default because many desktops reserve `PrintScreen`.
- **Save failed with read-only/permission errors** — choose a writable folder in
  Settings. The current folder is shown in the status bar after saving.
- **Closing does not exit** — enable/disable **Close and minimize to the tray**
  in Settings. Use **Exit ScreenCap** from the tray menu to quit while tray mode
  is on.
- **No tray icon** — your desktop panel may hide new status icons behind an
  overflow menu, or may not support the StatusNotifier/XEmbed tray protocols.

## License

MIT — see [LICENSE](LICENSE).

## Contributing

Bug reports and pull requests are welcome. If you change capture timing or the
delay behavior, read [docs/capture-delay-behavior.md](docs/capture-delay-behavior.md)
first. Run `./scripts/build.sh` before opening a pull request. Maintainers can
find the release steps in [docs/RELEASE.md](docs/RELEASE.md).
