# Geometry 10 · PS5 Pro zoom, 0.58

## Video measurements

The supplied PS5b Sol capture ending in 144439 contains 18,513 video frames over 308.86 seconds at 3840 × 2160 and about 59.94 FPS. The controller and trigger axes are invisible. The recording measures how long the camera visibly moves, including settling. Only the tablet experiment measures virtual button contact.

[All 36 fast sweeps](ps5b-full.csv) show shorter inward movement than outward movement in the same view. Each row below summarizes paired sweeps. The pitch ratio is the estimated minor-to-major axis ratio of orbital ellipses, with 1 overhead.

| Clip time in seconds | Pitch ratio | Pairs | Median inward | Median outward |
|---|---:|---:|---:|---:|
| 1.85–15.87 | 0.97 | 4 | 485 ms | 726 ms |
| 60.96–75.06 | 0.34 | 4 | 468 ms | 726 ms |
| 203.84–216.47 | 0.76 | 4 | 501 ms | 768 ms |
| 229.60–241.59 | 0.61 | 4 | 551 ms | 785 ms |
| 254.22–259.41 | 0.40 | 2 | 568 ms | 785 ms |

The two extreme angles have similar durations. The intermediate series took longer, but slight differences in trigger pressure, capture cadence, smoothing and the motion threshold can also affect the result. A pitch-specific correction to button time needs controlled trials at those angles.

Light pressure on the physical controller gave a much slower sweep. Overhead, zoom-in lasted about 6.2 seconds at 19.25–25.44 and zoom-out took 6.6 seconds at 27.64–34.26. Some later sweeps contained pauses or pressure changes. For example, the outward sweep around 150–165 seconds split into five distinct periods. The application sends touchscreen button contacts through PXPlay and cannot specify an analog trigger depth with those events.

## Physical tablet test

SM-X930, paused Sol, PSPen paused, PXPlay landscape. The first frame showed a close-up even though the old dial reported 1%. ADB used the same Android touchscreen motion command as PSPen with separate DOWN and UP at the verified L2 and R2 centers. Dispatcher event ages provided durations. The streamed frames stayed in RAM. We checked the positions of planets, the star and the system rim after each group settled. The tests sent only L2 and R2.

The old 908 ms estimate added and subtracted opposite contacts as if both directions had the same speed. It also included time spent at a limit. The old 500 ms minimum blocked shorter calibrations. In one sweep using longer contacts, R2 produced the close view after 380 ms total. With 10–22 ms contacts the transition took roughly 26–28 pulses in and 30–34 out. Using a consistent 17 ms target makes the time budget less dependent on how fast the pen rotates.

The following separate checks applied one quarter of the proposed contact budget at a time, then an extra quarter to check for further movement. Numbers are cumulative dispatcher milliseconds. They include real scheduling variation and exclude gaps.

| Direction | ¼ | ½ | ¾ | Full | Extra check |
|---|---:|---:|---:|---:|---:|
| R2 from wide | 112 | 224 | 337 | 463 | 575 |
| L2 from close | 133 | 286 | 400 | 543 | 687 |
| L2 with shorter gaps | 128 | 271 | 414 | 546 | 687 |

All three views changed at each quarter. The last two frames in each row showed the same camera limit. This brackets the endpoints to within a group. It does not establish exact intermediate percentages or the first millisecond of saturation. These measurements exercise Android and PXPlay independently of the S Pen recognizer and Shizuku release scheduling.

## Implementation and limits

- The preset uses 27 × 17 ms for R2 and 32 × 17 ms for L2. Each small change accumulates in the angle budget. Once enough movement is requested, the output worker times UP from the DOWN dispatch clock. Only one pulse is in flight. Successive starts are at least 55 ms apart. Very fast turns can exceed the output rate. The app drops any remaining request when the gesture ends.
- The display debits measured duration and keeps fractional progress. Ranges up to 700 ms use pulses. Longer custom ranges retain continuous presses. Separate timings survive upgrade. The provisional 908 ms values are replaced once on Pro assignment profiles. Custom calibration is still available down to 200 ms. The real camera can drift when the console misses input, the player uses a physical controller or the game changes views.
- For manual validation, check the dial against both ends over four slow circles in each direction. Inspect `Zoom turn steps=`, `contacts`, `R2ms`, `L2ms` and `estimate`. A full turn produces about 50 angular steps. Verify the actual frame as well as the estimated percentage. The last tablet check ended at the wide view.
- The Geometry 7 controller and the shadow estimators are unchanged. The new dial supplies their zoom input. Historical observations may have used incorrect zoom values. No existing learning tables were erased.

## Perspective finding

For slow sweeps only, sum log(1 + median radial flow) on successive two-frame intervals. Four overhead traversals gave absolute totals of 4.24–4.27. Steep traversals at 104.20–112.13, 119.79–126.01, 168.30–177.44 and 180.51–192.04 gave 2.30–2.42. The final group near pitch 0.40 gave 3.13–3.35. This is a view-dependent image statistic. The bright star surface, occlusion, perspective and label movement change the distribution of features. Using this value directly as a map-plane zoom multiplier would bias navigation. A future optical correction should compare the same persistent plane features after inverse projection and reject frames without shared geometry.

## Reproduction

Run `python camera_lab/geometry10/zoom.py` from the repository root with PyAV, OpenCV and NumPy installed. The script processes luma in RAM and writes numeric CSVs under artifacts. Use `--reuse` to rerun the report on the saved measurements. The field mask excludes the outliner, top and bottom bars and Sol tooltip. The detector combines consecutive frame difference with two-frame radial optical flow. It groups brief gaps, then checks the bright area change across each fast sweep to reject stationary animation. Treat times as approximate to several frames. Pitch estimates came from the existing SpatialReplay `--radii` path at 1, 60, 203.5, 229 and 254 seconds.
