# Geometry 7 camera response

The player confirmed the four PS5a vertical sweep sets used full stick forward and backward. [Cruise speeds](../sweeps/README.md) are measured near the center after correcting perspective. Run `python camera_lab/sweeps/onset.py` from the repository root after the sweep extractor. This uses numeric flow and timestamps only.

| View | Full-stick vertical px/s | Usable starts | Median time to first 90% step |
|---|---:|---:|---:|
| Wide overhead | 4,732 | 8 | 192 ms |
| Close overhead | 11,302 | 0 | unknown |
| Wide steep | 1,667 | 11 | 200 ms |
| Close steep | 1,695 | 3 | 184 ms |

[Onsets](../sweeps/onset.csv) are per pass. The numbered columns give cumulative displacement in equivalent milliseconds of cruise, sampled every 20 ms from the last interval before the first step exceeding 4% of cruise. Project each signed feature displacement to the plane. Reject lateral motion inconsistent with vertical perspective and require at least four contributing features per step. Missing steps count as zero and can bias distance low. Only keep starts with 11 supported steps out of 14 and a sustained plateau. The three steep close starts are all from the same direction. Close overhead lacks sufficient texture near onset. Its fast cruise crossings still inform the speed surface. These video times include the player's initial motion and console rendering. They cannot isolate the physical stick trajectory or delay from the actual button edge.

The separate [tablet data](../test5/braking.csv) have synchronized rendered stick and planet observations at 8–20% input. Dividing each along-track displacement by its measured cruise speed gives median cumulative travel of 0, 0, 0, 2.2, 15.7, 37.0, 51.5, 67.1, 90.3, 110.9, 128.9, 151.6 equivalent ms at 20 ms intervals from 0 to 220 ms. A smoothed ramp from 40 to 100 ms gives a lag of 70 ms. The median travel left at visible release was 77 ms. These two offsets describe opposite edges of one command.

The recordings sample roughly every 16.7 ms. The 1 ms model interpolates camera motion between observations. Neither the speed curve between the four views nor the extrapolation to arbitrary deflections and diagonals has independent ground truth.

## Live integration

[SolResponse](../../PSPen.Core/SolResponse.cs) interpolates vertical cruise divided by pitch between the recorded tilt and zoom limits. A square-law curve through the partial command measurements scales the result. Live uses at most 23% stick. It uses the synchronized partial ramp. The 40% Pro and full-stick branches describe larger commands for calibration and replay. The full-stick approximation rises from 20 to 205 ms on the onset clock. The lack of a measured close-overhead startup requires sharing this fit across views.

Generate the model's vertical full-stick table for 0–300 ms with `dotnet run -c Release --project camera_lab/sweeps -- --response`. Distance is in center-plane display pixels. Speed and acceleration are successive 1 ms differences. For a held command the final speed continues and acceleration stays zero. Compare cumulative model distance at 20–280 ms with each onset row multiplied by the view's median cruise speed / 1000. Median absolute differences were 22.4 px wide overhead, 5.8 px wide steep and 18.6 px close steep. The 90th percentiles were 70.8, 24.3 and 45.1 px respectively. These are in-sample response differences using normalized flow. They do not measure where a tap lands.

[MotionPlan](../../PSPen.Core/MotionPlan.cs) integrates changes of commanded velocity on the plane. It accounts for frame age and movement still pending from past commands. It bounds projected speed before injection, compares predicted and observed motion over at least 80 ms, and adjusts speed gain within each journey. It blends the resulting stop with the existing video forecast, increasing the video weight when they disagree. Uncertain references fall back to visual steering. The existing watchdog and settled arrival checks still apply.

In Steer logs, planMs and leftMs estimate hold time at the initial and current commands. The estimates change when cruise transitions to a finer approach. Gain starts at 1 per tap. Updates count accepted speed observations. InnovationPx is the discrepancy before video correction. The existing G4–6 error means cannot score this controller's final alignment.

In software tests an independent delayed square-law plant covered 40 simulated trips across eight directions and five combinations of view and speed mismatch. All finished within the 9 px acceptance threshold. On the SM-X930 the installed package hash matched the release APK and the service bound with the PXPlay controller visible. These checks leave gameplay validation to the player.
