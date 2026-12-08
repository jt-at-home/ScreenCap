# Changelog

All notable changes to ScreenCap are documented here.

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

[1.0.0]: https://github.com/jt-at-home/ScreenCap/releases/tag/v1.0.0
