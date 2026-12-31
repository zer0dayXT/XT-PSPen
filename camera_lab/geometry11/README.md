# Geometry 11 · Native sticks on PS5 Pro

The SM-X930 ran PXPlay in full-screen landscape at 2960 × 1848, with Stellaris paused over the Sol asteroid belt. Zoom read approximately 66% in PSPen, near overhead. Actual pitch and zoom are unavailable. The right stick reached the overhead limit in one direction. The reverse tilt visibly changed the perspective, then a return command restored the overhead view.

## Calibration

[measure.py](measure.py) requires a paused map, a clear reticle and idle PSPen. It registers the same gamepad as the app and checks raw axis codes, signed values, timestamps and releases with Android getevent. Android maps 0/1 to X/Y, 2/5 to Z/RZ and 9/10 to the two triggers. Commands include a full zero report on release. During initial setup a malformed lab release let the map continue moving after removal. Those trials were excluded. The corrected lab verifies both edges. In the app, cancellation and shutdown request neutral. A worker also sends neutral when an active stick loses the UI heartbeat for more than 400 ms. A hard process or transport failure could still prevent delivery.

The [70 measurements](calibration.csv) include 47 native pans, 16 touch pans, five right-stick commands and two return checks. Video was decoded in RAM at 1280 × 800. The calibration estimates motion from successive asteroid centroids, with direction reversed to describe camera motion in display pixels. The two right-stick rotation rows and three tilt rows are local image shifts only. They are not angular calibration.

[report.py](report.py) runs offline with NumPy. It regresses signed square root of displacement per second on signed command, using moving components above 36 px/s in the first 63 rows. For each axis, speed is approximately `coefficient × (input − offset) × |input − offset|` outside the dead zone.

| Fit | Components | Coefficient | Offset |
| --- | ---: | ---: | ---: |
| Touch pooled | 20 | 21868 | 0.0020 |
| Native X | 36 | 5350 | 0.0039 |
| Native Y | 14 | 5127 | 0.0044 |

Native 8% produced no measurable shift. At 10% only the negative X direction moved. Both directions moved at 10.8%. Geometry 11 scales Live power by 2.02, compensates for the 0.004 offset and suppresses tiny secondary axes. It rounds active components up to the first reliable band. The last approach can slow to 5.6% logical power. The model predicts from the axes after conversion. For other views it scales with the existing Sol cruise curve and applies pitch through the existing projection. The reference elevation and zoom are approximate. The synchronized Geometry 7 acceleration and initial braking times remain in use. USB video arrival timing includes capture and transfer delay. The right stick follows the configured drag limit directly.

## Paired results

The diagnostic build alternated between the Geometry 10 touch path and Geometry 11 native path, in opposite pairs with alternating order. Both used the same PXPlay session, camera, profile and tracker. Each path received 12 offsets of 52–167 px, once per mode. The gamepad remained present for smooth zoom on both paths.

| Mode | Mean miss | Median | 90th percentile | Worst | Live arrivals |
| --- | ---: | ---: | ---: | ---: | ---: |
| Touch, 320 ms | 6.83 px | 4.78 | 17.06 | 19.80 | — |
| Native, 320 ms | 4.29 px | 4.20 | 6.85 | 9.45 | — |
| Touch, Live 2.0× | 5.42 px | 5.31 | 8.38 | 10.51 | 11/12 |
| Native, Live 2.0× | 4.80 px | 4.69 | 6.27 | 7.86 | 12/12 |

[Fixed](fixed.csv) holds use the same nominal deflections and a common 320 ms deadline. [Live](live.csv) starts at the recognized tap callback and includes visual braking and corrections. Median time to the last outcome was 852 ms for touch and 881 ms for native, including a touch correction-limit stop. Native landed closer on 7 of 12 pairs in each mode. Live trial 13 recovered once. All outcomes are included.

[compare.py](compare.py) independently votes over centroid differences between pre-move and settled frames without a target prior. The estimate is the median translation of nearby belt landmarks. Median within-match spread was 2.4 px in Live. This spread describes landmark agreement, not a confidence interval. The 0.62 px difference in Live means is small relative to that variation. This single scene cannot establish a general accuracy improvement. Long moves, sparse views, high tilt, different zooms, finger interaction and physical S Pen recognition still need player testing.

## Repeating the test

Build with `-p:DefineConstants=PSPEN_STICK_TEST` only for authorized camera tests. Check a paused, focused map, many visible belt rocks, Map auto and no fleet. Locate **Compare** on the active toolbar before running the script. It accepts the zero-based start, exclusive end, verified button X, toolbar left and right bounds, output CSV path and optional `--live`. Each press sends one camera command. Restart mapping between modes. The player starts Live and approves PXPlay sharing. The test log must agree with the trial number and selected path. Rebuild without the flag before returning the tablet.
