# Live map tracking · Sol on PS5 Pro

PSPen 0.44-test5 was tested through PXPlay on the SM-X930 at 2960 × 1848, with Stellaris paused. All coordinates and errors below use full display pixels. The center is (1480, 924). Only numbers were retained.

## What reached the reticle

The diagnostic build issued recognized map taps at fixed screen coordinates without selecting anything. Every move used the tablet's live Android capture and Shizuku stick output. Six offsets covered both horizontal directions (175 px), both vertical directions (95 px) and opposite diagonals (260 × 220 px). These are coordinates on the system plane, with no object lock. The buttons bypass physical S Pen recognition. The separate landing check uses an independently segmented blue planet away from the test coordinate.

| View | Moves | App accepted | Median estimated miss | Largest estimated miss |
| --- | ---: | ---: | ---: | ---: |
| Intermediate zoom | 6 | 6 | 8.3 px | 10.4 px |
| Second camera angle | 4 | 4 | 3.7 px | 8.5 px |
| Wider zoom | 5 | 4 | 8.8 px | 14.6 px |
| Closer zoom | 4 | 4 | 8.2 px | 12.2 px |
| Combined | 19 | 18 | 7.9 px | 14.6 px |

The median time from recognized tap to release and settling was 1.53 s. Live steering logs sampled 45–60 fps with a median of 58. These rates count frames consumed on Android. A stream can repeat renders. Median frame age at the steering update was 11 ms, excluding console and stream latency. Trial 13 overshot on its second approach and stopped at the correction limit with 9.2 px remaining. It did not trigger a queued selection.

[Endpoint observations](endpoints.csv) use the planet's movement from before the tap until after settling. The [calculation](../endpoint.py) maps the tap and both observed centers into the same plane, adds the planet's signed displacement to the tap and projects back. It uses a gradient from separate pans. This provides a cross-check using different visual features, but shares the plane assumption. Changing that gradient by ±0.00005 changed the result by up to 17.2 px on one diagonal. This sensitivity is not a statistical confidence interval. A planet may also sit above the mathematical plane. There is no game telemetry or visible ground truth at an empty coordinate. The largest error in this small sample does not bound future misses.

[Steering records](drive.csv) contain sparse updates at command changes and regular log intervals. Trials −3 through 0 are the earlier controller. All four stopped early as repeated keyframe resets discarded the parallax baseline. Trials 1–19 correspond to the rows of endpoints.csv. The revised tracker adjusts the coordinate against the original key while retaining the current reference. No trial in this batch needed the weak-frame recovery path. Automated tests exercise that path.

## Camera and stick measurements

- [Preflight](precision.csv) recorded 18 left stick inputs on PSPen's consuming layout panel. The maximum measured vector error was 1.04 px or less. All released. The fixed radius was 188 px. [Timing](timing.csv) is the corresponding timing check.
- [Motion](motion.csv) contains 20 actual pans. At wide zoom, 4% showed no clear motion and 8% produced repeatable motion. This brackets the effective threshold in that view. It does not locate a universal dead zone. At the planet's depth, horizontal speed increased from about 110 px/s at 8% to about 400 px/s at 16% and about 600 px/s at 20%. At 16%, vertical travel was about 100 px/s. This informs the nonlinear direction correction and the choice of 8–16% for steering.
- [Stick edges](edges.csv) and planet positions share video timestamps on trials 11–20. [Braking estimates](braking.csv) use the first frame over 60% of peak stick-image change, first and last motion above a 1 px threshold, a middle velocity fit and displacement remaining at visible release. Median visible onset was 83 ms. Median remaining travel was equivalent to 77 ms at cruise speed. The controller adds frame age and updates the forecast from observed velocity and any completed braking pass. Rise and fall are differences of adjacent 50 ms velocity estimates. Their noise, including a positive fall in trial 14, precludes a universal acceleration constant.
- [Replay validation](validation.csv) covers 24 physical pans recorded as in-memory video at 1280 × 800 and fed to the C# tracker at 960 × 600. The laptop processing times are separate from the on-device measurements. These are endpoint feature errors after a commanded pan, independent of steering. The initial close vertical test missed by 15 px and lost 24 frames. Triggering the perspective fit from surrounding motion reduced the two repeat errors to 0.4 and 0.8 px. Replay continues through weak frames to diagnose them. Live mode releases immediately.

## How to repeat

Use a fresh ignored output directory in PSPEN_LAB_DATA to preserve this dataset. Before real camera moves, follow the lab preflight on the consuming Check layout overlay. Use only a paused, focused system map with the correct controller layout and authorization. Keep PSPen paused for host-driven input. The Python scripts need the lab's PyAV, OpenCV and NumPy environment.

1. Build camera_lab/SpatialReplay in Release. The harness reads RGBA frames over stdin. precision.py measures repeated pulses. validate_flow.py runs a sequence of real pans against the isolated blue planet. braking.py prints CSV from existing paired traces without touching the device.
2. For the on-device steering test, build with PSPEN_PAN_TEST, start Live, share PXPlay and wait for Map auto. Check the reticle, pause bars and neutral input before each move. Record the blue planet with endpoint.reference(), trigger one labeled diagnostic button, wait for the final log and neutral stick, then repeat the reference reading. Pass both observations, the signed offset, phase, reported error, gradient and view to endpoint.evaluate(). Reject ambiguous planet detections.
3. Pause and reinstall the normal Release APK with the same signing identity. Confirm there are no Test buttons. Leave physical pen and gameplay tests to the player.

Blank scenes, occlusions, rapidly changing camera angles, different systems, galaxy view and other consoles remain unverified. A missing frame stream, weak feature support, failure to converge or loss of focus ends stick output. Live mode never switches to a timed blind move.
