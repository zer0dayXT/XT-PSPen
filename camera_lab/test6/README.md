# Test 6 · upward tracking on PS5 Pro

These tests used the physical SM-X930 at 2960 × 1848 with the PXPlay controller visible on the paused Sol system map. Coordinates are display pixels relative to (1480, 924). Only numbers were retained. The baseline is the annotated tag `test-5`.

## Same frames, two trackers

[Six short camera pans](mars.csv) at 16% left stick produced six sequences. Each was replayed through both C# trackers with two high targets and one horizontal control. The targets are virtual points, so these rows measure how well each tracker transports a point across the frame. The camera did not try to center each replay point.

| Target offsets | Comparisons | Median Test 5 discrepancy | Median Test 6 discrepancy |
| --- | ---: | ---: | ---: |
| (0, −550) and (−425, −440) | 12 | 0.95 px | 0.50 px |
| (175, 0) | 6 | 1.50 px | 1.50 px |

Eleven high-target estimates got closer to the reference, one tied at the recorded precision, and all six horizontal results were unchanged. These are paired observations from six pans in one view. They cannot establish subpixel landing accuracy.

The independent reference used the orange disc of Mars before and after the pan, projected to the test point with the previously measured gradient 0.001. The first 327 ms run used video endpoints. Later runs used full display captures. An obscured Sun and ambiguous planet detections were excluded. The choice of gradient affects the estimate, particularly far above the reticle. The pitch column is the tracker seed, including a deliberate default-pitch trial on an upper-left pan. The weak columns count frames with confidence below 0.48 or fewer than seven supporting points.

## Live checks before the final refinement

The diagnostic toolbar feeds the recognized tap callback, bypassing pen recognition. A 600 px upward tap from near Sol moved for several seconds, then stopped with 234 px still estimated. A downward move changed the position of the belt and orbits, and returning upward reached essentially the same boundary. A further upward command gave almost no vertical movement. This is consistent with the system boundary. The log alone cannot distinguish a boundary from a static sky overwhelming the map features. In fact, a short downward move near the edge visibly moved the orbit even though the point tracker reported no progress.

After returning toward Sol, the (−460, −435) tap settled with an estimated 5.3 px residual. An approximate independent check using Pluto near (703, 636) and (1013, 1498) puts it around 20 px at gradient 0.001. The foreground label partly covered Pluto. Changing the gradient by ±0.00005 shifts the inferred vertical result by about 28 px. This is a rough check only.

Starting farther down the system allowed the 600 px upward tap to finish. The pitch estimate went from 0.76 to 0.35. After 9.36 seconds the app estimated a 6.2 px residual. The two dashed orbits bracketing the original coordinate had moved from about −618 and −586 to −167 and +32. Projecting each separately at gradient 0.00105 suggests the target was still about 60 px above center. This led to the following refinement.

## Long vertical sweep

[Orbit measurements](orbits.csv) give the vertical positions of two thin lines at the display center column, relative to the reticle. The peak detector averaged the gray intensity above the local background in an 80 px strip. Both lines were identified by inspection. These are rounded pixel readings. The lines are nearly horizontal here, so this test cannot assess sideways drift.

Seven downward pulses at 16% deflection produced 555 video frames. Replaying in reverse gave an upward sequence with known endpoints. The white line started at −579 and ended at +32. Test 6 initially predicted +90.4. Refining the perspective gradient between the coarse grid values reduced that to +64.3. The orange line went from −613 to −167 and was estimated at −147.3 after refinement.

The two lines give a gradient near 0.001036 when their flattened displacements agree. At that tilt the remaining errors amount to roughly 1.8% excess travel in the plane. Test 6 discounts that fraction of measured vertical travel on steep, long, nearly vertical upward moves. The correction fades for shallower views, shorter distances and diagonals. It does not change the raw coordinates used for matching or the stick timing directly.

| Sequence | White line measured | Estimated | Orange line measured | Estimated |
| --- | ---: | ---: | ---: | ---: |
| Calibration, 555 frames reversed | +32 | +34.9 | −167 | −166.0 |
| New upward sweep, 545 frames | +36 | +39.4 | −165 | −163.9 |

The fresh sweep used seven 1100 ms upward inputs and the same camera view. Both replays started from default pitch 0.76. No frames fell below the confidence threshold. This tests vertical image tracking only. No fresh full tap or independent zoom or pitch was tested after the final adjustment. Full tap error also includes lateral motion, braking and loss of reference. The short Mars comparisons above preceded the long-sweep adjustment.

## Repeating the comparison

Build `camera_lab/SpatialReplay` in Release in both this checkout and a separate checkout of `test-5`. Use the [lab preflight](../test5/README.md) with a fresh ignored directory in `PSPEN_LAB_DATA` and a verified 16% left-stick entry in `precision.csv`. The Python environment needs OpenCV, NumPy and PyAV.

With permission for a real camera move, pause PSPen, confirm a paused and focused system map, and place Mars in the upper-left measurement region. Running `python camera_lab/compare_upper.py <Test-5-SpatialReplay.dll> 270 460 --pitch .35` sends one upward camera pulse. The script reuses the RAM frames across both builds and appends numeric results to the output directory. Angle 0 is right and 90 is down.

For the long sweep, use the same guards and 16% preflight. Collect each pulse with `Video(True)` at 1280 × 800. Retain frames at least 14 ms apart from just before the pulse until 1.6 s after its start. Downsample to 960 × 600 with area interpolation and concatenate the seven sections in memory. Read the peaks from full-resolution endpoints. Feed each starting offset independently to `flow.run`. The two reference offsets are specific to this view.
