# Geometry 5 comparison

Geometry 4 is tagged at `904793b`. Geometry 5 adds a second tilt estimate from the normals of incomplete orbits. It checks for multiple radii and distinct angular sectors in the rectified plane. In [79 samples](poses.csv) from the supplied console clips, the star-centered fit returned a pose in 12. The two fits together returned a candidate in 29. This measures coverage only. The remaining views need recent history, independent motion, or the default camera estimate.

## Tracking

The [Geometry replay](../geometry/README.md) masks Uranus throughout each short moving window and tracks the original position using surrounding features. The independent location of the planet at the end supplies the reference. Results use tablet pixels. The 13 windows overlap. Both versions use identical frames and the same 960 × 600 replay path on the laptop.

| Starting estimate | Within 10 px, G4 → G5 | Frames accepted out of 147 | Median accepted error | Worst accepted error |
|---|---:|---:|---:|---:|
| [Default 0.76, no history](cold.csv) | 7 → 9 | 133 → 146 | 2.85 → 2.99 px | 26.60 → 26.60 px |
| [Supplied 0.35](known.csv) | 12 → 13 | 141 → 147 | 2.15 → 2.16 px | 9.07 → 9.07 px |

Both runs accepted 12 endpoints in Geometry 4 and 13 in Geometry 5. All 12 common endpoints with supplied pitch had unchanged errors. The comparison includes 13 additional stationary checks without a measured endpoint. The app preserves a recent trusted frame before features disappear, keeping the longer reference for ordinary motion. The recheck requires a moving match with at least 10 features, confidence of 0.72 or higher, and agreement within 32 px of the forecast. A failed match keeps the stick neutral.

## Steering and gameplay

The controller measures successive two-dimensional velocities after mapping all four observed positions to one common plane. It checks speed consistency and direction, takes the median on each axis, and projects the velocity back at the current target. The tests cover 36 directions at four pitch ratios under synthetic constant plane translation, plus reversals, gaps and recovery.

The recorded windows test registration only. No joystick commands were sent. For live comparison, score the two estimates on the same incoming frames using the last cumulative values on each tap. The logged means report Euclidean error in display pixels after 70–100 ms. They share the same tracker and steering history. A low prediction error cannot certify a correct landing if the tracker follows the wrong layer. Count dropped taps separately and check the landmark against the reticle.

## Reproduce

Build `camera_lab/SpatialReplay` in Release for the tagged Geometry 4 source and this branch in separate output folders. With the original recordings locally available, use the Python dependencies in [requirements.txt](../requirements.txt). Substitute the two DLL paths below. The replay labels builds by output folder name.

```powershell
python camera_lab/geometry_clips.py --cold G4/SpatialReplay.dll G5/SpatialReplay.dll
python camera_lab/geometry_clips.py G4/SpatialReplay.dll G5/SpatialReplay.dll
python camera_lab/geometry5/poses.py G5/SpatialReplay.dll
```
