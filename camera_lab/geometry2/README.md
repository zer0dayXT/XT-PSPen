# Geometry 2 · steep views on PS5 Pro

Geometry 1 is tagged `geometry-1` at `2d0f0b5`. The original signed APK has SHA-256 `2b90aa2770a6882348f2025863ab2f5b5db9763a413cfec8ed5bd2d8ffb11e2f`. Geometry 2 updates the Geometry package in place to keep its private settings. For a rollback with newer Android version checks, build the tag with the original signing identity and an application version code above the installed version, then install with `-r`. Sharpshooter remains a separate app.

## Evidence and changes

During the Geometry 1 tablet session the first 37 taps included 32 estimated arrivals, three stops and two interruptions. Nine of 16 steep-view taps arrived. All 15 final taps after zooming were at least 481 display pixels above the reticle. All started with the default 0.76 ratio and stopped early. Eleven of those reported only background visible. The logs cannot isolate tilt from zoom, distance or a system boundary.

- While the map is active, sample idle frames for incomplete rings about four times per second. Combine these observations with the existing camera probe and independently refined motion fits. Require two agreeing observations separated by at least 50 ms. When the current tilt is missing, a steep ratio can be reused for up to 30 seconds. A new measurement takes priority. The history is confined to the current map and Live session.
- A sky-only starting frame cannot move the stick. When a previously tracked steep view changes and only stationary features match, release the stick immediately and keep the original coordinate. Give the tracker up to 350 ms without reliable data. Widen searches in the foreground during recovery. Require evidence of map displacement and wait for stability before resuming. Keep the existing video gap, correction and overall time limits.
- While following points, verify orbit ridge motion against recent reference frames. A distinctive arc may take over during a pan if the point estimate fails. A single arc still constrains only motion along the pan. A position inferred from one line cannot guarantee transverse accuracy.
- Far above center, reevaluate small changes in projected distance with both endpoints on the same plane. Require at least one display pixel of progress, a well-supported motion estimate and at least six plane pixels of progress for this exception. The 9 px arrival threshold is unchanged.

## Offline comparisons

Use the [Geometry 1 replay method](../geometry/README.md). Each row below covers 13 overlapping short moving windows of the same steep Uranus recording. Each build accepted 12 endpoints in each run. Each rejected the two sky-only views among the 13 static checks.

| Input condition | Within 10 px, G1 → G2 | Max accepted error, G1 → G2 | Median on common endpoints, G1 → G2 |
| --- | ---: | ---: | ---: |
| [Same starting ratio of 0.35](equal-pitch.csv) | 12 → 12 | 9.07 → 9.07 px | 2.15 → 2.15 px |
| [Simulated 15 second gap](tilt-gap.csv) | 7 → 12 | 26.60 → 8.54 px | 2.42 → 2.67 px |

The gap comparison supplies the default 0.76 ratio. Geometry 2 also receives two earlier simulated 0.36 readings. Geometry 1 has no such history at 15 seconds. The improvement mainly reduces large misses. The median on the 11 common accepted windows increased slightly. G1 rejected the 16.55 s window, G2 the 1.87 s window. This test assumes good earlier measurements. It cannot prove the camera will provide them during gameplay.

The moving windows used points throughout. The synthetic tests separately check a point-to-orbit handoff after a reference change, a high tap at (+394, −712) with temporary loss of the map, a stationary scene with changing tilt estimates and a sustained loss that must leave the stick neutral. Live camera response and final alignment still require physical gameplay.

### Reproduce

From the repository root with .NET 11, PyAV, OpenCV, NumPy and the local PS5 recordings, run

```powershell
git worktree add --detach ../PSPen-geometry1 geometry-1
dotnet build ../PSPen-geometry1/camera_lab/SpatialReplay -c Release -o artifacts/geometry/g1
dotnet build camera_lab/SpatialReplay -c Release -o artifacts/geometry/g2
$readers = @("artifacts/geometry/g1/SpatialReplay.dll", "artifacts/geometry/g2/SpatialReplay.dll")
python camera_lab/geometry_clips.py @readers | Set-Content -Encoding ascii artifacts/geometry/g2.csv
python camera_lab/geometry_clips.py --tilt-gap @readers | Set-Content -Encoding ascii artifacts/geometry/gap.csv
dotnet test PSPen.Tests -c Release
git worktree remove ../PSPen-geometry1
```

### Tablet test

Use the paused **Live** button in full-screen PXPlay and share PXPlay only. Compare ordinary and steep views at the same zoom first. Change zoom at a fixed angle and try the same directions again. Leave room inside the rim. For an upper target, watch where the intended point lands relative to the reticle. Log `Geometry 2 origin` for the effective initial gradient and seed. The earlier `Live tap` line only reports the probe prior. Watch `waiting=True`, `arcCheck=True`, `reference=arc`, `Recover`, `Aligned` and `Lost` in PSPen logcat. An estimated arrival alone cannot establish the true error.
