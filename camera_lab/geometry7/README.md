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
