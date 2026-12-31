# Geometry 10 · Analog zoom on PS5 Pro

## Routing

PXPlay supports 0–255 trigger values when L2 and R2 are mapped as triggers. [PXPlay developer’s reply](https://www.reddit.com/r/PSPlay/comments/1r02h72/)

On the SM-X930, PSPen registers a temporary **PSPen Zoom** controller through [Android uinput](https://android.googlesource.com/platform/frameworks/base/+/refs/heads/main/cmds/uinput/README.md). Android maps absolute axes 9 and 10 to R2 and L2. The device advertises ordinary gamepad capabilities for recognition. PSPen sends only the two trigger values and a synchronization event. The existing touch controller still handles map navigation and other controls.

The worker launches a fixed command through the legacy process entry point in the bundled [Shizuku API](https://raw.githubusercontent.com/RikkaApps/Shizuku-API/master/api/src/main/java/rikka/shizuku/Shizuku.java). Future service versions may remove support. PSPen checks that both axes appear before enabling Smooth. If startup fails, check the log for `Analog zoom unavailable`. The [0.58 touch path](zoom.md) remains available in settings. The previous build is tagged `geometry-10-pulses`.

## Measured trigger response

Paused Sol, wide starting view, near overhead, PS5 Pro through PXPlay. The tablet received constant trigger levels for separate inward and outward sweeps. A RAM-only video stream at 1280 × 800 was reduced to 640 × 400. The mean brightness of a fixed region around Sol (x 120–495, y 75–281) provided a repeatable reference as the star changed size. This technique depends on the centered scene and is only used for calibration.

| Trigger value | R2 full sweep, ms | L2 full sweep, ms |
| ---: | ---: | ---: |
| 34 | 3320* | 3540* |
| 35 | 3228 | 3436 |
| 48 | 2235 | 2526 |
| 64 | 1666 | 1897 |
| 120 | 809 | 1046 |

*The lowest tested inward value with visible motion was 34. Values 17, 26, 30, 32 and 33 produced no visible change. The two durations at 34 are extrapolated.*

For each pressure, match times at equal brightness on the opposing sweeps. Fit `t_out = r × t_in + c` in seconds from trigger onset. With estimated common video delay `d = 0.186 s`, inward time is `(c − d × (1 − r)) / (−r)` and outward time is `−r` times that. Residual scatter around the fit was roughly 13–17 ms. Absolute errors can be larger because latency varies and the image is an indirect measure. The table estimates total travel time. It does not imply constant pixel motion or identical response at all tilts.

## Control and verification

The controller interpolates sweep rates separately for R2 and L2. Every roughly 16 ms it adjusts pressure to follow angular speed and accumulated travel demand. For requests below the minimum moving speed it alternates between neighboring pressures 33 and 34. That can still feel uneven during very slow turns. Releasing stops output and 120 ms of inactivity also returns both axes to neutral. The dial integrates commanded pressure over time and can drift after dropped frames or external zoom changes.

A temporary diagnostic control replayed four turns at 1.2 seconds per turn in each direction through the app’s standard mapping path. The log showed +200 steps to 100% and −200 steps back to 1%. Peak pressures were 60 inward and 68 outward. Both ended with `Analog neutral`. The RAM recording showed progressive zoom and a return to the wide view. The mean brightness rose from about 6.5 to 198.5 and returned to about 6.5. This confirms visible motion and return in that scene. It does not independently establish the exact game zoom at the endpoints.

The release build was checked for controller attachment, the **Smooth** indicator, absence of the diagnostic button and removal of the device on pause. For a physical S Pen check, start **Live 2.0×** and share PXPlay. Try four steady clockwise turns from minimum, reverse, then stop halfway through a turn. Compare the view with the dial at both limits. Check a steep angle separately.
