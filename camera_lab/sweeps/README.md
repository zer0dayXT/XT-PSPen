# Vertical camera motion at the four limits

These are the four 4K Sol clips in the local `PS5a` folder. The console records at approximately 59.94 FPS. The analysis uses 9,698 frames and 30 vertical sweeps, including partial sweeps. Geometry 4 shares the C# vertical predictor with the replay. The original analysis and Geometry 3 release are preserved at `geometry-3`.

## Measurements

| Recording ending | View | Passes | Median vertical speed at center | Typical step per moving frame | Median gradient per pixel |
|---|---|---:|---:|---:|---:|
| 104609 | Near overhead, wide | 8 | 4,732 px/s | 86.37 px | 0.0000664 |
| 104811 | Near overhead, close | 4 | 11,302 px/s | 197.09 px | 0.0000650 |
| 104919 | Steep, wide | 12 | 1,667 px/s | 29.18 px | 0.0010464 |
| 105953 | Steep, close | 6 | 1,695 px/s | 28.61 px | 0.0010350 |

The user identified the sweeps as full stick. The pitch and zoom labels are inferred from the view. Pixel units refer to a 2960-wide tablet display with the 16∶9 video centered. The speed at the closest zoom was about 2.39 times the wide speed near overhead and about 1.02 times the wide speed at the steep angle. The steep difference is small relative to the spread of the passes. A single multiplier for zoom would miss this behavior. Full-stick speed does not calibrate the smaller deflections used during Live steering.

[Pass measurements](passes.csv) use image-motion direction, opposite to camera direction. Bounds mark movement on the recording. The four collections include 45.87 seconds of gaps between passes. In 104811 the gaps between 6.27 and 10.63 s and between 18.79 and 23.71 s are especially clear. In 104919 the gap between 4.05 and 4.52 s is brief. Sparse sky frames and a motionless view at a boundary do not prove physical stick release. No velocity fit spans a gap. Each center speed is the median across passes with a usable center crossing. The opening partial pass of 104919 lacks one.

- The Python extractor uses presentation timestamps, change in luma and forward/backward optical flow to inspect motion. Changes in menus and labels can produce isolated spikes. The time windows in `measure.py` were reviewed against the recordings. A matched corner count alone cannot identify the map.
- At wide zoom, the reference is the blue disc of Neptune. The measurement excludes larger fixed-size fleet badges. A straight vertical sweep should keep its unprojected X constant. The fitted slope divided by the intercept in `x = intercept + slope × y` estimates the perspective gradient independently of timing. Lateral input, illumination and partial occlusion affect this check.
- Close views use narrow vertical strips at the middle and 100 native pixels on either side. Suppressing stationary sky and fixed overlays exposes the moving ridges. Mutual nearest matches in the observed direction link similar peaks between adjacent frames. Tracks split at gaps. A crossing must traverse over 460 display pixels. The feature can be a line crossing slightly off the meridian, so its vertical motion is an approximation to that of a fixed map point.
- For each close track, search the gradient that minimizes the mean capped relative deviation from a common plane step. Exclude steps below 1.5 px from this fit. Retain the estimate when the deviation is below 3.2%. The median of pass medians before the last pair of sweeps gives the two gradient values used by the replay. The corresponding wide clips provide independent geometric checks.
- Time-based speed uses the slope of unprojected Y against actual elapsed seconds near center, including duplicate frames. The fit spans up to ±420 px near overhead and ±140 px in the steep view. The per-step column excludes duplicates. Multiplying it by the nominal recording rate can therefore overestimate speed.

## Forecast experiment

For a reticle-relative row `y` and gradient `k`, the existing plane transform is `z = y / (1 + k y)`. A screen velocity measured over the previous interval can be stale by the time the camera reaches a new row. Repeated frames can also make the most recent estimate unreliable.

For each of three roughly 50 ms intervals, estimate the vertical velocity on the plane. Convert the median back to the local screen velocity at the most recent point. Both predictors then use the same bounded `LiveGeometry.Predict` function.

```text
v[i] = (y[i] - y[i-1]) / ((1 + k y[i]) (1 + k y[i-1]) Δt[i])
v_screen = median(v[1], v[2], v[3]) (1 + k y[3])²
```

The candidate falls back to the original estimate outside the steep view, above 1,600 px/s, near the horizon, across a sign change or pause, or if the slowest interval is at most 56% of the fastest. Intervals must be 38–65 ms. Those are conservative experimental gates. Both estimates use the same timestamps and gradient. The baseline uses the release's 0.72 exponential blend initialized from the oldest of three intervals. The comparison measures vertical position five frames later, roughly 83 ms. It excludes the rest of the controller and does not simulate a release.

| [Forecast results](forecast.csv) | Windows | Median error in px, baseline → candidate | 90th percentile in px |
|---|---:|---:|---:|
| Steep close, all six sweeps | 11,269 | 7.51 → 2.49 | 33.06 → 27.07 |
| Steep close, approaching center at up to 850 px/s | 3,275 | 5.39 → 1.41 | 16.79 → 11.46 |
| Steep close, final outward sweep at 45.96–54.25 s | 1,842 | 9.01 → 3.99 | 43.25 → 31.12 |
| Steep close, final return at 58.08–66.98 s | 1,793 | 7.26 → 2.31 | 26.58 → 23.01 |
| Steep wide, all sweeps | 271 | 40.55 → 38.86 | 119.86 → 119.86 |

In 105953, 7,713 forecasts improved, 1,860 worsened and 1,696 stayed the same. In 104919 only 56 windows activated the change. The wide view includes abrupt slowdowns near the system limits. The near-overhead path was unchanged. No track in 104811 had the 15 consecutive usable samples needed to compare forecasts. Pass 0 rows in the CSV pool the corresponding clip. The final two passes of each clip were excluded from gradient fitting. All clips were inspected during development. Overlapping windows, adjacent scan strips and repeated sweeps are correlated.

## Geometry 4 controller replay

The shared predictor reproduces every row of the original forecast CSV. A [second comparison](servo.csv) runs the Live controller itself. It compares both forecasts at the first possible plane update, before the new prediction can change the input history. The samples come from uninterrupted windows moving toward the center. Each window starts with two synthetic stationary observations for acquisition. The recorded rows are then fed to the controller as a vertical target with 25 supporting features and confidence 0.95. The test sets frame age to the measured five-frame interval minus the initial 77 ms coast so the forecast coincides with the reference frame. This age is a replay parameter.

The controller starts its velocity filter at zero, checks every frame for tracking jumps and excludes windows where it halted or braked before the comparison. The slow subset uses the mean approach speed across the nine recorded frame intervals. The feedback from controller output to the game is absent. Neither replay measures final landing error.

| Approaches reaching comparison | Windows | Median error in px, Geometry 3 → 4 | 90th percentile in px | Improved / worse / unchanged |
|---|---:|---:|---:|---:|
| Steep close | 4,185 | 6.84 → 1.71 | 21.54 → 16.33 | 2,931 / 1,224 / 30 |
| Steep wide | 25 | 56.01 → 53.30 | 79.34 → 75.07 | 5 / 0 / 20 |

Most steep close windows come from passes 1, 3 and 5. The reverse sweeps contribute only 44 windows. Wide coverage is sparse and no overhead window qualified. These results favor one view and direction. The clips cannot establish input latency, braking after release, low-deflection response, diagonal accuracy or empty-space landing error.

Live limits this adjustment to steep taps with horizontal offset at most 20% of vertical offset, applying the same check to the current attempt and filtered velocity. Confidence must reach 0.72. On a reference switch, weak sample, new attempt or recovery the controller clears the history. The old filter runs independently throughout. On a `Live Settle` release with `speedModel=plane3`, compare `stop` and `emaStopY` with the next settled position before another correction. Compare against a separate visual reference to detect errors shared by both predictions.

## Connecting the wide and close views

The wide recordings show several orbits at once. The extreme close-ups show their crossings in sequence. The [crossing analysis](ring_timing.py) uses the [wide-view radius measurements](../geometry6/radii.csv) from Sol at 5.00 s in 104609 and 7.01 s in 104919. It takes the first six radii from each chosen frame in rectified tablet pixels. The two sets have their own projected scale. No outermost orbit is assumed to be the system boundary.

For each close sweep, estimate the time a moving line crosses the reticle row from its local trajectory. Require agreement in at least two of three nearby columns. Use the midpoint of the longest bright interval near the reticle as a separate approximate timestamp for crossing Sol. Fit `crossing = bright midpoint + offset ± radius × time per unit` for both sides together. The sign refers to the order in time. This assumes a roughly central pass and that the observed concentric pattern represents the same orbits. Individual lines are unlabeled.

Freeze the offset and slope separately for each direction, taking the median across earlier fit passes. On the final outward and return passes, use only the new bright midpoint to place the pattern in time. Compare all twelve predictions per pass to the nearest line crossings. Check that the selected detections are distinct. All recordings had already been inspected, so this is a check on repeated sweeps, not a blind test on another system.

| [Close-view test](ring_timing.csv) | ms per wide-view radius pixel, image down / up | Median absolute timing error per pass, down / up | Within two frames at 59.94 FPS |
|---|---:|---:|---:|
| Near overhead | 4.47 / 4.53 | 15.29 / 14.11 ms | 21/24 |
| Steep | 5.00 / 5.07 | 8.85 / 12.97 ms | 24/24 |

These are elapsed times during a full-stick vertical sweep. Never multiply a raw S Pen pixel distance by these coefficients. The radii are in the wide reference frame, and the timing already includes the camera motion at the close endpoint. The fit does not isolate optical zoom from movement speed. It provides reference travel times for visible or occluded map geometry. It cannot establish the transfer curve between endpoints, response to smaller stick deflections or the time between input release and rest. At 11,302 px/s near overhead, even one 16.7 ms frame corresponds to roughly 189 px. The timing check alone cannot certify a precise landing.

## Reproduce

From the repository root, use .NET 11, the Python packages in [requirements.txt](../requirements.txt) and the original recordings under `PS5a/`. The tools read clips locally, send no device input and store only numeric measurements and a chart in `artifacts/sweeps`. No screenshots or decoded video are saved.

```powershell
python camera_lab/sweeps/extract.py
python camera_lab/sweeps/measure.py
python camera_lab/sweeps/ring_timing.py
dotnet build camera_lab/sweeps -c Release
dotnet camera_lab/sweeps/bin/Release/net11.0/SweepReplay.dll | Set-Content artifacts/sweeps/forecast.csv -Encoding ascii
dotnet camera_lab/sweeps/bin/Release/net11.0/SweepReplay.dll --servo | Set-Content artifacts/sweeps/servo.csv -Encoding ascii
python camera_lab/sweeps/chart.py
```

Compare `passes.csv`, `forecast.csv` and `servo.csv` in the output directory with the checked-in copies. The generated `timing.png` plots log-scaled frame change and camera direction for each recording.
