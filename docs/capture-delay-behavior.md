# Delayed capture behavior

This is the reference for how the **Delay** setting must behave in every capture
mode. It exists because the delay semantics were reworked on X11 and the same
rules must be preserved when the Wayland paths are revisited.

Implementation status on this branch:

- **X11** — implemented and manually verified for screen, region, and active-window
  captures; present on `main` and on `feature/wayland-support`.
- **Wayland / Cinnamon screenshot interface (deferred selection)** — implemented with
  the same region sequence. On Cinnamon 6.8 and newer it uses
  `org.cinnamon.Screenshot`; older sessions fall back to
  `org.gnome.Shell.Screenshot` when that interface is available.
- **Wayland / desktop portal (one-shot chooser)** — constrained by the portal API; the
  countdown has to run before the chooser. See
  [The portal constraint](#the-portal-constraint) before changing it.
- **Wayland automatic mode** — on Cinnamon sessions whose portal cannot target
  region/window directly, resolves to the deferred Cinnamon path above. On
  portals that support direct targets, resolves to the portal path.

## The contract

A delay means **"time between the user's last deliberate input and the captured
pixels"**. It does **not** mean "time the selector is open."

For a delayed **region** capture the required sequence is:

1. The user chooses a delay and starts a region capture.
2. The screen selector opens with a message at the top prompting the user to either
   select a region or press `Esc`. No countdown is running.
3. The user drags a region and releases the mouse. Only now does the delay start.
4. The selector closes, a thin frame outlines the chosen region, and the full
   configured countdown runs.
5. When the countdown ends, the frame is hidden, the region is captured from the
   **live screen**, and the result is shown in the app.

Rules that apply to every mode:

- The countdown must never start while the region selector is still open.
- Selecting a region must start the **full** configured delay. Do not carry over a
  "remaining" time from the selector.
- An empty drag does not commit; the selector stays open and waits for a real region.
- Cancelling the selection with `Esc` cancels the capture: no countdown, no capture.
- Cancelling the countdown cancels the capture and leaves the previous preview alone.
- All helper windows (selector, countdown window, selection frame) must be gone before
  the pixels are read, or they will appear in the capture.
- A delayed region capture reads the **live screen**, not the frozen image used for
  selecting. The freeze exists only to give the selector a stable background.

## Mode matrix

| Mode | Sequence | Notes |
| --- | --- | --- |
| Full screen + delay, X11 | hide app → outline full screen → countdown → hide outline → capture | Delay starts once the app is hidden. |
| Full screen + delay, Wayland | hide app → countdown → capture | The portal cannot draw ScreenCap's outline windows. |
| Region + delay, X11 | hide → freeze → selector (no timer) → release → outline → countdown → hide outline → capture live region | This is the reference implementation. |
| Region + delay, Cinnamon screenshot interface | selector (no timer) → choose → outline → countdown → hide outline → capture live region | Same contract as X11. |
| Region + delay, desktop portal chooser | hide → countdown → open chooser → capture at selection | Portal captures when the selection completes, so selection cannot precede the timer. |
| Active window + delay, X11 | hide → outline focused window → countdown → resolve active window → hide outline → capture | Focus may change during the countdown; resolve the window **after** the timer. |
| Active window + delay, Cinnamon | follow focused-window rectangle → countdown → capture | Same focus-following intent as X11. |
| Zero delay | capture/selector immediately, no outline or countdown | Preserve the immediate path; do not show a transient frame. |

## Implementation map

| Piece | Where | Responsibility |
| --- | --- | --- |
| Capture orchestration | `MainWindow.StartCaptureAsync` in `src/ScreenCap.App/Views/MainWindow.axaml.cs` | Hides the app, dispatches by mode, restores the window in `finally`. |
| X11 deferred region | `MainWindow.StartCaptureAsync`, `mode == CaptureMode.Region && delaySeconds > 0` | Freeze → select → outline → countdown → live capture. |
| Wayland deferred region | `MainWindow.CaptureThroughDesktopAsync`, `SupportsDeferredRegionSelection` branch | Select → outline → countdown → live capture through Cinnamon's screenshot service. |
| Region selector | `src/ScreenCap.App/Views/RegionOverlayWindow.axaml(.cs)` | Frozen-screenshot selector only. It has **no timer**; it returns a `ScreenRect?` and `Esc` returns `null`. |
| Selection outline | `src/ScreenCap.App/Views/SelectionFrame.cs` | Four thin, non-activating, hit-test-invisible windows around the target. Keep the desktop interactive during the countdown. |
| Countdown | `src/ScreenCap.App/Views/CountdownWindow.axaml.cs` | Runs the timer, supports Cancel, and returns `false` when cancelled. |
| Active-window outline | `src/ScreenCap.App/Services/ActiveWindowFrameTracker.cs` | Follows focus changes and moves the outline while the countdown runs. |
| Delay choices | `MainWindow.SelectedDelay` / `DelayCombo` | `0`, `3`, `5`, or `10` seconds. |

## Timing details and why they exist

These short delays are deliberate; do not remove them without testing on a real
compositor.

- **Region-selection hint:** while Cinnamon's deferred selector is open, a small
  ScreenCap toast at the top of the screen prompts for the selection. Remove it
  as soon as the selector returns, before any countdown or capture begins, so it
  can never appear in the captured pixels.
- **After hiding the main window:** wait before taking the preview or asking the
  portal, so the compositor can repaint without ScreenCap in the shot.
- **After the selector closes:** wait before showing the outline and countdown, so the
  selector's own windows are fully gone before the new ones appear.
- **After the countdown:** hide the outline and wait again before capture, so the frame
  is not in the captured pixels.
- **Active-window capture started from the button:** wait a little longer after hiding
  so focus can return to the previous window before the countdown/focus tracking
  begins.
- **Region after delay:** capture by screen rectangle from the live desktop, not by
  cropping the frozen preview.

## The portal constraint

The default xdg-desktop-portal screenshot flow is a **single operation**: the desktop
shows its chooser and hands back the pixels when the user finishes selecting. There is
no "give me only a rectangle now, I will capture later" call. That makes the exact
"select first, then delay" order impossible through that API for region capture.

Consequences:

- With the default portal, keep the countdown **before** opening the chooser. The
  delay still ends in a capture, but the selection happens at the end of the delay.
- With the Cinnamon screenshot interface (`SupportsDeferredRegionSelection`), select
  first and then count down, as on X11. This path uses `org.cinnamon.Screenshot` on
  Cinnamon 6.8 and newer, or the legacy interface on older sessions.
- To make the default portal path match the contract exactly, ScreenCap needs either a
  compositor/portal API that separates selection from capture, or a native Wayland
  selector overlay (for example a layer-shell surface) that returns only a rectangle.
  Do not fake it by cropping a full-screen portal capture: that would capture without
  the user-chosen delay and would defeat the purpose of the setting.

## Wayland acceptance checklist

When returning to the Wayland work, verify each item:

- [ ] Cinnamon deferred region capture still selects first, then runs the countdown.
- [ ] A delayed region capture starts the countdown only after the selection is
      released or accepted.
- [ ] The countdown uses the full configured delay (`3`, `5`, or `10` seconds).
- [ ] `Esc` in the selector cancels without starting a countdown.
- [ ] Cancel in the countdown window cancels without capturing or replacing the preview.
- [ ] The selection outline is visible during the countdown and absent from the pixels.
- [ ] The delayed region is captured from the live screen, not from the selector's
      frozen image.
- [ ] Delayed full-screen and active-window captures still count down before capture.
- [ ] Zero-delay captures still take the immediate path with no transient frame.
- [ ] The default portal path documents and preserves its countdown-before-chooser
      behavior until a selection-only API exists.
- [ ] README behavior text matches the implementation.

## Anti-patterns to avoid

- Starting the countdown in `RegionOverlayWindow`, or passing a "remaining seconds"
  value from the selector into the capture flow.
- Letting the timer expire while the user is still dragging, then adding "time's up"
  special cases to the selector.
- Subtracting the time spent selecting from the configured delay.
- Capturing the frozen preview region after a delay instead of the live screen.
- Reading pixels before all outline/countdown windows are hidden.
- Treating the portal's one-shot chooser as if it were a deferred rectangle selector.

## Verification

Sequencing is currently verified manually because the selector and countdown are
interactive Avalonia windows. Unit tests cover selection geometry, cropping, and the
supporting core logic, but not the ordering of these UI steps. If the flow grows more
complex, consider extracting the delay orchestration into a small testable controller
with an injectable clock and capture callbacks.
