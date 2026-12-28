# PSPen Geometry · PS5 camera replay

The comparison uses the C# Live tracker from `Sharpshooter` (`f57f2d7`) and Geometry (`275b93c`). It measures where the tracker thinks a point went during recorded motion. It excludes PXPlay latency, Android frame scheduling, stick control, braking and the final landing in a live session.

## What the recordings changed

| PS5 clip ending | Observation | Change in Live |
| --- | --- | --- |
| 084422 | The ring and visible disc of Neptune can differ in position and apparent size as zoom changes. | Preserve the tapped map coordinate. Use extended texture or orbit evidence to acquire a view. No planet or label becomes the target. |
| 085227 | Fleet labels obscure parts of the rings around Sol at several tilts. | Estimate pitch from several incomplete rings around a bright core. Count independent angular sectors, require separate radii and reject ambiguous fits. Keep the existing pitch prior when evidence is weak. |
| 085437 | The apparent height of Uranus varies from about 19 to 30 native pixels with screen position. | Apply a bounded perspective gradient for all directions, refine it from motion and project the predicted coast onto the plane. |
| 085605 | The rim and fleet marker can move while the reticle and sky stay fixed. | Cap stationary votes, retry changed patches over a wider area and withhold steering when only the sky is visible. The rim does not reveal the precise limit of stick travel. |

The [limb measurements](uranus-observations.csv) come from the original 3840 × 2160 recording. Use the first 14 detections through 19 s to avoid counting the two repeated final observations. Least squares gives the following fit, assuming roughly fixed zoom and pitch during this sweep.

    y = (y4K − 1079.5) × 2960 / 3840
    apparent height in 4K pixels ≈ 26.555 × (1 + 0.00108055 × y)

Both axes use the scale of the 16∶9 video inside the tablet display. The fit has 0.42 native pixels RMS error in apparent height. It supplies a steep-view bound. Other poses still need feature motion or geometry from visible orbits. The tracker unprojects the tap and surrounding map onto a common plane. For screen position p, projected velocity times coast interval v and gradient k, the local prediction is `p + v / (1 − k v.y / (1 + k p.y))`. The app limits the correction near the horizon and on noisy estimates.

## Replay results

For each short moving window, fit the limb of Uranus independently at both ends using radial gradients and an ellipse at native resolution. Give both trackers the initial coordinate and the same pitch prior of 0.35. Hide the planet behind a fixed color mask over its path on every frame. This tests whether the surrounding field carries the hidden coordinate correctly. The reference is a measured planet center and remains subject to lighting, compression, depth and perspective errors.

| Metric | Sharpshooter | Geometry |
| --- | ---: | ---: |
| Usable moving endpoints | 13/13 | 12/13 |
| Median error on the 12 common endpoints | 207.53 px | 2.15 px |
| Largest error on the 12 common endpoints | 344.37 px | 9.07 px |
| Within 10 display pixels on the common set | 5/12 | 12/12 |
| Sky-only views accepted in the rim clip | 2/2 | 0/2 |

The [per-window results](replay.csv) omit error for rejected endpoints and static views. The 1.87 s window lost confidence in Geometry. Sharpshooter returned a point 267.09 px from the reference there. Six windows were used in development, then seven more were checked. Several overlap and all moving windows come from the same steep view. This small, difficult sample cannot establish typical game accuracy.

The other 13 views repeat one frame three times with a prior of 0.76. They check acquisition across zoom, tilt and rim conditions. The moving windows used point tracking throughout. The separate orbit fallback was tested with synthetic faint curves and stationary stars. A single arc still cannot independently certify sideways accuracy. Multiple orientations can constrain a small lateral correction when the image fit improves.

## Reproduce locally

Keep the original four WebMs under `PS5/`. Use .NET 11 and Python with PyAV, OpenCV and NumPy. From the repository root, build the two readers into separate directories. The directory names label the CSV rows.

```powershell
git worktree add --detach ../PSPen-geometry-baseline Sharpshooter
dotnet build ../PSPen-geometry-baseline/camera_lab/SpatialReplay -c Release -o artifacts/geometry/baseline
dotnet build camera_lab/SpatialReplay -c Release -o artifacts/geometry/candidate
python camera_lab/geometry_clips.py artifacts/geometry/baseline/SpatialReplay.dll artifacts/geometry/candidate/SpatialReplay.dll | Set-Content -Encoding ascii artifacts/geometry/replay.csv
git worktree remove ../PSPen-geometry-baseline
```

Frames stay in memory. The runner omits windows without two usable limb fits or with displacement outside 10–360 display pixels. A usable endpoint requires finite coordinates, confidence at least 0.48 and seven supporting features. See [the tablet setup](../../README.MD) for the separate live test.
