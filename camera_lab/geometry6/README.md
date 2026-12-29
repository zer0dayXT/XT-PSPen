# Geometry 6

The Geometry 5 session included 298 short forecasts. Mean errors were 4.04 px for Geometry 4 and 4.19 px for Geometry 5. Horizontal predictions favored Geometry 5. Four long sideways moves stopped consecutively, three before the new predictor ran. The observations motivated a blend and more cautious acquisition. They do not establish that Geometry 6 lands more accurately.

## What learns

Each tap starts with the tablet's saved model. A new installation weights both estimates equally. During stable steering, compare the two predictions and the blend to the same tracked point 70–100 ms later. A moving, well-supported point track can update the weights. Weak tracking, reference switches, uncertain perspective, a single orbit reference and abrupt changes are excluded from learning. A change in the filtered direction can change which model is favored.

The model tracks error advantage in eight direction sectors, three tilt bands and four estimated zoom bands. Each update discounts earlier evidence by 4%. Related directions share information only within the same sector. Evidence and weights are bounded. The local settings store contains aggregate numbers. Tap positions and imagery are excluded. Compare the last cumulative `pairs`, `g4Mean`, `g5Mean` and `g6Mean` per move, weighted by pairs. Predictions share tracked coordinates and joystick history. Score actual landings, interruptions and failures separately.

## Orbit radius checks

The system boundary is ambiguous. PSPen measures several projected orbital radii, rectifies them to the map plane and looks for a common scale. It requires two consistent observations. Cached patterns are anonymous and may be reused across visits while the Android process lives. Up to 24 patterns are retained. The algorithm rejects competing matches, but different systems with indistinguishable geometry cannot be identified uniquely. Tilt and zoom commands invalidate the active scale. A fresh match can extend a pattern with newly visible rings while retaining its reference units. The first accepted view defines 1×. A scale above 1.5× limits initial stick deflection during the first 300 ms. It cannot provide travel time by itself.

In the [79 sampled frames](radii.csv) from the supplied clips, 26 had at least three usable radius candidates. This measures single-frame coverage. The operational matcher also needs a second stable reading. Neither closest-zoom recording yielded enough circles. The unit test reuses measurements from wide Sol at 5.00/7.01 s in 104609 and 4.00/7.01 s in 104919. It checks consistency across tilt extremes with synthetic observation timing. It does not validate automatic recognition across different systems during gameplay.

Reproduce the numeric sample from the repository root with the original clips, .NET 11 and the existing Python environment. Frames stay in memory.

```powershell
dotnet build camera_lab/SpatialReplay -c Release
python camera_lab/geometry5/poses.py camera_lab/SpatialReplay/bin/Release/net11.0/SpatialReplay.dll --radii
dotnet test PSPen.Tests -c Release
```
