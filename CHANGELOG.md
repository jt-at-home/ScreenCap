# Changelog

All notable changes to ScreenCap are documented here.

## [1.1.4] - 2026-12-18

### Added

- A small ScreenCap toast at the top of the screen tells you to select a region
  while Cinnamon's area selector is active. It is removed as soon as the
  selection ends, before the countdown and capture, so it never appears in the
  screenshot.

## [1.1.3] - 2026-12-17

### Fixed

- The Settings dialog no longer clips the bottom help text at the default
  window size, and its scrollbar is separated from the input fields and buttons
  by a content inset.

## [1.1.2] - 2026-12-17

### Changed

- Scrollbars now reserve their own space beside content instead of overlaying
  it, including in the Settings window.

## [1.1.1] - 2026-12-17

### Fixed

- Wayland region/window captures on Cinnamon no longer open Cinnamon's
  standalone screenshot app when the portal only offers a one-shot interactive
  capture. An Automatic mode now uses Cinnamon's selector in that case, and
  settings written by 1.1.0 migrate from the old portal default to Automatic.
  Explicit Desktop portal and Cinnamon screenshot interface choices remain
  available in Settings.

## [1.1.0] - 2026-12-17

Wayland support, including Linux Mint 27 / Cinnamon 6.8.

### Added

- Wayland capture through `xdg-desktop-portal`: full screen, plus the
  desktop's interactive region/window chooser.
- Cinnamon's screenshot interface as an optional Wayland region/window path,
  with deferred select-first, count-down, live-capture behavior and focused
  window outlining during the countdown.
- Settings for choosing between the desktop portal and Cinnamon's screenshot
  interface for Wayland region/window capture.
- Wayland global hotkeys through the `GlobalShortcuts` portal where available,
  with a Cinnamon-native fallback for sessions whose portal does not implement
  it.
- Support for Cinnamon 6.8's new `org.cinnamon.Screenshot` D-Bus interface,
  keeping the legacy `org.gnome.Shell.Screenshot` interface as a fallback.

### Fixed

- Keep the X11 hotkey registered across keyboard-mapping changes and transient
  grab failures.
- Make single-instance detection robust when the runtime directory is
  unusable.
- Avoid replacing another ScreenCap instance's hotkey D-Bus name.

## [1.0.0] - 2026-12-08

First public release.

### Added

- X11 screen, region and active-window capture using `XGetImage` directly.
- Annotation editor with boxes, ellipses, lines, arrows and text, five colors
  and five sizes.
- Full-resolution PNG save, **Save As**, optional auto-save and clipboard copy.
- Delayed captures with 3/5/10-second countdowns; region selection happens
  before the countdown begins.
- Configurable global hotkey and optional system-tray mode.
- Single-instance enforcement: relaunching restores the running window.
- Persistent settings, with the running version shown in the Settings dialog.
- Self-contained x86_64 AppImage build and release automation.

[1.1.4]: https://github.com/jt-at-home/ScreenCap/releases/tag/v1.1.4
[1.1.3]: https://github.com/jt-at-home/ScreenCap/releases/tag/v1.1.3
[1.1.2]: https://github.com/jt-at-home/ScreenCap/releases/tag/v1.1.2
[1.1.1]: https://github.com/jt-at-home/ScreenCap/releases/tag/v1.1.1
[1.1.0]: https://github.com/jt-at-home/ScreenCap/releases/tag/v1.1.0
[1.0.0]: https://github.com/jt-at-home/ScreenCap/releases/tag/v1.0.0
