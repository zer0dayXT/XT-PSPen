# Test 3 · long moves in Arrakis

The SM-X930 ran PXPlay in full-screen landscape at 2960 × 1848 with the game paused. The left stick used 40% of its 188 px radius. The measured orbit axis ratio was about 0.57 and the stellar radius about 120 display pixels. The star was larger than the previous detector's 80 px limit. The toolbar zoom estimate was unreliable, so the planner used image measurements. All captures stayed in RAM.

## Independent checks on the star

The laptop ran the C# checkpoint planner on 960 × 600 images. ADB delivered the resulting stick inputs. A separate OpenCV fit of the star in the full-resolution image measured distance from the fixed pointer at (1480, 924). This checks the endpoint independently of the planner's reported distance, though both methods observe the same video stream and star. The test starts from an automatically located star and bypasses S Pen recognition.

| Target relative to pointer | Start distance | Holds | Final error |
|---|---:|---:|---:|
| Right, slightly above | 353 px | 2 | 128.5 px |
| Left | 361 px | 3 | 7.7 px |
| Upper right | 517 px | 4 | 5.3 px |
| Right, repeat from a different position | 346 px | 2 | 9.6 px |

On the first rightward run the planner measured 117.5 px remaining after the first hold. The independent reading was 117.4 px. The second hold lasted 444 ms and moved the star about 245 px horizontally. The planner detected the increased error and stopped. The cause of the extra travel is unresolved. A separate attempted diagonal run had no solution on its starting frame and sent no checkpoint input. It is excluded from the four completed runs. The sample is too small to establish an improvement across zoom levels, camera angles or systems.

## On-device check on a planet

A temporary toolbar action passed the coordinates of Arrakis I (680, 1069) through the Android map tap handler and Shizuku. The initial distance was 813 px. Five holds took 8.65 seconds including observation time. The estimated distances after each hold were 642.7, 478.2, 318.3, 170.9 and 8.6 px. Local matching contributed on holds 2–4. The last reading used the system projection. The game highlighted Arrakis I at the pointer, with its center slightly to the left. The final pixel error was not independently measured. No Cross was sent. The release build omits the diagnostic action.

## Interpreting the results

The tracker searches up to five patches around each checkpoint's target using at most two workers. Two matching patches must agree. Where possible it checks the displacement against the projected system plane. With no usable projection it can try a shorter step using the intermediate pitch from Test 2 and requires local tracking to continue. A weak target, a stationary background, a planet above the plane or an obscured object can still cause loss or drift.

PSPen waits at least 500 ms after release for two readings within 4 px. It accepts a remaining distance of at most 11 px. Insufficient progress, inconsistent movement, loss of reference or the limits of 10 holds and 30 seconds can stop a trip. A stop clears the queued selection on a failed move.

## Reproduction and data

Follow the [camera lab setup and preflight](../README.md) with a fresh output directory and the same measured controller layout. Build `dotnet build camera_lab/Replay -c Release`. With authorization, a paused map, a visible star away from the pointer and PSPen paused, run `python camera_lab/checkpoints.py new-label`. This sends real camera inputs. Keep the camera pose fixed throughout a run. The archived runs reused the verified Test 2 input preflight for this tablet and layout.

- [Inputs](inputs.csv), [landings](landings.csv) and [timelines](timelines.csv) include training, repositioning and validation. Join by input ID.
- [Checkpoint results](checkpoints.csv) use absolute start and observed positions. The expected and measured residuals are relative to the pointer. Match each label and leg to the ordered checkpoint inputs for that state.
- [Planet log](planet.log) records the separate Android test. Stick timing and estimated distance come from PSPen.
