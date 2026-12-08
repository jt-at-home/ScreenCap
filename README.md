<div align="center">
  <img src="packaging/screencap.png" width="88" alt="ScreenCap icon">
  <h1>ScreenCap</h1>
  <p><strong>Capture, annotate and share screenshots on Linux — without leaving the app.</strong></p>
  <p>
    <a href="https://github.com/jt-at-home/ScreenCap/releases/latest"><img src="https://img.shields.io/github/v/release/jt-at-home/ScreenCap?style=flat-square&label=release" alt="Latest release"></a>
    <a href="https://github.com/jt-at-home/ScreenCap/actions/workflows/ci.yml"><img src="https://github.com/jt-at-home/ScreenCap/actions/workflows/ci.yml/badge.svg" alt="CI"></a>
    <a href="LICENSE"><img src="https://img.shields.io/badge/license-MIT-blue?style=flat-square" alt="MIT license"></a>
    <img src="https://img.shields.io/badge/platform-Linux%20%2F%20X11-2ea44f?style=flat-square" alt="Linux / X11">
  </p>
</div>

ScreenCap is a native Linux screenshot tool written in **C# / .NET 10** with
**Avalonia**. It captures directly through X11 (`XGetImage`) — no external
screenshot utility — and puts capture, annotation, save and copy in one window.

![ScreenCap with a captured image and annotations](docs/screenshots/main-window.png)

## Download

The AppImage is self-contained: it bundles the .NET runtime and needs no
installer. Grab the latest from
**[Releases](https://github.com/jt-at-home/ScreenCap/releases/latest)**.

```bash
chmod +x ScreenCap-1.0.0-x86_64.AppImage
./ScreenCap-1.0.0-x86_64.AppImage
```

Each release also publishes a `.sha256` checksum:

```bash
sha256sum -c ScreenCap-1.0.0-x86_64.AppImage.sha256
```

**Requirements:** an **X11** session and the X11 client library `libX11.so.6`
(Debian/Ubuntu/Mint: `libx11-6`). Wayland is not supported in 1.0.0. If FUSE is
unavailable, run the AppImage with `--appimage-extract-and-run`.

## Features

- **Three capture modes** — full screen (all monitors), drag-selected region,
  active window.
- **Region capture that waits for you** — the screen freezes for a precise
  selection; with a delay set, the countdown starts *after* you release the
  mouse, so menus and hover states can be included.
- **Annotation editor** — boxes, ellipses, lines, arrows and text; five colors;
  five sizes; arrowheads scale with the line; undo and clear.
- **Save or copy** — timestamped PNGs, **Save As**, optional auto-save and
  clipboard copy. Annotations are flattened into the output at full capture
  resolution.
- **Tray mode and a global hotkey** — default `Ctrl+Shift+S`; closing or
  minimizing the window keeps ScreenCap and its hotkey alive in the tray.
- **Single instance** — launching again restores the running window instead of
  starting another copy.
- **Persistent settings** — save folder, hotkey and action, delay, auto-save and
  tray behavior.

## Screenshots

### Select first, wait second

![Region selection overlay](docs/screenshots/region-selection.png)

The desktop is frozen for a precise region selection. With a delay configured,
the countdown begins after you release the mouse, and the pixels are taken from
the live screen when it ends.

### Make it yours

![Settings window](docs/screenshots/settings.png)

Save folder, global hotkey and action, default delay, auto-save and tray
behavior.

## Using ScreenCap

- **Capture screen** — the whole virtual X11 screen, across monitors.
- **Capture region** — freezes the screen, opens a full-screen selector, and
  crops the selected rectangle. Drag in any direction; `Enter` accepts, `Esc`
  cancels. With a delay, the countdown starts after selection.
- **Capture window** — captures the focused window's visible screen area. From
  the button, ScreenCap hides itself and waits briefly for focus to return;
  with a delay, the active window is resolved after the countdown. The capture
  includes the client area plus the visible WM frame, excluding invisible
  resize/shadow margins.
- **Annotate** — choose **Box**, **Ellipse**, **Line**, **Arrow** or **Text**, a
  color and a **Size** (1–5), then draw over the preview. Hold **Shift** while
  dragging Box/Ellipse to constrain to a square/circle. For text, `Enter`
  commits, `Esc` cancels, and clicking elsewhere commits non-empty text.
  `Ctrl+Z` or **Undo** removes the last annotation; **Clear** removes all.
- **Save / Save As / Copy** — writes a PNG or puts the image on the X11
  clipboard. Annotations are included. **Auto-save** writes the raw capture when
  it is taken; press **Save** after annotating to write the annotated image.
- **Clear capture** — discards the preview and annotations without touching
  saved files or the clipboard.
- **Tray** — with **Close and minimize to the tray** enabled (the default),
  closing or minimizing hides the window. Use the tray menu to reopen, start a
  capture, open Settings, or exit. If no tray is available, closing exits.
- **Single instance** — starting ScreenCap again (from the menu, the AppImage or
  the command line) activates the existing window and exits the new process.

The app must stay running for the global hotkey and the X11 clipboard selection
to work.

## Settings

| Setting | Default |
| --- | --- |
| Save folder | `~/Pictures/ScreenCap` |
| Hotkey | `Ctrl+Shift+S` |
| Hotkey action | Select a region |
| Delay | No delay |
| Auto-save | Off |
| Minimize to tray | On |
| Annotation size | 3 |

Settings are stored at `$XDG_CONFIG_HOME/ScreenCap/settings.json` (or
`~/.config/ScreenCap/settings.json`). The Settings footer shows the version of
the running build. Hotkey syntax uses `Ctrl`, `Alt`, `Shift`
and `Super` plus one key, for example `Ctrl+Shift+S`, `Super+Print` or `Alt+F5`.
`PrintScreen` is accepted as an alias for `Print`; some desktops reserve it, in
which case ScreenCap reports a conflict instead of silently failing.

## Build from source

**Requirements:** Linux/X11, the .NET SDK pinned by `global.json` (`11.0.100`;
the app targets .NET 10), and `libX11.so.6`.

```bash
./scripts/build.sh   # restore, build Release, run all tests
./scripts/run.sh     # dotnet run
```

To produce a framework-dependent publish folder:

```bash
./scripts/publish.sh
# artifacts/publish/linux-x64/
```

### AppImage

```bash
./scripts/build-appimage.sh
# dist/ScreenCap-1.0.0-x86_64.AppImage
```

The script publishes a self-contained linux-x86_64 build, wraps it in an
AppImage and requires `curl` and `mksquashfs` (`squashfs-tools`). It downloads
`appimagetool` into `.build/tools/` on first use; set
`APPIMAGETOOL=/path/to/appimagetool` to use an existing copy.

## How it works

Capture flow:

1. The app hides itself and waits for the compositor to repaint.
2. `X11CaptureEngine` opens an X display, clips the requested rectangle to the
   root, calls `XGetImage`, converts the XImage to tightly packed BGRA, and
   destroys the image.
3. The UI converts BGRA into an Avalonia `WriteableBitmap`.
4. Save uses Avalonia's PNG encoder; Copy uses the Avalonia clipboard API.

```text
src/ScreenCap.X11/   Xlib P/Invoke, XImage conversion, screen/window bounds,
                     active-window lookup, global hotkey grab/poll
src/ScreenCap.Core/  settings, hotkey parsing, selection geometry, cropping,
                     file naming, annotation model and geometry
src/ScreenCap.App/   Avalonia UI, preview, annotation editor/renderer/exporter,
                     PNG save, clipboard, countdown, region overlay, tray,
                     single-instance guard
packaging/           AppRun, desktop entry and icon for the AppImage
tests/               unit tests and X11 integration tests
docs/                behavior notes and the release checklist
```

The full delayed-capture contract is in
[docs/capture-delay-behavior.md](docs/capture-delay-behavior.md).

## Tests

```bash
dotnet test tests/ScreenCap.Tests/ScreenCap.Tests.csproj
```

The suite covers pixel conversion (16/24/32 bpp, both byte orders), settings,
hotkey parsing, selection geometry, cropping, filename collisions, and
annotation geometry (rectangles, Shift constraints, arrowheads, clamping and
size thresholds). X11 integration tests are skipped automatically when `DISPLAY`
is unset.

## Known limitations

- **X11 only.** Wayland requires an xdg-desktop-portal/PipeWire backend, which
  is not implemented in 1.0.0.
- **No cursor capture.** The pointer is not composited into screenshots.
- **Active-window capture is a screen-area capture**, not isolated off-screen
  content. Overlapping windows are included.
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

## License

MIT — see [LICENSE](LICENSE).

## Contributing

Bug reports and pull requests are welcome. If you change capture timing or the
delay behavior, read [docs/capture-delay-behavior.md](docs/capture-delay-behavior.md)
first. Run `./scripts/build.sh` before opening a pull request. Maintainers can
find the release steps in [docs/RELEASE.md](docs/RELEASE.md).
